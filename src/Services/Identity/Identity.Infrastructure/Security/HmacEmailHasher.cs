using System.Security.Cryptography;
using System.Text;
using Identity.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace Identity.Infrastructure.Security;

/// <summary>
/// Deterministic HMAC-SHA256 of the normalized email. Because the email column itself is
/// encrypted with a randomized cipher, this keyed hash is what the unique index and lookups use.
/// </summary>
public sealed class HmacEmailHasher : IEmailHasher
{
    private readonly byte[] _key;

    public HmacEmailHasher(IOptions<EncryptionOptions> options) => _key = Encoding.UTF8.GetBytes(options.Value.EmailHashKey);

    public string Hash(string email)
    {
        var normalized = email.Trim().ToUpperInvariant();
        return Convert.ToHexString(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(normalized)));
    }
}
