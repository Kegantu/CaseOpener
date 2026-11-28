using CaseOpener.Models;
using Microsoft.Extensions.Logging;

namespace CaseOpener.Services;

/// <summary>
/// The second, mandatory line of defence (the first is hiding the control with a binding):
/// every protected command asks this before it does anything, so a control that was un-hidden
/// or a command called some other way still can't do the action.
/// </summary>
public interface IAccessGuard
{
    /// <summary>True if the current user has the role. Otherwise logs it, explains it to the user and returns false.</summary>
    Task<bool> RequireAsync(UserRole role, string action);
}

public sealed class AccessGuard : IAccessGuard
{
    private readonly ISessionService _session;
    private readonly IDialogService _dialogs;
    private readonly ILogger<AccessGuard> _log;

    public AccessGuard(ISessionService session, IDialogService dialogs, ILogger<AccessGuard> log)
    {
        _session = session;
        _dialogs = dialogs;
        _log = log;
    }

    public async Task<bool> RequireAsync(UserRole role, string action)
    {
        if (_session.IsInRole(role)) return true;

        _log.LogWarning("Access denied: {User} (role {Role}) tried '{Action}' which needs {Required}",
            _session.CurrentUser?.Login ?? "nobody", _session.CurrentRole?.ToString() ?? "none", action, role);

        var message = _session.IsAuthenticated
            ? $"“{action}” is available to the {role.DisplayName()} role only.\nYou are signed in as {_session.UserText}."
            : "Please sign in first.";

        await _dialogs.AlertAsync("Access denied", message);
        return false;
    }
}
