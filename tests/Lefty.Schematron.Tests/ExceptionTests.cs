namespace Lefty.Schematron.Tests;

/// <summary>
/// The library wraps Saxon (SaxonCS-HE). These pin the
/// boundary: a caller sees this library's exception types, never Saxon's.
/// </summary>
public class ExceptionTests
{
    [Fact]
    public void Compile_Throws_WhenSchemaIsNotWellFormed()
    {
        var sut = Sch.Service();

        var ex = Assert.Throws<SchematronCompilationException>(
            () => sut.Compile( Sch.Utf8( "<schema" ) ) );

        Assert.IsAssignableFrom<SchematronException>( ex );
    }


    [Fact]
    public void Compile_Throws_WhenSchemaIsNotSchematron()
    {
        /*
         * Worth knowing why this fails: the schxslt pipeline transpiles the
         * document happily -- it does not check conformance -- and what comes
         * out is not a stylesheet Saxon will accept. The error is real, but it
         * arrives from compiling the output rather than from inspecting the
         * input, so the message speaks about XSLT and not about Schematron.
         */
        var sut = Sch.Service();

        Assert.Throws<SchematronCompilationException>(
            () => sut.Compile( Sch.Utf8( "<not-a-schema />" ) ) );
    }


    [Fact]
    public void Load_Throws_WhenTransformIsNotXslt()
    {
        var sut = Sch.Service();

        Assert.Throws<SchematronCompilationException>(
            () => sut.Load( Sch.Utf8( "<not-a-transform />" ) ) );
    }


    [Fact]
    public void Evaluate_Throws_WhenDocumentIsNotWellFormed()
    {
        var sut = Sch.Service();
        var compiled = sut.Compile( Sch.Schema( """<assert test="true()" flag="error">ok</assert>""" ) );

        Assert.Throws<SchematronEvaluationException>(
            () => compiled.Evaluate( Sch.Utf8( "<doc" ) ) );
    }


    [Fact]
    public void Exceptions_KeepTheUnderlyingFailure_AsInnerException()
    {
        var sut = Sch.Service();

        var ex = Assert.Throws<SchematronCompilationException>(
            () => sut.Compile( Sch.Utf8( "<schema" ) ) );

        Assert.NotNull( ex.InnerException );
    }


    [Fact]
    public void NoSaxonTypeEscapes_ThroughThePublicApi()
    {
        /*
         * The failure this guards against is a Saxon exception reaching a
         * caller who would have to reference Saxon.Api to catch it.
         */
        var sut = Sch.Service();

        var thrown = Record.Exception( () => sut.Compile( Sch.Utf8( "<schema" ) ) );

        Assert.NotNull( thrown );
        Assert.DoesNotContain( "saxon", thrown.GetType().FullName!, StringComparison.OrdinalIgnoreCase );
    }


    [Fact]
    public void NoSaxonTypeAppears_InThePublicApiSurface()
    {
        /*
         * Saxon's compile-time assets do not flow to consumers, so a public
         * signature naming one of its types would not even be usable. Every
         * exported type, its base types and its public members are checked.
         */
        var saxon = typeof( SchematronService ).Assembly
            .GetReferencedAssemblies()
            .Where( x => x.Name!.StartsWith( "SaxonCS", StringComparison.OrdinalIgnoreCase ) )
            .Select( x => x.Name )
            .ToHashSet();

        Assert.NotEmpty( saxon );

        bool IsSaxon( Type t ) => saxon.Contains( t.Assembly.GetName().Name );

        var leaks = new List<string>();

        foreach ( var type in typeof( SchematronService ).Assembly.GetExportedTypes() )
        {
            foreach ( var t in type.GetInterfaces().Append( type.BaseType ).OfType<Type>() )
                if ( IsSaxon( t ) ) leaks.Add( $"{type.Name} : {t.FullName}" );

            foreach ( var m in type.GetMembers( System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static ) )
            {
                var types = m switch
                {
                    System.Reflection.MethodBase mb => mb.GetParameters().Select( p => p.ParameterType )
                        .Append( ( mb as System.Reflection.MethodInfo )?.ReturnType ),
                    System.Reflection.PropertyInfo pi => [ pi.PropertyType ],
                    System.Reflection.FieldInfo fi => [ fi.FieldType ],
                    _ => [],
                };

                foreach ( var t in types.OfType<Type>() )
                    if ( IsSaxon( t ) ) leaks.Add( $"{type.Name}.{m.Name} : {t.FullName}" );
            }
        }

        Assert.Empty( leaks );
    }
}