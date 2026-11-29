using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using CaseOpener.Services;

// Needed by the system biometric prompt.
[assembly: UsesPermission("android.permission.USE_BIOMETRIC")]

// Profile picture (camera) and country detection (location). The camera is optional, so the app
// stays installable on devices without one.
[assembly: UsesPermission(Android.Manifest.Permission.Camera)]
[assembly: UsesPermission(Android.Manifest.Permission.AccessFineLocation)]
[assembly: UsesPermission(Android.Manifest.Permission.AccessCoarseLocation)]
[assembly: UsesFeature("android.hardware.camera", Required = false)]

namespace CaseOpener;

// DataScheme makes Android route caseopener:// links to this app.
// SingleTop: a link opened while the app is running arrives in OnNewIntent instead of starting a second copy.
[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode |
                           ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter(
    new[] { Intent.ActionView },
    Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable },
    DataScheme = "caseopener")]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        ForwardLink(Intent); // app was started by a link
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        ForwardLink(intent); // app was already running
    }

    private static void ForwardLink(Intent? intent)
    {
        var data = intent?.DataString;
        if (string.IsNullOrEmpty(data) || !Uri.TryCreate(data, UriKind.Absolute, out var uri)) return;

        _ = IPlatformApplication.Current?.Services.GetService<IDeepLinkService>()?.HandleAsync(uri);
    }
}
