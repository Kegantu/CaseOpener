using System.Net;
using System.Net.Http.Json;
using CaseOpener.Security;
using Microsoft.Extensions.Logging;

namespace CaseOpener.Services;

/// <summary>
/// The real login request: POST {AuthBaseUrl}/auth/login with {"login","password"}, answer {"accessToken","expiresAtUtc"}.
/// Every request goes through <see cref="PinnedHttpClient"/>, so the password is only sent to a server
/// whose certificate matches the pins in <see cref="ServerSettings"/>.
/// </summary>
public sealed class HttpAuthApi : IAuthApi
{
    private sealed record LoginRequest(string Login, string Password);
    private sealed record LoginResponse(string AccessToken, DateTime ExpiresAtUtc);

    private readonly ILogger<HttpAuthApi> _log;

    public HttpAuthApi(ILogger<HttpAuthApi> log) => _log = log;

    public async Task<AuthToken?> AuthenticateAsync(string login, string password)
    {
        var baseUrl = ServerSettings.AuthBaseUrl?.TrimEnd('/')
                      ?? throw new InvalidOperationException("ServerSettings.AuthBaseUrl is not set.");

        if (!baseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The auth server must use https.");

        using var client = new PinnedHttpClient();
        try
        {
            using var response = await client.Http.PostAsJsonAsync($"{baseUrl}/auth/login", new LoginRequest(login, password));

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) return null;
            response.EnsureSuccessStatusCode();

            var body = await response.Content.ReadFromJsonAsync<LoginResponse>();
            return body is null ? null : new AuthToken(body.AccessToken, body.ExpiresAtUtc);
        }
        catch (HttpRequestException ex) when (client.LastResult is { Passed: false } failed)
        {
            // The TLS handshake was refused by our own check: the server is not who we expect.
            _log.LogError("Certificate pinning failed for {Url}: {Reason}. Presented pins: {Pins}",
                baseUrl, failed.Reason, string.Join(", ", failed.PresentedPins));
            throw new CertificatePinningException(failed.Reason, ex);
        }
    }
}
