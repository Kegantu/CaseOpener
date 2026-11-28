namespace CaseOpener.Security;

/// <summary>
/// Where the real auth server is and which certificates the app trusts for it.
/// Leave <see cref="AuthBaseUrl"/> empty to keep using the built-in stub server (no network at all).
/// </summary>
public static class ServerSettings
{
    /// <summary>For example "https://api.example.com". Must be https.</summary>
    public static string? AuthBaseUrl => null;

    public static bool IsConfigured => !string.IsNullOrWhiteSpace(AuthBaseUrl);

    /// <summary>
    /// Pins per host: "sha256/" + Base64 of the SHA-256 of the certificate's public key (SPKI).
    /// Give two or more (the current key and a backup / the intermediate CA) so a certificate rotation
    /// does not lock every installed app out. Get the value from Settings → Diagnostics → "Check server certificate".
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> Pins =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            // ["api.example.com"] = new[] { "sha256/AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=", "sha256/BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB=" },
        };
}
