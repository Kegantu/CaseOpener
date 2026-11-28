using Microsoft.Extensions.Logging;
using Plugin.Maui.Biometric;

namespace CaseOpener.Security;

/// <summary>
/// Fingerprint / Face ID / Windows Hello. Biometrics here only UNLOCK access to a token that is already
/// stored in SecureStorage after a full login: it never replaces the first password login.
/// </summary>
public interface IBiometricService
{
    /// <summary>The device has biometric hardware and the user has enrolled a fingerprint / face / Windows Hello.</summary>
    Task<bool> IsAvailableAsync();

    /// <summary>Shows the system prompt. True only if the user was recognised.</summary>
    Task<bool> AuthenticateAsync(string title, string reason);
}

/// <summary>The only class that touches the Plugin.Maui.Biometric package, so it is easy to swap.</summary>
public sealed class BiometricService : IBiometricService
{
    private readonly ILogger<BiometricService> _log;

    public BiometricService(ILogger<BiometricService> log) => _log = log;

    public async Task<bool> IsAvailableAsync()
    {
        try
        {
            var status = await BiometricAuthenticationService.Default.GetAuthenticationStatusAsync();
            _log.LogDebug("Biometric hardware status: {Status}", status);
            return status == BiometricHwStatus.Success;
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Could not query the biometric hardware");
            return false;
        }
    }

    public async Task<bool> AuthenticateAsync(string title, string reason)
    {
        try
        {
            var response = await BiometricAuthenticationService.Default.AuthenticateAsync(
                new AuthenticationRequest
                {
                    Title = title,
                    Description = reason,
                    NegativeText = "Cancel"
                },
                CancellationToken.None);

            var ok = response.Status == BiometricResponseStatus.Success;
            if (ok) _log.LogInformation("Biometric authentication succeeded");
            else _log.LogWarning("Biometric authentication was not successful: {Status}", response.Status);
            return ok;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Biometric authentication failed with an exception");
            return false;
        }
    }
}
