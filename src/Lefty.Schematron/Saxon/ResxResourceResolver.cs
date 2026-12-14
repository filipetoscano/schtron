using Saxon.Api;
using System.Reflection;

namespace Lefty.Schematron.Saxon;

/// <summary>
/// Resolves <c>resx://</c> URIs to embedded resources, which is how the
/// schxslt pipelines reach the files they import.
/// </summary>
/// <remarks>
/// The pipelines are shipped inside the assembly rather than on disk, so the
/// XSLT engine cannot open them itself. Handing it <see cref="Resolve" /> is
/// what makes a self-contained tool possible.
/// </remarks>
internal static class ResxResourceResolver
{
    private static readonly Assembly _assembly = typeof( ResxResourceResolver ).Assembly;


    /// <summary>
    /// Resolves a request, returning null for anything which is not an
    /// embedded resource so that the engine falls back to its own handling.
    /// Matches Saxon's <see cref="ResourceResolver" /> delegate.
    /// </summary>
    internal static IResource? Resolve( ResourceRequest request )
    {
        var uri = request.Uri;

        if ( uri == null )
            return null;

        var stream = Open( uri );

        if ( stream == null )
            return null;

        return new TextResource( stream, uri );
    }


    /// <summary>
    /// Opens the embedded resource a <c>resx://</c> URI names, or null when
    /// the URI is not one or names nothing embedded.
    /// </summary>
    internal static Stream? Open( Uri uri )
    {
        if ( uri.Scheme != "resx" )
            return null;

        return _assembly.GetManifestResourceStream( ToResx( uri ) );
    }


    /// <summary />
    private static string ToResx( Uri uri )
    {
        var sb = new System.Text.StringBuilder();

        // .Host lower-cases the value
        sb.Append( "Lefty.Schematron" );

        sb.Append( "." );

        foreach ( var s in uri.Segments )
        {
            if ( s == "/" )
            {
                sb.Append( "Resources." );
                continue;
            }

            if ( s.EndsWith( "/" ) == true )
            {
                sb.Append( s[ 0..^1 ] );
                sb.Append( "." );
                continue;
            }

            sb.Append( s );
        }

        return sb.ToString();
    }
}