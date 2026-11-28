using System.Text;
using System.Text.Json;
using CaseOpener.Models;

namespace CaseOpener.Security;

/// <summary>What the app reads from the access token.</summary>
public sealed record SessionUser(string Login, string DisplayName, UserRole Role, DateTime ExpiresAtUtc)
{
    public bool IsExpired => ExpiresAtUtc <= DateTime.UtcNow;
}

/// <summary>
/// Reads the claims (sub, name, role, exp) from a JWT: this is how the server tells the client the user's role.
/// The client only READS the token to know what to show. It cannot verify the signature (the key stays on the server),
/// so the real enforcement of a role always has to happen on the server as well.
/// </summary>
public static class JwtReader
{
    public static SessionUser? TryRead(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;

        var parts = token.Split('.');
        if (parts.Length != 3) return null;

        try
        {
            using var doc = JsonDocument.Parse(Base64UrlDecode(parts[1]));
            var root = doc.RootElement;

            var login = root.GetProperty("sub").GetString();
            var name = root.TryGetProperty("name", out var n) ? n.GetString() : login;
            var roleText = root.GetProperty("role").GetString();
            var exp = root.GetProperty("exp").GetInt64();

            if (string.IsNullOrEmpty(login) || !Enum.TryParse<UserRole>(roleText, out var role))
                return null;

            return new SessionUser(login, name ?? login, role, DateTimeOffset.FromUnixTimeSeconds(exp).UtcDateTime);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException
                                       or InvalidOperationException)
        {
            return null; // a damaged token is the same as no token
        }
    }

    public static string Base64UrlEncode(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[] Base64UrlDecode(string text)
    {
        var s = text.Replace('-', '+').Replace('_', '/');
        s = s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=');
        return Convert.FromBase64String(s);
    }

    public static string Utf8(byte[] bytes) => Encoding.UTF8.GetString(bytes);
}
