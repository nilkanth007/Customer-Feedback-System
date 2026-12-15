using BuildingBlocks.Common.Configuration;

// Small CLI to manage encrypted configuration values (AES-256-GCM).
//   dotnet run --project tools/ConfigEncryptor -- genkey
//   CFS_CONFIG_KEY=<key> dotnet run --project tools/ConfigEncryptor -- encrypt "<secret>"
//   CFS_CONFIG_KEY=<key> dotnet run --project tools/ConfigEncryptor -- decrypt "ENC(...)"
const string Usage = """
    Usage:
      genkey                 Generate a new base64 256-bit master key (store it in CFS_CONFIG_KEY)
      encrypt <plain-text>   Encrypt a value with the key in CFS_CONFIG_KEY -> ENC(...)
      decrypt <ENC(...)>     Decrypt a value with the key in CFS_CONFIG_KEY
    """;

if (args.Length == 0)
{
    await Console.Error.WriteLineAsync(Usage);
    return 1;
}

var key = Environment.GetEnvironmentVariable(ConfigCrypto.MasterKeyVariable);
switch (args[0].ToLowerInvariant())
{
    case "genkey":
        await Console.Out.WriteLineAsync(ConfigCrypto.GenerateKey());
        return 0;
    case "encrypt" or "decrypt" when args.Length < 2:
        await Console.Error.WriteLineAsync(Usage);
        return 1;
    case "encrypt" or "decrypt" when string.IsNullOrWhiteSpace(key):
        await Console.Error.WriteLineAsync($"Set the {ConfigCrypto.MasterKeyVariable} environment variable first (see 'genkey').");
        return 1;
    case "encrypt":
        await Console.Out.WriteLineAsync(ConfigCrypto.Encrypt(args[1], key));
        return 0;
    case "decrypt":
        await Console.Out.WriteLineAsync(ConfigCrypto.Decrypt(args[1], key));
        return 0;
    default:
        await Console.Error.WriteLineAsync(Usage);
        return 1;
}
