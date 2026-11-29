using CaseOpener.Data;
using CaseOpener.Logging;
using CaseOpener.Security;
using CaseOpener.Services;
using CaseOpener.ViewModels;
using CaseOpener.Views;
using Microsoft.Extensions.Logging;
using Serilog;

namespace CaseOpener;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        // Logging comes first, so everything that follows (and a crash during start-up) is recorded.
        Log.Logger = LoggingSetup.CreateLogger();
        GlobalExceptionHandler.Register();

        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        // Serilog becomes the provider behind ILogger<T>. The built-in filter defaults to Information,
        // so open it fully and let Serilog's own MinimumLevel (Debug in debug, Information in release) decide.
        builder.Logging.SetMinimumLevel(LogLevel.Trace);
        builder.Logging.AddSerilog(Log.Logger, dispose: true);
#if DEBUG
        builder.Logging.AddDebug(); // Visual Studio / Rider "Output" window (the console sink is not shown there)
#endif

        // Services
        builder.Services.AddSingleton<IWalletService, WalletService>();
        builder.Services.AddSingleton<ICaseCatalog, CaseCatalog>();
        builder.Services.AddSingleton<IDropService, DropService>();
        builder.Services.AddSingleton<IAppStateService, AppStateService>();
        builder.Services.AddSingleton<IThemeService, ThemeService>();
        builder.Services.AddSingleton<IDeepLinkService, DeepLinkService>();
        builder.Services.AddSingleton<IPricingService, PricingService>();
        builder.Services.AddSingleton<IDialogService, DialogService>();

        // Device APIs behind interfaces (so a ViewModel can be tested without a phone)
        builder.Services.AddSingleton<IMediaPicker>(MediaPicker.Default);
        builder.Services.AddSingleton<IGeolocation>(Geolocation.Default);
        builder.Services.AddSingleton<IGeocoding>(Geocoding.Default);
        builder.Services.AddSingleton<IPermissionService, PermissionService>();
        builder.Services.AddSingleton<ICountryService, CountryService>();
        builder.Services.AddSingleton<IProfileService, ProfileService>();
        builder.Services.AddSingleton<ILogFileReader, LogFileReader>();

        // Authentication, session and access control
        builder.Services.AddSingleton<ISessionService, SessionService>();
        builder.Services.AddSingleton<IBiometricService, BiometricService>();
        // A real server (with certificate pinning) when ServerSettings.AuthBaseUrl is set, otherwise the offline stub.
        if (ServerSettings.IsConfigured) builder.Services.AddSingleton<IAuthApi, HttpAuthApi>();
        else builder.Services.AddSingleton<IAuthApi, LocalAuthApi>();
        builder.Services.AddSingleton<ICertificateCheckService, CertificateCheckService>();
        builder.Services.AddSingleton<IAuthService, AuthService>();
        builder.Services.AddSingleton<IAccessGuard, AccessGuard>();
        builder.Services.AddSingleton<ISessionNavigator, SessionNavigator>();

        // Database, repositories, encryption and offline-first sync
        builder.Services.AddSingleton<IAppDatabase, AppDatabase>();
        builder.Services.AddSingleton<IEncryptionService, EncryptionService>();
        builder.Services.AddSingleton<IInventoryRepository, InventoryRepository>();
        builder.Services.AddSingleton<ISyncQueueRepository, SyncQueueRepository>();
        builder.Services.AddSingleton<IInventoryApi, LocalInventoryApi>();   // swap for an HttpClient-based API
        builder.Services.AddSingleton<ISyncService, SyncService>();
        builder.Services.AddSingleton<IInventoryService, InventoryService>();

        // MVVM
        builder.Services.AddSingleton<StoreViewModel>();
        builder.Services.AddSingleton<StorePage>();
        builder.Services.AddSingleton<InventoryViewModel>();
        builder.Services.AddSingleton<InventoryPage>();
        builder.Services.AddSingleton<SettingsViewModel>();
        builder.Services.AddSingleton<SettingsPage>();
        builder.Services.AddSingleton<LogsViewModel>();
        builder.Services.AddSingleton<LogsPage>();
        builder.Services.AddTransient<LoginViewModel>();
        builder.Services.AddTransient<LoginPage>();

        return builder.Build();
    }
}
