using Microsoft.Extensions.Logging;

namespace CaseOpener.Logging;

/// <summary>One parsed entry of the log file (a line that starts with a timestamp + any lines that follow it).</summary>
public sealed record LogEntry(DateTime Time, LogLevel Level, string Source, string Message, string Details)
{
    public string TimeText => Time.ToString("MM-dd HH:mm:ss.fff");

    /// <summary>"INF", "WRN", "ERR"... as written in the file.</summary>
    public string LevelText => Level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "FTL",
        _ => "???"
    };

    /// <summary>"CaseOpener.Services.SyncService" -> "SyncService".</summary>
    public string ShortSource => Source.Contains('.') ? Source[(Source.LastIndexOf('.') + 1)..] : Source;

    public bool HasDetails => Details.Length > 0;
}
