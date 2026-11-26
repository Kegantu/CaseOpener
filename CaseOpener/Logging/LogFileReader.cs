using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace CaseOpener.Logging;

public interface ILogFileReader
{
    /// <summary>Folder that holds the rolling log files.</summary>
    string Directory { get; }

    /// <summary>Newest entries first, at most <paramref name="maxEntries"/>, read from the newest file backwards.</summary>
    Task<IReadOnlyList<LogEntry>> ReadAsync(int maxEntries = 500);
}

/// <summary>
/// Reads back what Serilog wrote (see <see cref="LoggingSetup.OutputTemplate"/>). A line starting with
/// "yyyy-MM-dd HH:mm:ss.fff [LVL] [Source] " begins an entry; any other line (a stack trace) belongs to the entry before it.
/// </summary>
public sealed partial class LogFileReader : ILogFileReader
{
    [GeneratedRegex(@"^(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3}) \[([A-Z]{3})\] \[(.*?)\] (.*)$")]
    private static partial Regex EntryStart();

    public string Directory => LoggingSetup.LogDirectory;

    public Task<IReadOnlyList<LogEntry>> ReadAsync(int maxEntries = 500) =>
        Task.Run<IReadOnlyList<LogEntry>>(() =>
        {
            if (!System.IO.Directory.Exists(Directory)) return Array.Empty<LogEntry>();

            // app-20261126.log, app-20261126_001.log ... : the names sort chronologically.
            var files = System.IO.Directory.GetFiles(Directory, "app-*.log")
                .OrderByDescending(f => f, StringComparer.Ordinal);

            var result = new List<LogEntry>();
            foreach (var file in files)
            {
                var entries = ParseFile(file);
                entries.Reverse();                       // newest first within the file
                result.AddRange(entries);
                if (result.Count >= maxEntries) break;
            }

            return result.Take(maxEntries).ToList();
        });

    private static List<LogEntry> ParseFile(string path)
    {
        var entries = new List<LogEntry>();

        // Serilog still has the current file open for writing, so open it in shared mode.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);

        (DateTime Time, LogLevel Level, string Source, string Message)? current = null;
        var details = new List<string>();

        void Flush()
        {
            if (current is { } c)
                entries.Add(new LogEntry(c.Time, c.Level, c.Source, c.Message, string.Join('\n', details).TrimEnd()));
            current = null;
            details.Clear();
        }

        while (reader.ReadLine() is { } line)
        {
            var match = EntryStart().Match(line);
            if (match.Success &&
                DateTime.TryParseExact(match.Groups[1].Value, "yyyy-MM-dd HH:mm:ss.fff",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            {
                Flush();
                current = (time, ParseLevel(match.Groups[2].Value), match.Groups[3].Value, match.Groups[4].Value);
            }
            else if (current is not null)
            {
                details.Add(line);                       // exception text / multi-line message
            }
        }

        Flush();
        return entries;
    }

    private static LogLevel ParseLevel(string code) => code switch
    {
        "VRB" => LogLevel.Trace,
        "DBG" => LogLevel.Debug,
        "INF" => LogLevel.Information,
        "WRN" => LogLevel.Warning,
        "ERR" => LogLevel.Error,
        "FTL" => LogLevel.Critical,
        _ => LogLevel.Information
    };
}
