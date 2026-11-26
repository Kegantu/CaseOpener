using System.Collections.ObjectModel;
using CaseOpener.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace CaseOpener.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IThemeService _theme;
    private readonly IDeepLinkService _links;
    private readonly ISyncService _sync;
    private readonly IInventoryApi _api;
    private readonly IDialogService _dialogs;
    private readonly ILogger<SettingsViewModel> _log;

    public SettingsViewModel(IThemeService theme, IDeepLinkService links, ISyncService sync, IInventoryApi api,
        IDialogService dialogs, ILogger<SettingsViewModel> log)
    {
        _dialogs = dialogs;
        _log = log;
        _theme = theme;
        _links = links;
        _sync = sync;
        _api = api;

        ThemeOptions = new ObservableCollection<ThemeOptionViewModel>
        {
            new(ThemeMode.System, "System", "Follow the device's light / dark setting"),
            new(ThemeMode.Light, "Light", "Bright background"),
            new(ThemeMode.Dark, "Dark", "Dark background (default)")
        };

        foreach (var option in ThemeOptions)
            option.IsSelected = option.Mode == _theme.Mode;

        // Keep the sync section up to date (status can change from a background thread).
        _sync.PropertyChanged += (_, _) => MainThread.BeginInvokeOnMainThread(() =>
        {
            OnPropertyChanged(nameof(SyncStatusText));
            OnPropertyChanged(nameof(SimulateOffline));
            _ = RefreshServerCountAsync();
        });

        _ = RefreshServerCountAsync();
    }

    public ObservableCollection<ThemeOptionViewModel> ThemeOptions { get; }

    [RelayCommand]
    private void SelectTheme(ThemeOptionViewModel option)
    {
        foreach (var o in ThemeOptions) o.IsSelected = ReferenceEquals(o, option);
        _theme.SetMode(option.Mode); // applies to all pages and saves to Preferences
    }

    // ---- Offline-first sync ----

    public string SyncStatusText => _sync.StatusText;

    /// <summary>Demo switch: pretend the device has no network. Changes pile up in the queue until it is turned off.</summary>
    public bool SimulateOffline
    {
        get => _sync.SimulateOffline;
        set
        {
            if (_sync.SimulateOffline == value) return;
            _sync.SimulateOffline = value;
            OnPropertyChanged();
        }
    }

    [ObservableProperty]
    private string serverCountText = string.Empty;

    [RelayCommand]
    private Task SyncNowAsync() => _sync.SyncNowAsync();

    private async Task RefreshServerCountAsync()
    {
        try
        {
            var count = await _api.GetRecordCountAsync();
            ServerCountText = $"Server (stub) holds {count} item(s)";
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Could not read the server record count");
            ServerCountText = "Server unreachable";
        }
    }

    // ---- Deep link tester (same code path as a link opened from outside the app) ----

    [ObservableProperty]
    private string deepLinkText = "caseopener://case/revolution";

    [ObservableProperty]
    private string deepLinkStatus = string.Empty;

    [RelayCommand]
    private async Task OpenDeepLinkAsync()
    {
        if (!Uri.TryCreate(DeepLinkText?.Trim(), UriKind.Absolute, out var uri))
        {
            _log.LogWarning("Deep link tester: invalid link '{Text}'", DeepLinkText);
            DeepLinkStatus = "That is not a valid link.";
            return;
        }

        var handled = await _links.HandleAsync(uri);
        DeepLinkStatus = handled ? "Link opened." : "Unknown link or case id.";
    }

    // ---- Diagnostics: produce log entries on demand (for testing the logging and the Logs screen) ----

    /// <summary>One entry per level, so the filter on the Logs screen can be tried out.</summary>
    [RelayCommand]
    private async Task WriteTestLogsAsync()
    {
        _log.LogDebug("Test entry: Debug");
        _log.LogInformation("Test entry: Information");
        _log.LogWarning("Test entry: Warning");
        _log.LogError(new InvalidOperationException("Test exception"), "Test entry: Error with an exception");
        await _dialogs.AlertAsync("Logs", "Wrote one entry per level. Open the Logs tab to see them.");
    }

    /// <summary>A failure in a fire-and-forget task nobody awaits: reported by the global handler.</summary>
    [RelayCommand]
    private async Task FailBackgroundTaskAsync()
    {
        _ = Task.Run(() => throw new InvalidOperationException("Test: unobserved background task failure"));

        // An unobserved Task is only reported when it is garbage-collected, so force that here for the demo.
        await Task.Delay(300);
        GC.Collect();
        GC.WaitForPendingFinalizers();

        await _dialogs.AlertAsync("Logs", "A background task failed without being awaited. Check the Logs tab (Error).");
    }

    /// <summary>Throws on a plain thread: the app terminates, and the global handler logs it as Fatal first.</summary>
    [RelayCommand]
    private async Task CrashAppAsync()
    {
        var ok = await _dialogs.ConfirmAsync(
            "Crash the app?",
            "This throws an unhandled exception on purpose. The app will close; reopen it and look at the Logs tab for the Fatal entry.",
            "Crash", "Cancel");
        if (!ok) return;

        _log.LogWarning("Crash test requested by the user");
        new Thread(() => throw new InvalidOperationException("Test: deliberate unhandled exception")).Start();
    }
}
