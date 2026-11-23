using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;

namespace CaseOpener.Services;

/// <summary>Field-level encryption for sensitive values before they are written to SQLite.</summary>
public interface IEncryptionService
{
    /// <summary>Returns "enc1:" + base64(nonce | tag | ciphertext). An empty string stays empty.</summary>
    Task<string> EncryptAsync(string plainText);

    Task<string> DecryptAsync(string cipherText);
}

/// <summary>
/// AES-256-GCM (authenticated encryption: tampering with the stored text is detected on decrypt).
/// A fresh random nonce is generated for every value, so equal notes give different ciphertexts.
/// The 256-bit key is created on first use and kept in the platform's secure storage
/// (Android Keystore / Windows credential store), never in the database.
/// </summary>
public sealed class EncryptionService : IEncryptionService
{
    private const string Prefix = "enc1:";   // format version, lets the scheme change later
    private const string KeyName = "caseopener.db.key";
    private const int KeySize = 32;
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly ILogger<EncryptionService> _log;
    private readonly SemaphoreSlim _keyLock = new(1, 1);
    private byte[]? _key;

    public EncryptionService(ILogger<EncryptionService> log) => _log = log;

    public async Task<string> EncryptAsync(string plainText)
    {
        if (string.IsNullOrEmpty(plainText)) return string.Empty;
        var key = await GetKeyAsync();
        return EncryptCore(key, plainText);
    }

    public async Task<string> DecryptAsync(string cipherText)
    {
        if (string.IsNullOrEmpty(cipherText)) return string.Empty;
        var key = await GetKeyAsync();
        return DecryptCore(key, cipherText);
    }

    // Span<T> can't live in async methods, so the actual crypto is in synchronous helpers.
    private static string EncryptCore(byte[] key, string plainText)
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var data = Encoding.UTF8.GetBytes(plainText);
        var cipher = new byte[data.Length];
        var tag = new byte[TagSize];

        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, data, cipher, tag);

        var blob = new byte[NonceSize + TagSize + cipher.Length];
        Buffer.BlockCopy(nonce, 0, blob, 0, NonceSize);
        Buffer.BlockCopy(tag, 0, blob, NonceSize, TagSize);
        Buffer.BlockCopy(cipher, 0, blob, NonceSize + TagSize, cipher.Length);

        return Prefix + Convert.ToBase64String(blob);
    }

    private static string DecryptCore(byte[] key, string cipherText)
    {
        if (!cipherText.StartsWith(Prefix, StringComparison.Ordinal))
            throw new CryptographicException("Stored value is not in the expected encrypted format.");

        var blob = Convert.FromBase64String(cipherText[Prefix.Length..]);
        if (blob.Length < NonceSize + TagSize)
            throw new CryptographicException("Stored value is too short.");

        var nonce = blob.AsSpan(0, NonceSize);
        var tag = blob.AsSpan(NonceSize, TagSize);
        var cipher = blob.AsSpan(NonceSize + TagSize);
        var plain = new byte[cipher.Length];

        using var aes = new AesGcm(key, TagSize);
        aes.Decrypt(nonce, cipher, tag, plain);

        return Encoding.UTF8.GetString(plain);
    }

    private async Task<byte[]> GetKeyAsync()
    {
        if (_key is not null) return _key;

        await _keyLock.WaitAsync();
        try
        {
            if (_key is not null) return _key;

            var stored = await ReadStoredKeyAsync();
            if (stored is not null)
            {
                _key = Convert.FromBase64String(stored);
            }
            else
            {
                _key = RandomNumberGenerator.GetBytes(KeySize);
                await WriteStoredKeyAsync(Convert.ToBase64String(_key));
            }
            return _key;
        }
        finally
        {
            _keyLock.Release();
        }
    }

    private async Task<string?> ReadStoredKeyAsync()
    {
        try
        {
            return await SecureStorage.Default.GetAsync(KeyName);
        }
        catch (Exception ex)
        {
            // Happens e.g. on an unpackaged Windows build or an emulator without a lock screen.
            _log.LogWarning(ex, "SecureStorage unavailable: reading the key from Preferences (less secure)");
            var value = Preferences.Get(KeyName, string.Empty);
            return value.Length == 0 ? null : value;
        }
    }

    private async Task WriteStoredKeyAsync(string value)
    {
        try
        {
            await SecureStorage.Default.SetAsync(KeyName, value);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "SecureStorage unavailable: storing the key in Preferences (less secure)");
            Preferences.Set(KeyName, value);
        }
    }
}
