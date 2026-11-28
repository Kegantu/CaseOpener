using CaseOpener.Security;
using Microsoft.Extensions.Logging;

namespace CaseOpener.Services;

/// <summary>Diagnostics: connects to a server with the pinned client and reports what its certificate looks like.</summary>
public interface ICertificateCheckService
{
    Task<PinCheckResult> CheckAsync(string url);
}

public sealed class CertificateCheckService : ICertificateCheckService
{
    private readonly ILogger<CertificateCheckService> _log;

    public CertificateCheckService(ILogger<CertificateCheckService> log) => _log = log;

    public async Task<PinCheckResult> CheckAsync(string url)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return new PinCheckResult(false, "Enter an https:// address.", Array.Empty<string>());

        using var client = new PinnedHttpClient(timeout: TimeSpan.FromSeconds(10));
        try
        {
            using var response = await client.Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
            _log.LogInformation("Certificate check of {Host}: passed (HTTP {Status})", uri.Host, (int)response.StatusCode);
            return client.LastResult ?? new PinCheckResult(true, "Connected.", Array.Empty<string>());
        }
        catch (Exception ex)
        {
            if (client.LastResult is { Passed: false } failed)
            {
                _log.LogWarning("Certificate check of {Host}: REJECTED – {Reason} Presented pins: {Pins}",
                    uri.Host, failed.Reason, string.Join(", ", failed.PresentedPins));
                return failed;
            }

            _log.LogWarning(ex, "Certificate check of {Host}: could not connect", uri.Host);
            return new PinCheckResult(false, $"Could not connect: {ex.Message}", Array.Empty<string>());
        }
    }
}
