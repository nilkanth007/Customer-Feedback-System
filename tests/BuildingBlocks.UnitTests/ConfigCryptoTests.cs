using System.Security.Cryptography;
using BuildingBlocks.Common.Configuration;
using Microsoft.Extensions.Configuration;

namespace BuildingBlocks.UnitTests;

public class ConfigCryptoTests
{
    private readonly string _key = ConfigCrypto.GenerateKey();

    [Fact]
    public void Encrypt_then_Decrypt_returns_original_value()
    {
        var encrypted = ConfigCrypto.Encrypt("Server=db;Password=S3cret!", _key);

        Assert.True(ConfigCrypto.IsEncrypted(encrypted));
        Assert.DoesNotContain("S3cret", encrypted);
        Assert.Equal("Server=db;Password=S3cret!", ConfigCrypto.Decrypt(encrypted, _key));
    }

    [Fact]
    public void Encrypt_uses_random_nonce()
    {
        Assert.NotEqual(ConfigCrypto.Encrypt("same", _key), ConfigCrypto.Encrypt("same", _key));
    }

    [Fact]
    public void Decrypt_with_wrong_key_fails()
    {
        var encrypted = ConfigCrypto.Encrypt("value", _key);

        Assert.ThrowsAny<CryptographicException>(() => ConfigCrypto.Decrypt(encrypted, ConfigCrypto.GenerateKey()));
    }

    [Fact]
    public void Decrypt_tampered_payload_fails()
    {
        var encrypted = ConfigCrypto.Encrypt("value", _key);
        var bytes = Convert.FromBase64String(encrypted[4..^1]);
        bytes[^1] ^= 0xFF;
        var tampered = $"ENC({Convert.ToBase64String(bytes)})";

        Assert.ThrowsAny<CryptographicException>(() => ConfigCrypto.Decrypt(tampered, _key));
    }

    [Theory]
    [InlineData("not-base64!")]
    [InlineData("AAAA")]
    public void Invalid_key_is_rejected(string key)
    {
        Assert.ThrowsAny<CryptographicException>(() => ConfigCrypto.Encrypt("value", key));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("plain", false)]
    [InlineData("ENC(abc)", true)]
    [InlineData("ENC(abc", false)]
    public void IsEncrypted_detects_format(string? value, bool expected) => Assert.Equal(expected, ConfigCrypto.IsEncrypted(value));

    [Fact]
    public void Decrypt_rejects_non_encrypted_value() =>
        Assert.Throws<FormatException>(() => ConfigCrypto.Decrypt("plain", _key));

    [Fact]
    public void Decrypt_rejects_too_short_payload() =>
        Assert.ThrowsAny<CryptographicException>(() => ConfigCrypto.Decrypt("ENC(AAAA)", _key));

    [Fact]
    public void DecryptEncryptedValues_replaces_encrypted_configuration_values()
    {
        var configuration = new ConfigurationManager();
        configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            [ConfigCrypto.MasterKeyVariable] = _key,
            ["ConnectionStrings:Db"] = ConfigCrypto.Encrypt("secret-connection", _key),
            ["Plain"] = "unchanged",
        });

        configuration.DecryptEncryptedValues();

        Assert.Equal("secret-connection", configuration["ConnectionStrings:Db"]);
        Assert.Equal("unchanged", configuration["Plain"]);
    }

    [Fact]
    public void DecryptEncryptedValues_without_master_key_throws()
    {
        var configuration = new ConfigurationManager();
        configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Secret"] = ConfigCrypto.Encrypt("x", _key) });

        if (Environment.GetEnvironmentVariable(ConfigCrypto.MasterKeyVariable) is null)
        {
            Assert.Throws<InvalidOperationException>(() => configuration.DecryptEncryptedValues());
        }
    }

    [Fact]
    public void DecryptEncryptedValues_is_noop_without_encrypted_values()
    {
        var configuration = new ConfigurationManager();
        configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Key"] = "value" });

        configuration.DecryptEncryptedValues();

        Assert.Equal("value", configuration["Key"]);
    }
}
