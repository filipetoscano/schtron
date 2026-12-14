using Microsoft.Extensions.Logging;
using Saxon.Api;

namespace Lefty.Schematron.Saxon;

/// <summary>
/// Hands Saxon's diagnostics to an <see cref="ILogger" /> instead of letting
/// them go to the console.
/// </summary>
/// <remarks>
/// Saxon reports every error it meets and then throws for the one that
/// stopped it, so without a reporter of our own the console gets the whole
/// list, on top of whatever the caller chooses to say about the exception.
/// The list is worth keeping, just not worth printing, so it goes to Debug.
/// Saxon takes a reporter as a delegate: hand it <see cref="Report" />.
/// </remarks>
internal class LoggingErrorReporter
{
    private readonly ILogger _logger;
    private readonly List<Entry> _entries = [];


    /// <summary />
    internal LoggingErrorReporter( ILogger logger )
    {
        _logger = logger;
    }


    /// <summary>
    /// What was reported, in the order it was reported, for attaching to the
    /// exception which follows. The engine says more here, and says it better,
    /// than the exception it throws does.
    /// </summary>
    internal IReadOnlyList<string> Diagnostics
    {
        get => _entries.Select( x => x.Text ).ToList().AsReadOnly();
    }


    /// <summary>
    /// Records one diagnostic. Matches Saxon's <see cref="ErrorReporter" />
    /// delegate.
    /// </summary>
    internal void Report( Error error )
    {
        var entry = new Entry()
        {
            Prefix = string.Concat(
                error.IsWarning == true ? "warning: " : "",
                error.ErrorCode == null ? "" : error.ErrorCode.LocalName + " " ),
            Message = error.Message?.Trim() ?? "",
            Suffix = error.Location != null && error.Location.LineNumber > 0
                ? $" (line {error.Location.LineNumber}, column {error.Location.ColumnNumber})"
                : "",
        };

        _entries.Add( entry );
        Log( entry );
    }


    /// <summary>
    /// The diagnostics to attach to <paramref name="ex" />, the exception
    /// Saxon threw once it stopped, with any detail it withheld from the
    /// reporter filled in.
    /// </summary>
    /// <remarks>
    /// An XML parse failure reaches the reporter as a bare "Error reported by
    /// XML parser:", the parser's own words being kept for the message of the
    /// exception: "Error reported by XML parser: : Data at the root level is
    /// invalid. Line 1, position 1." Without this, the one diagnostic a caller
    /// gets for a document which does not parse would say nothing about why.
    /// </remarks>
    internal IReadOnlyList<string> Complete( Exception ex )
    {
        foreach ( var entry in _entries )
        {
            if ( entry.Message.EndsWith( ':' ) == false )
                continue;

            if ( ex.Message.StartsWith( entry.Message, StringComparison.Ordinal ) == false )
                continue;

            var detail = ex.Message[ entry.Message.Length.. ].TrimStart( ':', ' ' ).Trim();

            if ( detail.Length == 0 )
                continue;

            entry.Message = entry.Message + " " + detail;
            Log( entry );
        }

        return this.Diagnostics;
    }


    /// <summary />
    private void Log( Entry entry )
    {
        if ( _logger.IsEnabled( LogLevel.Debug ) == true )
            _logger.LogDebug( "saxon: {Diagnostic}", entry.Text );
    }


    /// <summary />
    private class Entry
    {
        public required string Prefix { get; init; }
        public required string Message { get; set; }
        public required string Suffix { get; init; }

        public string Text => Prefix + Message + Suffix;
    }
}