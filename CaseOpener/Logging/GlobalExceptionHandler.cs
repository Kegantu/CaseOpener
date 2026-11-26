using Serilog;

namespace CaseOpener.Logging;

/// <summary>
/// Last line of defence: records exceptions that nobody caught, before the app dies.
/// Uses Serilog's static logger directly, because it must work even when DI is not up yet (or is broken).
/// </summary>
public static class GlobalExceptionHandler
{
    private static int _registered;

    public static void Register()
    {
        if (Interlocked.Exchange(ref _registered, 1) == 1) return;

        var log = Log.ForContext(typeof(GlobalExceptionHandler));

        // Anything thrown outside try/catch on any thread (e.g. a plain Thread). The process is about to terminate.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
                log.Fatal(ex, "Unhandled exception in AppDomain (terminating: {IsTerminating})", e.IsTerminating);
            else
                log.Fatal("Unhandled non-exception object in AppDomain: {Object}", e.ExceptionObject);

            // The process is dying: make sure the entry is on disk.
            if (e.IsTerminating) Log.CloseAndFlush();
        };

        // A faulted Task that nobody awaited. It is reported when the Task is garbage-collected,
        // so it can arrive long after the actual failure. SetObserved() keeps it from escalating.
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            log.Error(e.Exception, "Unobserved task exception");
            e.SetObserved();
        };

#if ANDROID
        // Managed exceptions on Android's main thread arrive here; they do not always reach AppDomain.
        Android.Runtime.AndroidEnvironment.UnhandledExceptionRaiser += (_, e) =>
        {
            log.Fatal(e.Exception, "Unhandled exception (Android runtime)");
        };
#endif

#if WINDOWS
        // Exceptions on the WinUI UI thread arrive here.
        if (Microsoft.UI.Xaml.Application.Current is { } winUiApp)
        {
            winUiApp.UnhandledException += (_, e) =>
            {
                log.Fatal(e.Exception, "Unhandled exception (WinUI)");
            };
        }
#endif
    }
}
