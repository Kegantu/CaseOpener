using Microsoft.Extensions.Logging;

namespace CaseOpener.Services;

/// <summary>Checks a runtime permission, asks for it if needed and explains the situation to the user.</summary>
public interface IPermissionService
{
    /// <summary>
    /// True if the permission is granted. Otherwise asks for it; if the user refuses, explains why the app needs it
    /// (<paramref name="rationale"/>) and offers to open the system settings. Never throws because of a refusal.
    /// </summary>
    Task<bool> EnsureAsync<TPermission>(string rationale) where TPermission : Permissions.BasePermission, new();
}

public sealed class PermissionService : IPermissionService
{
    private readonly IDialogService _dialogs;
    private readonly ILogger<PermissionService> _log;

    public PermissionService(IDialogService dialogs, ILogger<PermissionService> log)
    {
        _dialogs = dialogs;
        _log = log;
    }

    public async Task<bool> EnsureAsync<TPermission>(string rationale) where TPermission : Permissions.BasePermission, new()
    {
        var name = typeof(TPermission).Name;

        try
        {
            return await EnsureCoreAsync<TPermission>(name, rationale);
        }
        catch (PermissionException ex)
        {
            // MAUI throws this when the permission is not declared in AndroidManifest.xml / Info.plist / Package.appxmanifest:
            // the system then never shows a prompt. This is a developer mistake, not something the user can fix.
            _log.LogError(ex, "Permission {Permission} is not declared in the app manifest", name);
            await _dialogs.AlertAsync("Permission not declared",
                $"The app manifest does not declare the {name} permission, so the system cannot ask for it.");
            return false;
        }
    }

    private Task<bool> EnsureCoreAsync<TPermission>(string name, string rationale) where TPermission : Permissions.BasePermission, new()
    {
        // Permission calls must run on the main thread.
        return MainThread.InvokeOnMainThreadAsync(async () =>
        {
            var status = await Permissions.CheckStatusAsync<TPermission>();
            _log.LogInformation("Permission {Permission} status before asking: {Status}", name, status);
            if (status == PermissionStatus.Granted) return true;

            if (status == PermissionStatus.Restricted)
            {
                _log.LogWarning("Permission {Permission} is restricted by the device policy", name);
                await _dialogs.AlertAsync("Not allowed", "This device does not allow this permission (parental controls or a company policy).");
                return false;
            }

            // Android says "show rationale" after a first refusal: explain BEFORE asking again.
            if (Permissions.ShouldShowRationale<TPermission>())
            {
                _log.LogInformation("Showing the rationale for {Permission}", name);
                await _dialogs.AlertAsync("Permission needed", rationale, "Continue");
            }

            status = await Permissions.RequestAsync<TPermission>();
            if (status == PermissionStatus.Granted)
            {
                _log.LogInformation("Permission {Permission} granted", name);
                return true;
            }

            _log.LogWarning("Permission {Permission} denied ({Status})", name, status);

            // Carry on without it, but say why it matters and where to change the decision.
            var openSettings = await _dialogs.ConfirmAsync(
                "Permission denied", $"{rationale}\n\nYou can allow it in the app settings.", "Open settings", "Not now");
            if (openSettings) AppInfo.Current.ShowSettingsUI();
            return false;
        });
    }
}
