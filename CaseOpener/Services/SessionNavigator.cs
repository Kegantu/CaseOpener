using CaseOpener.Views;
using Microsoft.Extensions.Logging;

namespace CaseOpener.Services;

/// <summary>
/// Shows the login screen (as a full-screen modal over the shell) whenever nobody is signed in,
/// and closes it again after a sign-in. Keeps that navigation out of the ViewModels.
/// </summary>
public interface ISessionNavigator
{
    /// <summary>Called once, when the shell is on screen: restores a saved session or asks for a login.</summary>
    Task StartAsync();
}

public sealed class SessionNavigator : ISessionNavigator
{
    private readonly IAuthService _auth;
    private readonly ISessionService _session;
    private readonly IDeepLinkService _deepLinks;
    private readonly IServiceProvider _services;
    private readonly ILogger<SessionNavigator> _log;

    private bool _started;
    private bool _loginOpen;

    public SessionNavigator(IAuthService auth, ISessionService session, IDeepLinkService deepLinks,
        IServiceProvider services, ILogger<SessionNavigator> log)
    {
        _auth = auth;
        _session = session;
        _deepLinks = deepLinks;
        _services = services;
        _log = log;
    }

    public async Task StartAsync()
    {
        if (_started) return;
        _started = true;

        await _auth.TryRestoreSessionAsync();
        await SyncAsync(interactive: false);

        // Subscribe only now, so restoring the saved session doesn't count as an interactive sign-in
        // (which would jump to the Store tab instead of keeping the tab from last time).
        _session.SessionChanged += (_, _) => MainThread.BeginInvokeOnMainThread(async () =>
        {
            try { await SyncAsync(interactive: true); }
            catch (Exception ex) { _log.LogError(ex, "Could not update the login screen"); }
        });
    }

    private async Task SyncAsync(bool interactive)
    {
        if (Shell.Current is not { } shell) return;

        if (!_session.IsAuthenticated)
        {
            if (_loginOpen) return;
            _loginOpen = true;
            _log.LogInformation("Showing the login screen");
            await shell.Navigation.PushModalAsync(_services.GetRequiredService<LoginPage>(), animated: false);
            return;
        }

        if (_loginOpen)
        {
            _loginOpen = false;
            await shell.Navigation.PopModalAsync(animated: false);
        }

        // After an interactive sign-in start on the Store tab (the previous user's tab may not exist for this role).
        if (interactive) await shell.GoToAsync("//store");

        // A deep link that arrived while nobody was signed in is processed now.
        await _deepLinks.OnUiReadyAsync();
    }
}
