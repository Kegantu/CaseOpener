using Serilog;
using Serilog.Events;
using Serilog.Sinks.SystemConsole.Themes;

namespace CaseOpener.Logging;

/// <summary>
/// Builds the Serilog logger: console (for debugging) + daily rolling file in the app's data folder.
/// The file format below is what <see cref="LogFileReader"/> parses for the in-app log viewer,
/// so change them together.
/// </summary>
public static class LoggingSetup
{
    /// <summary>"2026-11-26 14:03:11.482 [INF] [CaseOpener.Services.SyncService] Message..."</summary>
    public const string OutputTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] [{SourceContext}] {Message:lj}{NewLine}{Exception}";

    public static string LogDirectory { get; } = Path.Combine(FileSystem.AppDataDirectory, "logs");

    public static ILogger CreateLogger()
    {
#if DEBUG
        const LogEventLevel minimumLevel = LogEventLevel.Debug;        // development: see everything
#else
        const LogEventLevel minimumLevel = LogEventLevel.Information;  // release: only what matters
#endif

        return new LoggerConfiguration()
            .MinimumLevel.Is(minimumLevel)
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning) // framework chatter
            .WriteTo.Console(
                outputTemplate: OutputTemplate,
                theme: ConsoleTheme.None)                              // no ANSI colour codes (ugly in logcat)
            .WriteTo.File(
                path: Path.Combine(LogDirectory, "app-.log"),          // -> app-20261126.log
                outputTemplate: OutputTemplate,
                rollingInterval: RollingInterval.Day,                  // a new file every day
                retainedFileCountLimit: 7,                             // keep a week, delete older files
                fileSizeLimitBytes: 5 * 1024 * 1024,                   // safety net: roll early if a day gets huge
                rollOnFileSizeLimit: true)
            .CreateLogger();
    }
}
