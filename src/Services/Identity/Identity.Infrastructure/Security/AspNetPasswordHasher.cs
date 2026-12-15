using Identity.Application.Abstractions;
using Microsoft.AspNetCore.Identity;

namespace Identity.Infrastructure.Security;

/// <summary>
/// Wraps ASP.NET Core Identity's PBKDF2 (HMAC-SHA512, 100k iterations, per-user salt) hasher.
/// </summary>
public sealed class AspNetPasswordHasher : Application.Abstractions.IPasswordHasher
{
    private static readonly object Subject = new();
    private static readonly PasswordHasher<object> Hasher = new();
    private static readonly Lazy<string> DummyHash = new(() => Hasher.HashPassword(Subject, Guid.NewGuid().ToString()));

    public string Hash(string password) => Hasher.HashPassword(Subject, password);

    public PasswordVerificationOutcome Verify(string hashedPassword, string providedPassword)
    {
        if (string.IsNullOrEmpty(hashedPassword))
        {
            Hasher.VerifyHashedPassword(Subject, DummyHash.Value, providedPassword);
            return PasswordVerificationOutcome.Failed;
        }

        return Hasher.VerifyHashedPassword(Subject, hashedPassword, providedPassword) switch
        {
            PasswordVerificationResult.Success => PasswordVerificationOutcome.Success,
            PasswordVerificationResult.SuccessRehashNeeded => PasswordVerificationOutcome.SuccessRehashNeeded,
            _ => PasswordVerificationOutcome.Failed,
        };
    }
}
