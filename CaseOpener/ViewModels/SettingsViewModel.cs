using System.Collections.ObjectModel;
using CaseOpener.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CaseOpener.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IThemeService _theme;
    private readonly IDeepLinkService _links;
    private readonly ISyncService _sync;
    private readonly IInventoryApi _api;

    public SettingsViewModel(IThemeService theme, IDeepLinkService links, ISyncService sync, IInventoryApi api)
    {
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
        catch (Exception)
        {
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
            DeepLinkStatus = "That is not a valid link.";
            return;
        }

        var handled = await _links.HandleAsync(uri);
        DeepLinkStatus = handled ? "Link opened." : "Unknown link or case id.";
    }
}
