using Lefty.Schematron.Saxon;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Saxon.Api;

namespace Lefty.Schematron;

/// <summary>
/// Every call into Saxon goes through here, which is what keeps its exception
/// types from reaching a caller, and what makes the compiled schxslt
/// pipelines shareable.
/// </summary>
internal static class Xslt
{
    /*
     * XsltExecutable is immutable and safe to share between threads -- it is
     * the per-run transformer from Load30() that is not. Compiling schxslt
     * dominates the cost of a transform, so the two pipelines are compiled at
     * most once for the lifetime of the process.
     */
    private static readonly Lazy<XsltExecutable> _xslt2 =
        new( () => Pipeline( "schxslt1", "pipeline-for-svrl.xsl" ), LazyThreadSafetyMode.ExecutionAndPublication );

    private static readonly Lazy<XsltExecutable> _xslt3 =
        new( () => Pipeline( "schxslt2", "transpile.xsl" ), LazyThreadSafetyMode.ExecutionAndPublication );


    /// <summary>
    /// Compiles a Schematron schema into an XSL transform, by running it
    /// through the schxslt pipeline for the requested format.
    /// </summary>
    internal static string Transpile( string schema, OutputFormat format, ILogger logger )
    {
        var pipeline = format == OutputFormat.Xslt3 ? _xslt3.Value : _xslt2.Value;
        var reporter = new LoggingErrorReporter( logger );

        try
        {
            return Apply( schema, pipeline, reporter );
        }
        catch ( Exception ex ) when ( ex is not SchematronException )
        {
            throw new SchematronCompilationException( "The Schematron schema could not be compiled to an XSL transform.", ex )
            {
                Diagnostics = reporter.Complete( ex ),
            };
        }
    }


    /// <summary>
    /// Compiles an XSL transform, ready to be run against documents.
    /// </summary>
    internal static XsltExecutable Compile( string xslt, ILogger logger )
    {
        var reporter = new LoggingErrorReporter( logger );

        try
        {
            var processor = new Processor();
            var compiler = processor.NewXsltCompiler();
            compiler.ErrorReporter = reporter.Report;

            using var reader = new StringReader( xslt );

            return compiler.Compile( reader );
        }
        catch ( Exception ex ) when ( ex is not SchematronException )
        {
            throw new SchematronCompilationException( "The XSL transform could not be compiled.", ex )
            {
                Diagnostics = reporter.Complete( ex ),
            };
        }
    }


    /// <summary>
    /// Runs a compiled transform over a document, returning what it emits.
    /// </summary>
    internal static string Run( string document, XsltExecutable xslt, ILogger logger )
    {
        var reporter = new LoggingErrorReporter( logger );

        try
        {
            return Apply( document, xslt, reporter );
        }
        catch ( Exception ex ) when ( ex is not SchematronException )
        {
            throw new SchematronEvaluationException( "The document could not be evaluated against the transform.", ex )
            {
                Diagnostics = reporter.Complete( ex ),
            };
        }
    }


    /// <summary>
    /// Loads one of the embedded schxslt pipelines.
    /// </summary>
    private static XsltExecutable Pipeline( string folder, string entryPoint )
    {
        var uri = new Uri( "resx://Lefty.Schematron/" + folder + "/" + entryPoint );

        using var src = ResxResourceResolver.Open( uri )
            ?? throw new SchematronCompilationException( $"The embedded schxslt pipeline '{folder}/{entryPoint}' could not be resolved." );

        try
        {
            var processor = new Processor();
            var compiler = processor.NewXsltCompiler();

            /*
             * The entry point's resx:// base URI is what its xsl:import and
             * xsl:include resolve against, and the resolver is what turns the
             * result back into an embedded resource.
             */
            compiler.StylesheetModuleResolver = ResxResourceResolver.Resolve;

            /*
             * The pipelines are embedded and compiled once, so there is no
             * caller to attribute a failure to and nobody's logger to reach:
             * one failing is a packaging fault, and the exception below says
             * so plainly.
             */
            compiler.ErrorReporter = new LoggingErrorReporter( NullLogger.Instance ).Report;

            return compiler.Compile( src, uri );
        }
        catch ( Exception ex ) when ( ex is not SchematronException )
        {
            throw new SchematronCompilationException( $"The embedded schxslt pipeline '{folder}/{entryPoint}' could not be compiled.", ex );
        }
    }


    /// <summary>
    /// Applies a transform to a document held as text, serializing the result.
    /// </summary>
    private static string Apply( string document, XsltExecutable xslt, LoggingErrorReporter reporter )
    {
        var transformer = xslt.Load30();

        /*
         * The transformer reports separately from the compiler: a schema whose
         * sch:include cannot be found fails here, at run time, and would go to
         * the console rather than to the caller's log without this.
         */
        transformer.ErrorReporter = reporter.Report;

        using var input = new StringReader( document );
        using var output = new StringWriter();

        var serializer = xslt.Processor.NewSerializer( output );

        transformer.ApplyTemplates( input, serializer );

        return output.ToString();
    }
}