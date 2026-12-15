using BuildingBlocks.Domain;

namespace Identity.Domain;

/// <summary>
/// A registered user. <see cref="Email"/> and <see cref="FullName"/> are personal data and are
/// encrypted at rest; lookups by email use the keyed <see cref="EmailHash"/> instead.
/// </summary>
public sealed class User : Entity
{
    private User()
    {
    }

    public string Email { get; private set; } = string.Empty;

    public string EmailHash { get; private set; } = string.Empty;

    public string FullName { get; private set; } = string.Empty;

    public string PasswordHash { get; private set; } = string.Empty;

    public string Role { get; private set; } = string.Empty;

    public bool IsActive { get; private set; } = true;

    public int FailedLoginAttempts { get; private set; }

    public DateTime? LockoutEndUtc { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime? LastLoginAtUtc { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static User Register(string fullName, string email, string emailHash, string passwordHash, string role, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new DomainException("Full name is required.");
        }

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(emailHash))
        {
            throw new DomainException("Email is required.");
        }

        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new DomainException("Password hash is required.");
        }

        if (string.IsNullOrWhiteSpace(role))
        {
            throw new DomainException("Role is required.");
        }

        return new User
        {
            FullName = fullName.Trim(),
            Email = email.Trim(),
            EmailHash = emailHash,
            PasswordHash = passwordHash,
            Role = role,
            CreatedAtUtc = nowUtc,
        };
    }

    public bool IsLockedOut(DateTime nowUtc) => LockoutEndUtc.HasValue && LockoutEndUtc.Value > nowUtc;

    /// <summary>Counts a failed login and locks the account once <paramref name="maxAttempts"/> is reached.</summary>
    /// <returns><c>true</c> when this failure caused the account to be locked.</returns>
    public bool RecordFailedLogin(DateTime nowUtc, int maxAttempts, TimeSpan lockoutDuration)
    {
        FailedLoginAttempts++;
        if (FailedLoginAttempts < maxAttempts)
        {
            return false;
        }

        LockoutEndUtc = nowUtc.Add(lockoutDuration);
        FailedLoginAttempts = 0;
        return true;
    }

    public void RecordSuccessfulLogin(DateTime nowUtc)
    {
        FailedLoginAttempts = 0;
        LockoutEndUtc = null;
        LastLoginAtUtc = nowUtc;
    }

    public void UpdatePasswordHash(string passwordHash)
    {
        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new DomainException("Password hash is required.");
        }

        PasswordHash = passwordHash;
    }

    public void ChangeRole(string role)
    {
        if (string.IsNullOrWhiteSpace(role))
        {
            throw new DomainException("Role is required.");
        }

        Role = role;
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;
}
