using System.Collections.ObjectModel;
using CaseOpener.Models;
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
    private readonly ISessionService _session;
    private readonly IAuthService _auth;
    private readonly IAccessGuard _guard;
    private readonly IWalletService _wallet;
    private readonly ICertificateCheckService _certCheck;
    private readonly IProfileService _profile;
    private readonly ICountryService _country;

    public SettingsViewModel(IThemeService theme, IDeepLinkService links, ISyncService sync, IInventoryApi api,
        IDialogService dialogs, ISessionService session, IAuthService auth, IAccessGuard guard,
        IWalletService wallet, ICertificateCheckService certCheck, IProfileService profile, ICountryService country,
        ILogger<SettingsViewModel> log)
    {
        _certCheck = certCheck;
        _profile = profile;
        _country = country;

        _profile.PropertyChanged += (_, _) => MainThread.BeginInvokeOnMainThread(() =>
        {
            OnPropertyChanged(nameof(AvatarPath));
            OnPropertyChanged(nameof(HasAvatar));
            OnPropertyChanged(nameof(HasNoAvatar));
            OnPropertyChanged(nameof(Initials));
        });
        _country.CountryChanged += (_, _) => MainThread.BeginInvokeOnMainThread(() =>
        {
            OnPropertyChanged(nameof(CountryText));
            OnPropertyChanged(nameof(SelectedCountryIndex));
        });
        _dialogs = dialogs;
        _log = log;
        _session = session;
        _auth = auth;
        _guard = guard;
        _wallet = wallet;

        // Role-dependent sections follow the session (sign-in / sign-out can happen on any thread).
        _session.PropertyChanged += (_, _) => MainThread.BeginInvokeOnMainThread(() =>
        {
            OnPropertyChanged(nameof(UserText));
            OnPropertyChanged(nameof(IsAdmin));
        });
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

    // ---- Account and roles ----

    /// <summary>"Player One · Player"</summary>
    public string UserText => _session.UserText;

    /// <summary>Bound to IsVisible of the administrator-only sections (the first line of defence).</summary>
    public bool IsAdmin => _session.IsInRole(UserRole.Administrator);

    // ---- Avatar ----

    public string? AvatarPath => _profile.AvatarPath;
    public bool HasAvatar => _profile.HasAvatar;
    public bool HasNoAvatar => _profile.HasNoAvatar;
    public string Initials => _profile.Initials;

    [RelayCommand]
    private Task TakeAvatarPhotoAsync() => _profile.TakePhotoAsync();

    [RelayCommand]
    private Task PickAvatarPhotoAsync() => _profile.PickPhotoAsync();

    [RelayCommand]
    private void RemoveAvatar() => _profile.RemoveAvatar();

    // ---- Region and prices ----

    /// <summary>Countries that have their own price level, plus "Other".</summary>
    public IReadOnlyList<CountryInfo> Countries { get; } = CountryCatalog.All.Append(CountryCatalog.Other).ToList();

    public IReadOnlyList<string> CountryNames => Countries.Select(c => c.Display).ToList();

    /// <summary>"🇺🇦 Ukraine · prices −30% · Device region"</summary>
    public string CountryText => $"{_country.Current.Display} · {_country.Current.PriceNote} · {_country.SourceText}";

    public int SelectedCountryIndex
    {
        get
        {
            var i = Countries.ToList().FindIndex(c => c.Code == _country.Current.Code);
            return i;
        }
        set
        {
            if (_changingCountry || value < 0 || value >= Countries.Count || Countries[value].Code == _country.Current.Code) return;

            // Do the work AFTER the picker has finished its own callback (changing prices rebuilds the store tiles).
            _changingCountry = true;
            var code = Countries[value].Code;
            MainThread.BeginInvokeOnMainThread(() =>
            {
                try { _country.SetManual(code); }
                catch (Exception ex) { _log.LogError(ex, "Could not change the country to {Code}", code); }
                finally { _changingCountry = false; }
            });
        }
    }

    private bool _changingCountry;

    [ObservableProperty]
    private string countryStatus = string.Empty;

    [RelayCommand]
    private void UseDeviceRegion()
    {
        _country.UseDeviceRegion();
        CountryStatus = "Using the region of the device.";
    }

    [RelayCommand]
    private async Task DetectCountryAsync()
    {
        CountryStatus = "Detecting…";
        var result = await _country.DetectByLocationAsync();
        CountryStatus = result.Message;
    }

    // ---- Biometric sign-in ----

    /// <summary>The switch on the Settings screen. Turning it on asks for a fingerprint / face first.</summary>
    public bool BiometricEnabled
    {
        get => _auth.IsBiometricEnabled;
        set
        {
            if (_auth.IsBiometricEnabled == value) return;
            _ = ChangeBiometricAsync(value);
        }
    }

    private async Task ChangeBiometricAsync(bool enable)
    {
        var result = await _auth.SetBiometricEnabledAsync(enable);
        if (!result.Success)
            await _dialogs.AlertAsync("Biometric sign-in", result.Error ?? "Could not change this setting.");

        // Re-read the real state: puts the switch back if the check failed.
        MainThread.BeginInvokeOnMainThread(() => OnPropertyChanged(nameof(BiometricEnabled)));
    }

    [RelayCommand]
    private async Task SignOutAsync()
    {
        var note = _auth.IsBiometricEnabled
            ? "\n\nBiometric sign-in is on, so you can sign back in with your fingerprint / face."
            : string.Empty;
        var ok = await _dialogs.ConfirmAsync("Sign out?", $"You are signed in as {_session.UserText}.{note}", "Sign out", "Cancel");
        if (ok) await _auth.LogoutAsync(); // the navigator shows the login screen
    }

    private const int GrantAmount = 10_000;

    /// <summary>Administrator tool: adds coins to the wallet. The role is checked here as well as hiding the button.</summary>
    [RelayCommand]
    private async Task GrantCoinsAsync()
    {
        if (!await _guard.RequireAsync(UserRole.Administrator, "Grant coins")) return;

        _wallet.Add(GrantAmount);
        _log.LogInformation("{User} granted {Amount} coins", _session.CurrentUser?.Login, GrantAmount);
        await _dialogs.AlertAsync("Coins granted", $"◆ {GrantAmount:N0} added. Balance: ◆ {_wallet.Balance:N0}.");
    }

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
        if (!await _guard.RequireAsync(UserRole.Administrator, "Write test log entries")) return;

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
        if (!await _guard.RequireAsync(UserRole.Administrator, "Fail a background task")) return;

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
        if (!await _guard.RequireAsync(UserRole.Administrator, "Crash the app")) return;

        var ok = await _dialogs.ConfirmAsync(
            "Crash the app?",
            "This throws an unhandled exception on purpose. The app will close; reopen it and look at the Logs tab for the Fatal entry.",
            "Crash", "Cancel");
        if (!ok) return;

        _log.LogWarning("Crash test requested by the user");
        new Thread(() => throw new InvalidOperationException("Test: deliberate unhandled exception")).Start();
    }

    // ---- Certificate pinning check (administrator) ----

    [ObservableProperty]
    private string certUrl = "https://www.example.com";

    [ObservableProperty]
    private string certStatus = string.Empty;

    /// <summary>
    /// Connects with the pinned HTTP client. Shows whether the certificate was accepted and which public-key pins the
    /// server presented (copy one into <c>ServerSettings.Pins</c> to pin that server).
    /// </summary>
    [RelayCommand]
    private async Task CheckCertificateAsync()
    {
        if (!await _guard.RequireAsync(UserRole.Administrator, "Check server certificate")) return;

        CertStatus = "Checking…";
        var result = await _certCheck.CheckAsync(CertUrl);

        var pins = result.PresentedPins.Count == 0
            ? string.Empty
            : "\nServer pins:\n" + string.Join("\n", result.PresentedPins);
        CertStatus = (result.Passed ? "ACCEPTED: " : "REJECTED: ") + result.Reason + pins;
    }
}

