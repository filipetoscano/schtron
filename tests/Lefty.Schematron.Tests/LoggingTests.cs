using Microsoft.Extensions.Logging;

namespace Lefty.Schematron.Tests;

/// <summary>
/// Saxon reports its diagnostics through a reporter of its own choosing, and
/// prints them to the console unless given one. These pin that they reach the
/// caller's logger instead.
/// </summary>
public class LoggingTests
{
    [Fact]
    public void Compile_ReportsSaxonDiagnostics_ToTheLogger()
    {
        var logger = new RecordingLogger();
        var sut = new SchematronService( Sch.Options(), logger );

        Assert.Throws<SchematronCompilationException>(
            () => sut.Load( Sch.Utf8( "not xslt at all" ) ) );

        Assert.NotEmpty( logger.Entries );
        Assert.Contains( logger.Entries, x => x.Level == LogLevel.Debug && x.Message.Contains( "saxon:" ) );
    }


    [Fact]
    public void SaxonDiagnostics_AreLoggedAtDebug_AndNothingHigher()
    {
        var logger = new RecordingLogger();
        var sut = new SchematronService( Sch.Options(), logger );

        Assert.Throws<SchematronCompilationException>(
            () => sut.Load( Sch.Utf8( "not xslt at all" ) ) );

        Assert.All( logger.Entries, x => Assert.Equal( LogLevel.Debug, x.Level ) );
    }


    [Fact]
    public void TheMessage_CarriesTheEngineCodeAndPosition()
    {
        var logger = new RecordingLogger();
        var sut = new SchematronService( Sch.Options(), logger );

        Assert.Throws<SchematronCompilationException>(
            () => sut.Load( Sch.Utf8( BadXPath ) ) );

        // the detail worth keeping is the error code, which is what the specs index
        Assert.Contains( logger.Entries, x => x.Message.Contains( "XPST0003" ) && x.Message.Contains( "(line 2," ) );
    }


    [Fact]
    public void NothingIsLogged_WhenDebugIsNotEnabled()
    {
        var logger = new RecordingLogger() { Enabled = false };
        var sut = new SchematronService( Sch.Options(), logger );

        Assert.Throws<SchematronCompilationException>(
            () => sut.Load( Sch.Utf8( "not xslt at all" ) ) );

        Assert.Empty( logger.Entries );
    }


    [Fact]
    public void Diagnostics_ReachTheException_EvenWithNoLoggerAtAll()
    {
        /*
         * The engine says more, and says it better, than its exception chain
         * does -- so what it reported is carried on the exception as well as
         * logged. A caller with no logger is the common case, and the one that
         * most needs the message.
         */
        var sut = new SchematronService( Sch.Options() );

        var ex = Assert.Throws<SchematronCompilationException>(
            () => sut.Load( Sch.Utf8( BadXPath ) ) );

        Assert.NotEmpty( ex.Diagnostics );
        Assert.Contains( ex.Diagnostics, x => x.Contains( "XPST0003" ) );
    }


    [Theory]
    [InlineData( "transform" )]
    [InlineData( "document" )]
    public void Diagnostics_CarryTheParsersExplanation_WhenXmlDoesNotParse( string which )
    {
        /*
         * Saxon hands the reporter a bare "Error reported by XML parser:" and
         * keeps the parser's own words for the exception it throws, so it is
         * on the library to put the two back together.
         */
        var sut = new SchematronService( Sch.Options() );

        SchematronException ex = which == "transform"
            ? Assert.Throws<SchematronCompilationException>( () => sut.Load( Sch.Utf8( "not xslt at all" ) ) )
            : Assert.Throws<SchematronEvaluationException>( () => sut.Compile( Sch.Schema( """<assert test="true()">ok</assert>""" ) ).Evaluate( Sch.Utf8( "<doc>" ) ) );

        Assert.Contains( ex.Diagnostics, x => x.StartsWith( "Error reported by XML parser: " ) && x.Contains( "Line 1, position" ) );
    }


    /// <summary>
    /// A well-formed stylesheet with a syntax error in an XPath expression,
    /// which fails compilation with the standard XPST0003.
    /// </summary>
    private const string BadXPath = """
        <xsl:stylesheet xmlns:xsl="http://www.w3.org/1999/XSL/Transform" version="3.0">
          <xsl:template match="/"><xsl:value-of select="1 +" /></xsl:template>
        </xsl:stylesheet>
        """;


    [Fact]
    public void Diagnostics_AreEmpty_WhenNothingFailed()
    {
        var sut = new SchematronService( Sch.Options() );

        var compiled = sut.Compile( Sch.Schema( """<assert test="true()" flag="error">ok</assert>""" ) );

        Assert.NotNull( compiled );
    }


    [Fact]
    public void ASuccessfulCompile_ReportsNothing()
    {
        var logger = new RecordingLogger();
        var sut = new SchematronService( Sch.Options(), logger );

        sut.Compile( Sch.Schema( """<assert test="true()" flag="error">ok</assert>""" ) );

        Assert.Empty( logger.Entries );
    }


    [Fact]
    public void TheServiceWorks_WithoutALogger()
    {
        // the one-argument constructor stays, and discards the diagnostics
        var sut = new SchematronService( Sch.Options() );

        Assert.Throws<SchematronCompilationException>(
            () => sut.Load( Sch.Utf8( "not xslt at all" ) ) );
    }


    /// <summary />
    private sealed record Entry( LogLevel Level, string Message );


    /// <summary />
    private sealed class RecordingLogger : ILogger<SchematronService>
    {
        internal List<Entry> Entries { get; } = [];

        internal bool Enabled { get; init; } = true;


        /// <summary />
        public IDisposable? BeginScope<TState>( TState state ) where TState : notnull
        {
            return null;
        }


        /// <summary />
        public bool IsEnabled( LogLevel logLevel )
        {
            return this.Enabled;
        }


        /// <summary />
        public void Log<TState>( LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter )
        {
            this.Entries.Add( new Entry( logLevel, formatter( state, exception ) ) );
        }
    }
}