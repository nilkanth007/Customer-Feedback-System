using Microsoft.AspNetCore.DataProtection;

namespace Identity.Infrastructure.Security;

/// <summary>Encrypts individual column values (personal data) at rest.</summary>
public interface IFieldEncryptor
{
    string Encrypt(string plainText);

    string Decrypt(string cipherText);
}

/// <summary>
/// Field encryption using ASP.NET Core Data Protection (AES-256-CBC + HMACSHA256 by default).
/// The key ring is persisted in the Identity database so every instance can decrypt; in
/// production it should additionally be protected with a certificate or Azure Key Vault.
/// </summary>
public sealed class DataProtectionFieldEncryptor : IFieldEncryptor
{
    private const string Purpose = "CFS.Identity.PersonalData.v1";
    private readonly IDataProtector _protector;

    public DataProtectionFieldEncryptor(IDataProtectionProvider provider) => _protector = provider.CreateProtector(Purpose);

    public string Encrypt(string plainText) => _protector.Protect(plainText);

    public string Decrypt(string cipherText) => _protector.Unprotect(cipherText);
}
