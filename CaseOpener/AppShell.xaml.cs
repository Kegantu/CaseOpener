using CaseOpener.Services;
using CaseOpener.ViewModels;

namespace CaseOpener;

public partial class AppShell : Shell
{
    private static readonly string[] Routes = { "store", "inventory", "settings", "logs" };

    private readonly IAppStateService _state;

    public AppShell(IAppStateService state, IDeepLinkService deepLinks, ISessionService session,
        ISessionNavigator navigator)
    {
        InitializeComponent();
        _state = state;
        BindingContext = new AppShellViewModel(session); // decides which tabs this role sees

        // Restore the tab that was open last time.
        var tabs = Items[0];
        var index = Array.IndexOf(Routes, _state.LastRoute);
        if (index >= 0 && index < tabs.Items.Count && Routes[index] != "logs") // Logs is admin-only
            tabs.CurrentItem = tabs.Items[index];

        // Remember the current tab (written to Preferences when the window stops).
        Navigated += (_, e) =>
        {
            var location = e.Current?.Location?.OriginalString ?? string.Empty;
            var route = Routes.FirstOrDefault(r => location.Contains(r, StringComparison.OrdinalIgnoreCase));
            if (route is not null) _state.LastRoute = route;
        };

        // Once the shell is on screen: restore the saved session (or show the login screen),
        // then handle a link that started the app (it waits until somebody is signed in).
        Loaded += async (_, _) =>
        {
            await navigator.StartAsync();
            await deepLinks.OnUiReadyAsync();
        };
    }
}
