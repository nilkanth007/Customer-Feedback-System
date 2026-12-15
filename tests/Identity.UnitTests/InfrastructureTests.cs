using System.Security.Claims;
using BuildingBlocks.Common.Security;
using Identity.Application.Abstractions;
using Identity.Domain;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Repositories;
using Identity.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using TestSupport;

namespace Identity.UnitTests;

public class SecurityTests
{
    [Fact]
    public async Task Access_token_contains_expected_claims_and_validates()
    {
        var jwt = TestData.Jwt();
        var service = new JwtTokenService(Options.Create(jwt), TimeProvider.System);
        var user = TestData.Customer();

        var token = service.CreateAccessToken(user);
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token.Token, JwtAuthenticationExtensions.CreateValidationParameters(jwt));

        Assert.True(result.IsValid);
        Assert.Equal(user.Id.ToString(), result.ClaimsIdentity.FindFirst(CustomClaimTypes.Subject)?.Value);
        Assert.Equal(Roles.Customer, result.ClaimsIdentity.FindFirst(CustomClaimTypes.Role)?.Value);
        Assert.True(new ClaimsPrincipal(result.ClaimsIdentity).IsInRole(Roles.Customer));
    }

    [Fact]
    public async Task Token_signed_with_other_key_is_rejected()
    {
        var token = new JwtTokenService(Options.Create(TestData.Jwt()), TimeProvider.System).CreateAccessToken(TestData.Customer());
        var other = TestData.Jwt();
        other.SigningKey = "a-completely-different-signing-key-0123456789";

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token.Token, JwtAuthenticationExtensions.CreateValidationParameters(other));

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Refresh_tokens_are_random_and_hash_is_deterministic()
    {
        var service = new JwtTokenService(Options.Create(TestData.Jwt()), TimeProvider.System);

        var a = service.GenerateRefreshToken();
        var b = service.GenerateRefreshToken();

        Assert.NotEqual(a, b);
        Assert.Equal(service.HashRefreshToken(a), service.HashRefreshToken(a));
        Assert.Equal(64, service.HashRefreshToken(a).Length);
    }

    [Fact]
    public void Email_hash_is_case_insensitive_and_keyed()
    {
        var hasher = new HmacEmailHasher(Options.Create(new EncryptionOptions { EmailHashKey = new string('k', 32) }));
        var otherKey = new HmacEmailHasher(Options.Create(new EncryptionOptions { EmailHashKey = new string('z', 32) }));

        Assert.Equal(hasher.Hash("Jane@Example.com"), hasher.Hash(" jane@example.com "));
        Assert.NotEqual(hasher.Hash("jane@example.com"), otherKey.Hash("jane@example.com"));
    }

    [Fact]
    public void Password_hasher_verifies_correct_password_only()
    {
        var hasher = new AspNetPasswordHasher();
        var hash = hasher.Hash("Secret@123");

        Assert.Equal(PasswordVerificationOutcome.Success, hasher.Verify(hash, "Secret@123"));
        Assert.Equal(PasswordVerificationOutcome.Failed, hasher.Verify(hash, "wrong"));
        Assert.Equal(PasswordVerificationOutcome.Failed, hasher.Verify(string.Empty, "anything"));
    }

    [Fact]
    public void Field_encryptor_round_trips_and_hides_plain_text()
    {
        var encryptor = new DataProtectionFieldEncryptor(new EphemeralDataProtectionProvider());

        var cipher = encryptor.Encrypt("jane@example.com");

        Assert.DoesNotContain("jane", cipher, StringComparison.Ordinal);
        Assert.Equal("jane@example.com", encryptor.Decrypt(cipher));
    }
}

public class RepositoryTests
{
    private static IdentityDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<IdentityDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,
            new DataProtectionFieldEncryptor(new EphemeralDataProtectionProvider()));

    [Fact]
    public async Task Users_are_found_by_email_hash_and_paged_by_role()
    {
        await using var db = CreateContext();
        var users = new UserRepository(db);
        var unitOfWork = new UnitOfWork(db);
        await users.AddAsync(User.Register("A", "a@x.com", "HA", "P", Roles.Customer, TestData.Now), CancellationToken.None);
        await users.AddAsync(User.Register("B", "b@x.com", "HB", "P", Roles.StoreManager, TestData.Now.AddMinutes(1)), CancellationToken.None);
        await unitOfWork.SaveChangesAsync(CancellationToken.None);

        Assert.True(await users.ExistsByEmailHashAsync("HA", CancellationToken.None));
        Assert.Equal("a@x.com", (await users.GetByEmailHashAsync("HA", CancellationToken.None))!.Email);
        var managers = await users.GetPagedAsync(1, 10, Roles.StoreManager, CancellationToken.None);
        Assert.Equal(1, managers.TotalCount);
        var all = await users.GetPagedAsync(1, 10, null, CancellationToken.None);
        Assert.Equal("B", all.Items[0].FullName);
    }

    [Fact]
    public async Task Active_refresh_tokens_are_returned_per_user()
    {
        await using var db = CreateContext();
        var user = User.Register("A", "a@x.com", "HA", "P", Roles.Customer, TestData.Now);
        db.Users.Add(user);
        var tokens = new RefreshTokenRepository(db);
        var active = RefreshToken.Issue(user.Id, "ACTIVE", TestData.Now, TimeSpan.FromDays(1));
        var revoked = RefreshToken.Issue(user.Id, "REVOKED", TestData.Now, TimeSpan.FromDays(1));
        revoked.Revoke(TestData.Now, "test");
        await tokens.AddAsync(active, CancellationToken.None);
        await tokens.AddAsync(revoked, CancellationToken.None);
        await db.SaveChangesAsync();

        var result = await tokens.GetActiveForUserAsync(user.Id, TestData.Now, CancellationToken.None);

        Assert.Single(result);
        Assert.NotNull(await tokens.GetByHashAsync("REVOKED", CancellationToken.None));
    }

    [Fact]
    public async Task Seeder_creates_configured_users_once()
    {
        await using var db = CreateContext();
        var configuration = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Seed:Users:0:FullName"] = "Admin",
                ["Seed:Users:0:Email"] = "admin@x.com",
                ["Seed:Users:0:Password"] = "Admin@123",
                ["Seed:Users:0:Role"] = "Admin",
                ["Seed:Users:1:FullName"] = "Bad",
                ["Seed:Users:1:Email"] = "bad@x.com",
                ["Seed:Users:1:Password"] = "Bad@1234",
                ["Seed:Users:1:Role"] = "Root",
            })
            .Build();
        var emailHasher = new HmacEmailHasher(Options.Create(new EncryptionOptions { EmailHashKey = new string('k', 32) }));
        var seeder = new Identity.Infrastructure.Seeding.IdentityDataSeeder(
            db, emailHasher, new AspNetPasswordHasher(), configuration, TimeProvider.System, Microsoft.Extensions.Logging.Abstractions.NullLogger<Identity.Infrastructure.Seeding.IdentityDataSeeder>.Instance);

        await seeder.SeedAsync(CancellationToken.None);
        await seeder.SeedAsync(CancellationToken.None);

        var user = Assert.Single(db.Users);
        Assert.Equal(Roles.Admin, user.Role);
    }
}
