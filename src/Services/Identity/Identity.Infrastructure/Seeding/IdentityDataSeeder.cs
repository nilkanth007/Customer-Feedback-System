using BuildingBlocks.Common.Security;
using Identity.Application.Abstractions;
using Identity.Domain;
using Identity.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Identity.Infrastructure.Seeding;

/// <summary>A bootstrap account read from the <c>Seed:Users</c> configuration section.</summary>
public sealed class SeedUser
{
    public string FullName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string Role { get; set; } = Roles.Customer;
}

/// <summary>
/// Creates the initial Admin / StoreManager accounts so that the system can be used right after
/// deployment. Credentials come from configuration (user-secrets / environment / encrypted values).
/// </summary>
public sealed class IdentityDataSeeder
{
    private readonly IdentityDbContext _db;
    private readonly IEmailHasher _emailHasher;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IConfiguration _configuration;
    private readonly TimeProvider _clock;
    private readonly ILogger<IdentityDataSeeder> _logger;

    public IdentityDataSeeder(
        IdentityDbContext db,
        IEmailHasher emailHasher,
        IPasswordHasher passwordHasher,
        IConfiguration configuration,
        TimeProvider clock,
        ILogger<IdentityDataSeeder> logger)
    {
        _db = db;
        _emailHasher = emailHasher;
        _passwordHasher = passwordHasher;
        _configuration = configuration;
        _clock = clock;
        _logger = logger;
    }

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var seedUsers = _configuration.GetSection("Seed:Users").Get<List<SeedUser>>() ?? [];
        var created = 0;

        foreach (var seed in seedUsers.Where(s => !string.IsNullOrWhiteSpace(s.Email) && !string.IsNullOrWhiteSpace(s.Password)))
        {
            if (!Roles.IsValid(seed.Role))
            {
                _logger.LogWarning("Skipping seed user with invalid role {Role}", seed.Role);
                continue;
            }

            var email = seed.Email.Trim().ToLowerInvariant();
            var hash = _emailHasher.Hash(email);
            if (_db.Users.Any(u => u.EmailHash == hash))
            {
                continue;
            }

            _db.Users.Add(User.Register(seed.FullName, email, hash, _passwordHasher.Hash(seed.Password), seed.Role, _clock.GetUtcNow().UtcDateTime));
            created++;
        }

        if (created > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }

        _logger.LogInformation("Identity seeding completed: {CreatedCount} user(s) created", created);
    }
}
