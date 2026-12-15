using Identity.Domain;

namespace Identity.Application.Abstractions;

public enum PasswordVerificationOutcome
{
    Failed,
    Success,
    SuccessRehashNeeded,
}

public interface IPasswordHasher
{
    string Hash(string password);

    /// <summary>
    /// Verifies <paramref name="providedPassword"/>. An empty <paramref name="hashedPassword"/> is verified
    /// against an internal dummy hash (always failing) to keep timing constant for unknown users.
    /// </summary>
    PasswordVerificationOutcome Verify(string hashedPassword, string providedPassword);
}

/// <summary>Computes a keyed, deterministic hash of a normalized email address for indexed lookups.</summary>
public interface IEmailHasher
{
    string Hash(string email);
}

public sealed record AccessToken(string Token, DateTime ExpiresAtUtc);

public interface ITokenService
{
    AccessToken CreateAccessToken(User user);

    /// <summary>Generates a cryptographically random refresh token (returned to the client once).</summary>
    string GenerateRefreshToken();

    /// <summary>Hashes a refresh token for storage/lookup.</summary>
    string HashRefreshToken(string refreshToken);
}
