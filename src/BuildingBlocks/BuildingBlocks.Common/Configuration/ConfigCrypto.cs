using System.Security.Cryptography;
using System.Text;

namespace BuildingBlocks.Common.Configuration;

/// <summary>
/// AES-256-GCM helper used to encrypt sensitive configuration values (connection strings,
/// signing keys, passwords). Encrypted values are stored as <c>ENC(base64)</c> in JSON files or
/// environment variables and decrypted at startup with the master key held in the
/// <c>CFS_CONFIG_KEY</c> environment variable (never in source control).
/// </summary>
public static class ConfigCrypto
{
    public const string Prefix = "ENC(";
    public const string Suffix = ")";
    public const string MasterKeyVariable = "CFS_CONFIG_KEY";

    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int KeySize = 32;

    public static bool IsEncrypted(string? value) =>
        value is not null && value.StartsWith(Prefix, StringComparison.Ordinal) && value.EndsWith(Suffix, StringComparison.Ordinal);

    public static string GenerateKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(KeySize));

    public static string Encrypt(string plainText, string base64Key)
    {
        var key = ParseKey(base64Key);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var plainBytes = Encoding.UTF8.GetBytes(plainText);
        var cipher = new byte[plainBytes.Length];
        var tag = new byte[TagSize];

        using (var aes = new AesGcm(key, TagSize))
        {
            aes.Encrypt(nonce, plainBytes, cipher, tag);
        }

        var payload = new byte[NonceSize + TagSize + cipher.Length];
        nonce.CopyTo(payload, 0);
        tag.CopyTo(payload, NonceSize);
        cipher.CopyTo(payload, NonceSize + TagSize);
        return Prefix + Convert.ToBase64String(payload) + Suffix;
    }

    public static string Decrypt(string encryptedValue, string base64Key)
    {
        if (!IsEncrypted(encryptedValue))
        {
            throw new FormatException("Value is not in ENC(...) format.");
        }

        var key = ParseKey(base64Key);
        var payload = Convert.FromBase64String(encryptedValue[Prefix.Length..^Suffix.Length]);
        if (payload.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("Encrypted payload is too short.");
        }

        var nonce = payload.AsSpan(0, NonceSize);
        var tag = payload.AsSpan(NonceSize, TagSize);
        var cipher = payload.AsSpan(NonceSize + TagSize);
        var plain = new byte[cipher.Length];

        using (var aes = new AesGcm(key, TagSize))
        {
            aes.Decrypt(nonce, cipher, tag, plain);
        }

        return Encoding.UTF8.GetString(plain);
    }

    private static byte[] ParseKey(string base64Key)
    {
        byte[] key;
        try
        {
            key = Convert.FromBase64String(base64Key);
        }
        catch (FormatException ex)
        {
            throw new CryptographicException($"{MasterKeyVariable} must be a base64-encoded 256-bit key.", ex);
        }

        return key.Length == KeySize
            ? key
            : throw new CryptographicException($"{MasterKeyVariable} must be a base64-encoded 256-bit key.");
    }
}
