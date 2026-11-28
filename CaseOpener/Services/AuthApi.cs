using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CaseOpener.Models;
using CaseOpener.Security;

namespace CaseOpener.Services;

public sealed record AuthToken(string AccessToken, DateTime ExpiresAtUtc);

/// <summary>The server side of the login. Implement with an HttpClient (POST /auth/login) for a real backend.</summary>
public interface IAuthApi
{
    /// <summary>Returns a token, or null when the login / password are wrong. Throws if the server can't be reached.</summary>
    Task<AuthToken?> AuthenticateAsync(string login, string password);
}

/// <summary>
/// Stub "server" (the lab allows one): two built-in accounts, answers with a signed JWT that carries the role.
///   player / player123  ->  Player
///   admin  / admin123   ->  Administrator
/// The passwords are kept only as salted hashes and compared in constant time.
/// </summary>
public sealed class LocalAuthApi : IAuthApi
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(8);
    private static readonly byte[] SigningKey = Encoding.UTF8.GetBytes("caseopener-demo-signing-key-not-a-secret");
    private const string Salt = "caseopener-demo-salt";

    private sealed record Account(string Login, string DisplayName, UserRole Role, byte[] PasswordHash);

    private static readonly Account[] Accounts =
    {
        new("player", "Player One", UserRole.Player, Hash("player123")),
        new("admin", "Administrator", UserRole.Administrator, Hash("admin123"))
    };

    public async Task<AuthToken?> AuthenticateAsync(string login, string password)
    {
        await Task.Delay(400); // pretend network latency, so the "Signing in…" state is visible

        var account = Accounts.FirstOrDefault(a => a.Login.Equals(login, StringComparison.OrdinalIgnoreCase));
        var hash = Hash(password);

        // Compare even when the login is unknown, so the response time does not reveal which logins exist.
        var expected = account?.PasswordHash ?? new byte[hash.Length];
        var passwordOk = CryptographicOperations.FixedTimeEquals(hash, expected);

        if (account is null || !passwordOk) return null;

        var expires = DateTime.UtcNow.Add(TokenLifetime);
        return new AuthToken(CreateJwt(account, expires), expires);
    }

    private static byte[] Hash(string password) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(Salt + password));

    private static string CreateJwt(Account account, DateTime expiresUtc)
    {
        var header = JwtReader.Base64UrlEncode(Encoding.UTF8.GetBytes("""{"alg":"HS256","typ":"JWT"}"""));
        var payload = JwtReader.Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
        {
            ["sub"] = account.Login,
            ["name"] = account.DisplayName,
            ["role"] = account.Role.ToString(),
            ["iat"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ["exp"] = new DateTimeOffset(expiresUtc).ToUnixTimeSeconds()
        }));

        var signature = JwtReader.Base64UrlEncode(
            HMACSHA256.HashData(SigningKey, Encoding.UTF8.GetBytes($"{header}.{payload}")));

        return $"{header}.{payload}.{signature}";
    }
}
