using BuildingBlocks.Common.Exceptions;
using BuildingBlocks.Common.Sanitization;
using BuildingBlocks.Common.Security;
using Identity.Application;
using Identity.Application.Abstractions;
using Identity.Application.Contracts;
using Identity.Application.Services;
using Identity.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TestSupport;

namespace Identity.UnitTests;

public class AuthServiceTests
{
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IRefreshTokenRepository> _tokens = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IPasswordHasher> _hasher = new();
    private readonly Mock<IEmailHasher> _emailHasher = new();
    private readonly Mock<ITokenService> _tokenService = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(TestData.Now));
    private readonly List<RefreshToken> _addedTokens = [];

    public AuthServiceTests()
    {
        _emailHasher.Setup(h => h.Hash(It.IsAny<string>())).Returns<string>(e => "H:" + e.ToUpperInvariant());
        _hasher.Setup(h => h.Hash(It.IsAny<string>())).Returns<string>(p => "HASHED:" + p);
        _hasher.Setup(h => h.Verify(It.IsAny<string>(), It.IsAny<string>()))
            .Returns<string, string>((hash, pwd) => hash == "HASHED:" + pwd ? PasswordVerificationOutcome.Success : PasswordVerificationOutcome.Failed);
        _tokenService.Setup(t => t.CreateAccessToken(It.IsAny<User>())).Returns(new AccessToken("access-token", TestData.Now.AddMinutes(15)));
        _tokenService.Setup(t => t.GenerateRefreshToken()).Returns(() => "refresh-" + Guid.NewGuid());
        _tokenService.Setup(t => t.HashRefreshToken(It.IsAny<string>())).Returns<string>(t => "RT:" + t);
        _tokens.Setup(t => t.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()))
            .Callback<RefreshToken, CancellationToken>((t, _) => _addedTokens.Add(t))
            .Returns(Task.CompletedTask);
    }

    private AuthService CreateService() => new(
        _users.Object,
        _tokens.Object,
        _unitOfWork.Object,
        _hasher.Object,
        _emailHasher.Object,
        _tokenService.Object,
        new HtmlInputSanitizer(),
        _clock,
        Options.Create(TestData.Jwt()),
        Options.Create(new AccountSecurityOptions { MaxFailedLoginAttempts = 3, LockoutMinutes = 15 }),
        NullLogger<AuthService>.Instance);

    private User ExistingUser(string password = "Secret@123")
    {
        var user = User.Register("Jane", "jane@example.com", "H:JANE@EXAMPLE.COM", "HASHED:" + password, Roles.Customer, TestData.Now);
        _users.Setup(u => u.GetByEmailHashAsync("H:JANE@EXAMPLE.COM", It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _users.Setup(u => u.GetByIdAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        return user;
    }

    [Fact]
    public async Task Register_creates_customer_with_normalized_email_and_returns_tokens()
    {
        User? added = null;
        _users.Setup(u => u.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>())).Callback<User, CancellationToken>((u, _) => added = u);

        var response = await CreateService().RegisterAsync(
            new RegisterRequest("  Jane <b>Doe</b> ", " Jane@Example.COM ", "Secret@123", "Secret@123"), CancellationToken.None);

        Assert.NotNull(added);
        Assert.Equal("jane@example.com", added!.Email);
        Assert.Equal("Jane Doe", added.FullName);
        Assert.Equal(Roles.Customer, added.Role);
        Assert.Equal("HASHED:Secret@123", added.PasswordHash);
        Assert.Equal("access-token", response.AccessToken);
        Assert.Single(_addedTokens);
        Assert.Equal(TestData.Now.AddDays(7), response.RefreshTokenExpiresAtUtc);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Register_with_existing_email_throws_conflict()
    {
        _users.Setup(u => u.ExistsByEmailHashAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var ex = await Assert.ThrowsAsync<ConflictException>(() =>
            CreateService().RegisterAsync(new RegisterRequest("Jane", "jane@example.com", "Secret@123", "Secret@123"), CancellationToken.None));

        Assert.Equal(ErrorCodes.EmailAlreadyRegistered, ex.ErrorCode);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Login_with_unknown_email_fails_and_still_verifies_a_dummy_hash()
    {
        var ex = await Assert.ThrowsAsync<UnauthorizedException>(() =>
            CreateService().LoginAsync(new LoginRequest("nobody@example.com", "x"), CancellationToken.None));

        Assert.Equal(ErrorCodes.InvalidCredentials, ex.ErrorCode);
        _hasher.Verify(h => h.Verify(string.Empty, "x"), Times.Once);
    }

    [Fact]
    public async Task Login_with_correct_password_returns_tokens_and_records_login()
    {
        var user = ExistingUser();

        var response = await CreateService().LoginAsync(new LoginRequest("JANE@example.com", "Secret@123"), CancellationToken.None);

        Assert.Equal("access-token", response.AccessToken);
        Assert.Equal(TestData.Now, user.LastLoginAtUtc);
        Assert.Equal(user.Id, response.User.Id);
    }

    [Fact]
    public async Task Login_rehashes_password_when_algorithm_is_outdated()
    {
        var user = ExistingUser();
        _hasher.Setup(h => h.Verify(user.PasswordHash, "Secret@123")).Returns(PasswordVerificationOutcome.SuccessRehashNeeded);
        _hasher.Setup(h => h.Hash("Secret@123")).Returns("NEW-HASH");

        await CreateService().LoginAsync(new LoginRequest("jane@example.com", "Secret@123"), CancellationToken.None);

        Assert.Equal("NEW-HASH", user.PasswordHash);
    }

    [Fact]
    public async Task Repeated_wrong_passwords_lock_the_account()
    {
        var user = ExistingUser();
        var service = CreateService();

        for (var i = 0; i < 3; i++)
        {
            await Assert.ThrowsAsync<UnauthorizedException>(() => service.LoginAsync(new LoginRequest("jane@example.com", "wrong"), CancellationToken.None));
        }

        Assert.True(user.IsLockedOut(TestData.Now));
        var locked = await Assert.ThrowsAsync<UnauthorizedException>(() =>
            service.LoginAsync(new LoginRequest("jane@example.com", "Secret@123"), CancellationToken.None));
        Assert.Equal(ErrorCodes.AccountLocked, locked.ErrorCode);
    }

    [Fact]
    public async Task Login_to_deactivated_account_is_rejected()
    {
        var user = ExistingUser();
        user.Deactivate();

        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            CreateService().LoginAsync(new LoginRequest("jane@example.com", "Secret@123"), CancellationToken.None));
    }

    [Fact]
    public async Task Refresh_with_unknown_token_fails()
    {
        var ex = await Assert.ThrowsAsync<UnauthorizedException>(() =>
            CreateService().RefreshAsync(new RefreshTokenRequest("nope"), CancellationToken.None));

        Assert.Equal(ErrorCodes.InvalidRefreshToken, ex.ErrorCode);
    }

    [Fact]
    public async Task Refresh_rotates_the_token()
    {
        var user = ExistingUser();
        var existing = RefreshToken.Issue(user.Id, "RT:old", TestData.Now.AddDays(-1), TimeSpan.FromDays(7));
        _tokens.Setup(t => t.GetByHashAsync("RT:old", It.IsAny<CancellationToken>())).ReturnsAsync(existing);

        var response = await CreateService().RefreshAsync(new RefreshTokenRequest("old"), CancellationToken.None);

        Assert.True(existing.IsRevoked);
        Assert.Equal("RT:" + response.RefreshToken, existing.ReplacedByTokenHash);
        Assert.Single(_addedTokens);
    }

    [Fact]
    public async Task Reusing_a_revoked_token_revokes_all_sessions()
    {
        var user = ExistingUser();
        var reused = RefreshToken.Issue(user.Id, "RT:old", TestData.Now.AddDays(-1), TimeSpan.FromDays(7));
        reused.Revoke(TestData.Now.AddHours(-1), "Rotated", "RT:new");
        var active = RefreshToken.Issue(user.Id, "RT:new", TestData.Now.AddHours(-1), TimeSpan.FromDays(7));
        _tokens.Setup(t => t.GetByHashAsync("RT:old", It.IsAny<CancellationToken>())).ReturnsAsync(reused);
        _tokens.Setup(t => t.GetActiveForUserAsync(user.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync([active]);

        await Assert.ThrowsAsync<UnauthorizedException>(() => CreateService().RefreshAsync(new RefreshTokenRequest("old"), CancellationToken.None));

        Assert.True(active.IsRevoked);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Refresh_with_expired_token_fails()
    {
        var user = ExistingUser();
        var expired = RefreshToken.Issue(user.Id, "RT:old", TestData.Now.AddDays(-10), TimeSpan.FromDays(7));
        _tokens.Setup(t => t.GetByHashAsync("RT:old", It.IsAny<CancellationToken>())).ReturnsAsync(expired);

        await Assert.ThrowsAsync<UnauthorizedException>(() => CreateService().RefreshAsync(new RefreshTokenRequest("old"), CancellationToken.None));
    }

    [Fact]
    public async Task Refresh_for_inactive_user_revokes_token()
    {
        var user = ExistingUser();
        user.Deactivate();
        var token = RefreshToken.Issue(user.Id, "RT:old", TestData.Now, TimeSpan.FromDays(7));
        _tokens.Setup(t => t.GetByHashAsync("RT:old", It.IsAny<CancellationToken>())).ReturnsAsync(token);

        await Assert.ThrowsAsync<UnauthorizedException>(() => CreateService().RefreshAsync(new RefreshTokenRequest("old"), CancellationToken.None));

        Assert.True(token.IsRevoked);
    }

    [Fact]
    public async Task Logout_revokes_only_the_callers_token()
    {
        var owner = Guid.NewGuid();
        var token = RefreshToken.Issue(owner, "RT:mine", TestData.Now, TimeSpan.FromDays(7));
        _tokens.Setup(t => t.GetByHashAsync("RT:mine", It.IsAny<CancellationToken>())).ReturnsAsync(token);
        var service = CreateService();

        await service.LogoutAsync(Guid.NewGuid(), new RefreshTokenRequest("mine"), CancellationToken.None);
        Assert.False(token.IsRevoked);

        await service.LogoutAsync(owner, new RefreshTokenRequest("mine"), CancellationToken.None);
        Assert.True(token.IsRevoked);
    }

    [Fact]
    public void NormalizeEmail_trims_and_lowercases() => Assert.Equal("a@b.com", AuthService.NormalizeEmail("  A@B.Com "));
}
