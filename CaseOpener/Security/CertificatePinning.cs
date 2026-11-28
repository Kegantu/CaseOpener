using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace CaseOpener.Security;

/// <summary>Result of checking one server certificate. <see cref="PresentedPins"/> lists what the server really sent.</summary>
public sealed record PinCheckResult(bool Passed, string Reason, IReadOnlyList<string> PresentedPins);

/// <summary>Thrown when the server's certificate is not the expected one (possible man-in-the-middle).</summary>
public sealed class CertificatePinningException : Exception
{
    public CertificatePinningException(string message, Exception? inner = null) : base(message, inner) { }
}

public static class CertificatePinValidator
{
    /// <summary>"sha256/…" of the certificate's public key. The key survives a certificate renewal, the certificate itself does not.</summary>
    public static string PinOf(X509Certificate2 certificate) =>
        "sha256/" + Convert.ToBase64String(SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo()));

    /// <summary>
    /// Two conditions, both required:
    /// 1. the operating system accepts the certificate chain (valid, not expired, right host name), and
    /// 2. the public key of the server certificate (or of one of its CA certificates) is on the pin list for this host.
    /// With no pins configured for the host the check FAILS: a missing pin must never mean "trust everything".
    /// </summary>
    public static PinCheckResult Validate(string host, X509Certificate2? certificate, X509Chain? chain,
        SslPolicyErrors errors, IReadOnlyDictionary<string, string[]> pins)
    {
        var presented = new List<string>();
        if (certificate is not null) presented.Add(PinOf(certificate));
        if (chain is not null)
            foreach (var element in chain.ChainElements)
            {
                var pin = PinOf(element.Certificate);
                if (!presented.Contains(pin)) presented.Add(pin);
            }

        if (certificate is null)
            return new PinCheckResult(false, "The server sent no certificate.", presented);

        if (errors != SslPolicyErrors.None)
            return new PinCheckResult(false, $"The certificate is not trusted by the system ({errors}).", presented);

        if (!pins.TryGetValue(host, out var expected) || expected.Length == 0)
            return new PinCheckResult(false, $"No pin is configured for {host}.", presented);

        return presented.Any(p => expected.Contains(p, StringComparer.Ordinal))
            ? new PinCheckResult(true, "Certificate matches a pinned public key.", presented)
            : new PinCheckResult(false, "The certificate does not match any pinned key.", presented);
    }
}

/// <summary>An HttpClient that only talks to servers whose certificate passes <see cref="CertificatePinValidator"/>.</summary>
public sealed class PinnedHttpClient : IDisposable
{
    public PinnedHttpClient(IReadOnlyDictionary<string, string[]>? pins = null, TimeSpan? timeout = null)
    {
        var expected = pins ?? ServerSettings.Pins;

        var handler = new HttpClientHandler
        {
            // The same hook as in the lab text: runs for every TLS handshake, before any request data is sent.
            ServerCertificateCustomValidationCallback = (message, certificate, chain, errors) =>
            {
                var host = message.RequestUri?.Host ?? string.Empty;
                LastResult = CertificatePinValidator.Validate(host, certificate, chain, errors, expected);
                return LastResult.Passed;
            }
        };

        Http = new HttpClient(handler) { Timeout = timeout ?? TimeSpan.FromSeconds(15) };
    }

    public HttpClient Http { get; }

    /// <summary>The outcome of the last certificate check (null if no TLS handshake happened, e.g. no network).</summary>
    public PinCheckResult? LastResult { get; private set; }

    public void Dispose() => Http.Dispose();
}
