using Microsoft.Extensions.Configuration;

namespace BuildingBlocks.Common.Configuration;

public static class EncryptedConfigurationExtensions
{
    /// <summary>
    /// Scans every configuration value loaded so far (JSON files, user-secrets, environment
    /// variables...) and transparently replaces <c>ENC(...)</c> values with their decrypted
    /// plain text. Call after all other configuration sources have been added.
    /// </summary>
    public static IConfigurationManager DecryptEncryptedValues(this IConfigurationManager configuration)
    {
        var encrypted = configuration.AsEnumerable()
            .Where(kv => ConfigCrypto.IsEncrypted(kv.Value))
            .ToList();

        if (encrypted.Count == 0)
        {
            return configuration;
        }

        var key = configuration[ConfigCrypto.MasterKeyVariable] ?? Environment.GetEnvironmentVariable(ConfigCrypto.MasterKeyVariable);
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new InvalidOperationException(
                $"Configuration contains encrypted values but the {ConfigCrypto.MasterKeyVariable} environment variable is not set.");
        }

        var decrypted = encrypted.ToDictionary(kv => kv.Key, kv => (string?)ConfigCrypto.Decrypt(kv.Value!, key));
        configuration.AddInMemoryCollection(decrypted);
        return configuration;
    }
}
