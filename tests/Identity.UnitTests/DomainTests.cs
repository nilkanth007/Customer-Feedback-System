using BuildingBlocks.Common.Security;
using BuildingBlocks.Domain;
using Identity.Domain;

namespace Identity.UnitTests;

public class UserTests
{
    [Fact]
    public void Register_trims_values_and_sets_defaults()
    {
        var user = User.Register("  Jane Doe ", " jane@example.com ", "H", "P", Roles.Customer, TestData.Now);

        Assert.Equal("Jane Doe", user.FullName);
        Assert.Equal("jane@example.com", user.Email);
        Assert.True(user.IsActive);
        Assert.Equal(TestData.Now, user.CreatedAtUtc);
        Assert.NotEqual(Guid.Empty, user.Id);
    }

    [Theory]
    [InlineData("", "e@x.com", "h", "p", "Customer")]
    [InlineData("Name", "", "h", "p", "Customer")]
    [InlineData("Name", "e@x.com", "", "p", "Customer")]
    [InlineData("Name", "e@x.com", "h", "", "Customer")]
    [InlineData("Name", "e@x.com", "h", "p", "")]
    public void Register_rejects_missing_values(string name, string email, string emailHash, string passwordHash, string role) =>
        Assert.Throws<DomainException>(() => User.Register(name, email, emailHash, passwordHash, role, TestData.Now));

    [Fact]
    public void Account_is_locked_after_max_failed_attempts()
    {
        var user = TestData.Customer();

        for (var i = 0; i < 4; i++)
        {
            Assert.False(user.RecordFailedLogin(TestData.Now, 5, TimeSpan.FromMinutes(15)));
        }

        Assert.True(user.RecordFailedLogin(TestData.Now, 5, TimeSpan.FromMinutes(15)));
        Assert.True(user.IsLockedOut(TestData.Now.AddMinutes(10)));
        Assert.False(user.IsLockedOut(TestData.Now.AddMinutes(16)));
        Assert.Equal(0, user.FailedLoginAttempts);
    }

    [Fact]
    public void Successful_login_resets_failures_and_lockout()
    {
        var user = TestData.Customer();
        user.RecordFailedLogin(TestData.Now, 1, TimeSpan.FromMinutes(5));

        user.RecordSuccessfulLogin(TestData.Now.AddMinutes(10));

        Assert.False(user.IsLockedOut(TestData.Now));
        Assert.Equal(TestData.Now.AddMinutes(10), user.LastLoginAtUtc);
    }

    [Fact]
    public void Role_password_and_status_can_be_changed()
    {
        var user = TestData.Customer();

        user.ChangeRole(Roles.StoreManager);
        user.UpdatePasswordHash("NEW");
        user.Deactivate();

        Assert.Equal(Roles.StoreManager, user.Role);
        Assert.Equal("NEW", user.PasswordHash);
        Assert.False(user.IsActive);

        user.Activate();
        Assert.True(user.IsActive);
        Assert.Throws<DomainException>(() => user.ChangeRole(" "));
        Assert.Throws<DomainException>(() => user.UpdatePasswordHash(""));
    }
}

public class RefreshTokenTests
{
    [Fact]
    public void Issue_sets_expiry()
    {
        var token = RefreshToken.Issue(Guid.NewGuid(), "hash", TestData.Now, TimeSpan.FromDays(7));

        Assert.Equal(TestData.Now.AddDays(7), token.ExpiresAtUtc);
        Assert.True(token.IsActive(TestData.Now));
        Assert.False(token.IsActive(TestData.Now.AddDays(8)));
    }

    [Fact]
    public void Revoke_is_idempotent_and_records_replacement()
    {
        var token = RefreshToken.Issue(Guid.NewGuid(), "hash", TestData.Now, TimeSpan.FromDays(7));

        token.Revoke(TestData.Now, "Rotated", "next");
        token.Revoke(TestData.Now.AddDays(1), "Again");

        Assert.True(token.IsRevoked);
        Assert.False(token.IsActive(TestData.Now));
        Assert.Equal("Rotated", token.RevocationReason);
        Assert.Equal("next", token.ReplacedByTokenHash);
        Assert.Equal(TestData.Now, token.RevokedAtUtc);
    }

    [Fact]
    public void Issue_validates_arguments()
    {
        Assert.Throws<DomainException>(() => RefreshToken.Issue(Guid.Empty, "h", TestData.Now, TimeSpan.FromDays(1)));
        Assert.Throws<DomainException>(() => RefreshToken.Issue(Guid.NewGuid(), "h", TestData.Now, TimeSpan.Zero));
    }
}
