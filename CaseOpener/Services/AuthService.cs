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
}

public sealed class AuthService : IAuthService
{
    private const string TokenKey = "auth_token";

    private readonly IAuthApi _api;
    private readonly ISessionService _session;
    private readonly ILogger<AuthService> _log;

    public AuthService(IAuthApi api, ISessionService session, ILogger<AuthService> log)
    {
        _api = api;
        _session = session;
        _log = log;
    }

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

        _session.SignIn(user);
        _log.LogInformation("Session restored for {Login} ({Role})", user.Login, user.Role);
        return true;
    }

    public Task LogoutAsync()
    {
        var who = _session.CurrentUser?.Login;
        RemoveToken();
        _session.SignOut();
        _log.LogInformation("User {Login} signed out", who);
        return Task.CompletedTask;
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
