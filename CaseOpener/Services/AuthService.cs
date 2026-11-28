using CaseOpener.Security;
using Microsoft.Extensions.Logging;

namespace CaseOpener.Services;

public sealed record LoginResult(bool Success, string? Error = null);

public interface IAuthService
{
    Task<LoginResult> LoginAsync(string login, string password);

    /// <summary>On start-up: signs in again from the token kept in SecureStorage, if it is still valid.</summary>
    Task<bool> TryRestoreSessionAsync();

    Task LogoutAsync();

    Task<string?> GetTokenAsync();

    // ---- Biometric sign-in (an alternative to the password for a user whose token is already stored) ----

    /// <summary>The user switched "sign in with biometrics" on (saved in Preferences).</summary>
    bool IsBiometricEnabled { get; }

    /// <summary>Turns it on (after the user proves who they are with the system prompt) or off. Returns the resulting state.</summary>
    Task<LoginResult> SetBiometricEnabledAsync(bool enabled);

    /// <summary>True when biometrics are enabled, the device supports them and a valid token is stored.</summary>
    Task<bool> CanSignInWithBiometricsAsync();

    /// <summary>Asks for the fingerprint / face and, if recognised, signs in with the stored token.</summary>
    Task<LoginResult> LoginWithBiometricsAsync();
}

public sealed class AuthService : IAuthService
{
    private const string TokenKey = "auth_token";
    private const string BiometricKey = "auth_biometric_enabled";

    private readonly IAuthApi _api;
    private readonly ISessionService _session;
    private readonly IBiometricService _biometrics;
    private readonly ILogger<AuthService> _log;

    public AuthService(IAuthApi api, ISessionService session, IBiometricService biometrics, ILogger<AuthService> log)
    {
        _api = api;
        _session = session;
        _biometrics = biometrics;
        _log = log;
    }

    public bool IsBiometricEnabled => Preferences.Get(BiometricKey, false);

    public async Task<LoginResult> LoginAsync(string login, string password)
    {
        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrEmpty(password))
            return new LoginResult(false, "Enter your login and password.");

        login = login.Trim();

        AuthToken? token;
        try
        {
            token = await _api.AuthenticateAsync(login, password);
        }
        catch (CertificatePinningException ex)
        {
            // Possible man-in-the-middle: the password was NOT sent. Do not retry silently.
            _log.LogError(ex, "Login blocked: the server certificate failed pinning (login {Login})", login);
            return new LoginResult(false, "The secure connection to the server could not be verified. Do not use this network.");
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Login request failed for {Login}", login);
            return new LoginResult(false, "The server is not reachable. Try again later.");
        }

        if (token is null)
        {
            _log.LogWarning("Failed sign-in attempt for {Login}", login); // never log the password
            return new LoginResult(false, "Wrong login or password.");
        }

        var user = JwtReader.TryRead(token.AccessToken);
        if (user is null)
        {
            _log.LogError("The server returned a token the app cannot read (login {Login})", login);
            return new LoginResult(false, "The server returned an invalid response.");
        }

        // A different person signing in with a password must not inherit the previous user's biometric shortcut.
        var previous = JwtReader.TryRead(await GetTokenAsync());
        if (previous is not null && !previous.Login.Equals(user.Login, StringComparison.OrdinalIgnoreCase))
            Preferences.Remove(BiometricKey);

        await SaveTokenAsync(token.AccessToken);
        _session.SignIn(user);

        _log.LogInformation("User {Login} signed in with role {Role}", user.Login, user.Role);
        return new LoginResult(true);
    }

    public async Task<bool> TryRestoreSessionAsync()
    {
        var token = await GetTokenAsync();
        var user = JwtReader.TryRead(token);

        if (user is null)
        {
            if (token is not null)
            {
                _log.LogWarning("Stored token is unreadable and was removed");
                RemoveToken();
            }
            return false;
        }

        if (user.IsExpired)
        {
            _log.LogInformation("Stored token of {Login} has expired: sign in again", user.Login);
            RemoveToken();
            return false;
        }

        if (IsBiometricEnabled)
        {
            // The token is there, but it may only be used after the user passes the biometric check on the login screen.
            _log.LogInformation("Stored token found for {Login}; waiting for biometric confirmation", user.Login);
            return false;
        }

        _session.SignIn(user);
        _log.LogInformation("Session restored for {Login} ({Role})", user.Login, user.Role);
        return true;
    }

    public Task LogoutAsync()
    {
        var who = _session.CurrentUser?.Login;

        // With biometrics on, signing out only locks the app: the token stays in SecureStorage so the next
        // sign-in can be done with a fingerprint / face. Without it the token is deleted.
        if (!IsBiometricEnabled) RemoveToken();

        _session.SignOut();
        _log.LogInformation("User {Login} signed out (token kept for biometrics: {Kept})", who, IsBiometricEnabled);
        return Task.CompletedTask;
    }

    public async Task<LoginResult> SetBiometricEnabledAsync(bool enabled)
    {
        if (!enabled)
        {
            Preferences.Remove(BiometricKey);
            _log.LogInformation("Biometric sign-in turned off");

            // If nobody is signed in, the kept token is no longer needed.
            if (!_session.IsAuthenticated) RemoveToken();
            return new LoginResult(true);
        }

        if (!_session.IsAuthenticated || JwtReader.TryRead(await GetTokenAsync()) is null)
            return new LoginResult(false, "Sign in with your password first.");

        if (!await _biometrics.IsAvailableAsync())
            return new LoginResult(false, "No fingerprint / face / Windows Hello is set up on this device.");

        if (!await _biometrics.AuthenticateAsync("Turn on biometric sign-in", "Confirm it is you"))
            return new LoginResult(false, "Biometric check was cancelled or failed.");

        Preferences.Set(BiometricKey, true);
        _log.LogInformation("Biometric sign-in turned on for {Login}", _session.CurrentUser?.Login);
        return new LoginResult(true);
    }

    public async Task<bool> CanSignInWithBiometricsAsync()
    {
        if (!IsBiometricEnabled) return false;

        var user = JwtReader.TryRead(await GetTokenAsync());
        if (user is null || user.IsExpired) return false;

        return await _biometrics.IsAvailableAsync();
    }

    public async Task<LoginResult> LoginWithBiometricsAsync()
    {
        var user = JwtReader.TryRead(await GetTokenAsync());
        if (!IsBiometricEnabled || user is null || user.IsExpired)
            return new LoginResult(false, "Biometric sign-in is not available. Use your password.");

        if (!await _biometrics.AuthenticateAsync("Sign in", $"Confirm it is you, {user.DisplayName}"))
        {
            _log.LogWarning("Biometric sign-in failed or cancelled for {Login}", user.Login);
            return new LoginResult(false, "Biometric check failed. Use your password.");
        }

        _session.SignIn(user);
        _log.LogInformation("User {Login} signed in with biometrics ({Role})", user.Login, user.Role);
        return new LoginResult(true);
    }

    public async Task<string?> GetTokenAsync()
    {
        try
        {
            return await SecureStorage.Default.GetAsync(TokenKey);
        }
        catch (Exception ex)
        {
            // Happens when the OS secure store is unavailable (e.g. an unpackaged Windows build).
            _log.LogWarning(ex, "SecureStorage unavailable: reading the token from Preferences (less secure)");
            var value = Preferences.Get(TokenKey, string.Empty);
            return value.Length == 0 ? null : value;
        }
    }

    private async Task SaveTokenAsync(string token)
    {
        try
        {
            await SecureStorage.Default.SetAsync(TokenKey, token);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "SecureStorage unavailable: storing the token in Preferences (less secure)");
            Preferences.Set(TokenKey, token);
        }
    }

    private void RemoveToken()
    {
        try { SecureStorage.Default.Remove(TokenKey); }
        catch (Exception ex) { _log.LogWarning(ex, "Could not remove the token from SecureStorage"); }
        Preferences.Remove(TokenKey); // in case the fallback was used
    }
}
