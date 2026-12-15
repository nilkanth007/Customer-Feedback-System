using BuildingBlocks.Common.Exceptions;
using BuildingBlocks.Common.Logging;
using BuildingBlocks.Common.Sanitization;
using BuildingBlocks.Common.Security;
using Identity.Application.Abstractions;
using Identity.Application.Contracts;
using Identity.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Identity.Application.Services;

public interface IAuthService
{
    Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken);

    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken);

    Task<AuthResponse> RefreshAsync(RefreshTokenRequest request, CancellationToken cancellationToken);

    Task LogoutAsync(Guid userId, RefreshTokenRequest request, CancellationToken cancellationToken);
}

/// <summary>Self-registration, login with lockout, refresh-token rotation and logout.</summary>
public sealed class AuthService : IAuthService
{
    private const string InvalidCredentialsMessage = "Invalid email or password.";

    private readonly IUserRepository _users;
    private readonly IRefreshTokenRepository _refreshTokens;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IEmailHasher _emailHasher;
    private readonly ITokenService _tokenService;
    private readonly IInputSanitizer _sanitizer;
    private readonly TimeProvider _clock;
    private readonly JwtOptions _jwtOptions;
    private readonly AccountSecurityOptions _securityOptions;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        IUserRepository users,
        IRefreshTokenRepository refreshTokens,
        IUnitOfWork unitOfWork,
        IPasswordHasher passwordHasher,
        IEmailHasher emailHasher,
        ITokenService tokenService,
        IInputSanitizer sanitizer,
        TimeProvider clock,
        IOptions<JwtOptions> jwtOptions,
        IOptions<AccountSecurityOptions> securityOptions,
        ILogger<AuthService> logger)
    {
        _users = users;
        _refreshTokens = refreshTokens;
        _unitOfWork = unitOfWork;
        _passwordHasher = passwordHasher;
        _emailHasher = emailHasher;
        _tokenService = tokenService;
        _sanitizer = sanitizer;
        _clock = clock;
        _jwtOptions = jwtOptions.Value;
        _securityOptions = securityOptions.Value;
        _logger = logger;
    }

    private DateTime UtcNow => _clock.GetUtcNow().UtcDateTime;

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        var email = NormalizeEmail(request.Email);
        var emailHash = _emailHasher.Hash(email);

        if (await _users.ExistsByEmailHashAsync(emailHash, cancellationToken))
        {
            _logger.LogWarning("Registration rejected: email {Email} is already registered", SensitiveDataDestructuringPolicy.MaskEmail(email));
            throw new ConflictException("An account with this email already exists.", ErrorCodes.EmailAlreadyRegistered);
        }

        var fullName = _sanitizer.Sanitize(request.FullName)!;
        var user = User.Register(fullName, email, emailHash, _passwordHasher.Hash(request.Password), Roles.Customer, UtcNow);
        await _users.AddAsync(user, cancellationToken);

        var response = await IssueTokensAsync(user, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("User {UserId} registered with role {Role}", user.Id, user.Role);
        return response;
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var email = NormalizeEmail(request.Email);
        var user = await _users.GetByEmailHashAsync(_emailHasher.Hash(email), cancellationToken);

        if (user is null)
        {
            // Burn the same CPU time as a real check so response timing does not reveal unknown emails.
            _passwordHasher.Verify(string.Empty, request.Password);
            _logger.LogWarning("Failed login for unknown email {Email}", SensitiveDataDestructuringPolicy.MaskEmail(email));
            throw new UnauthorizedException(InvalidCredentialsMessage, ErrorCodes.InvalidCredentials);
        }

        var now = UtcNow;
        if (user.IsLockedOut(now))
        {
            _logger.LogWarning("Login attempt for locked account {UserId}", user.Id);
            throw new UnauthorizedException("The account is temporarily locked due to repeated failed logins. Please try again later.", ErrorCodes.AccountLocked);
        }

        var outcome = _passwordHasher.Verify(user.PasswordHash, request.Password);
        if (outcome == PasswordVerificationOutcome.Failed)
        {
            var locked = user.RecordFailedLogin(now, _securityOptions.MaxFailedLoginAttempts, TimeSpan.FromMinutes(_securityOptions.LockoutMinutes));
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            if (locked)
            {
                _logger.LogWarning("Account {UserId} locked for {LockoutMinutes} minutes after repeated failed logins", user.Id, _securityOptions.LockoutMinutes);
            }
            else
            {
                _logger.LogWarning("Failed login for user {UserId} (attempt {Attempt})", user.Id, user.FailedLoginAttempts);
            }

            throw new UnauthorizedException(InvalidCredentialsMessage, ErrorCodes.InvalidCredentials);
        }

        if (!user.IsActive)
        {
            _logger.LogWarning("Login rejected for deactivated user {UserId}", user.Id);
            throw new UnauthorizedException("This account has been deactivated.", ErrorCodes.Unauthorized);
        }

        if (outcome == PasswordVerificationOutcome.SuccessRehashNeeded)
        {
            user.UpdatePasswordHash(_passwordHasher.Hash(request.Password));
        }

        user.RecordSuccessfulLogin(now);
        var response = await IssueTokensAsync(user, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("User {UserId} logged in", user.Id);
        return response;
    }

    public async Task<AuthResponse> RefreshAsync(RefreshTokenRequest request, CancellationToken cancellationToken)
    {
        var now = UtcNow;
        var existing = await _refreshTokens.GetByHashAsync(_tokenService.HashRefreshToken(request.RefreshToken), cancellationToken);
        if (existing is null)
        {
            throw new UnauthorizedException("The refresh token is invalid.", ErrorCodes.InvalidRefreshToken);
        }

        if (existing.IsRevoked)
        {
            // A rotated token was presented again: treat as theft and revoke the whole token family.
            _logger.LogWarning("Reuse of revoked refresh token detected for user {UserId}; revoking all sessions", existing.UserId);
            await RevokeAllAsync(existing.UserId, now, "Reuse detected", cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            throw new UnauthorizedException("The refresh token is invalid.", ErrorCodes.InvalidRefreshToken);
        }

        if (!existing.IsActive(now))
        {
            throw new UnauthorizedException("The refresh token has expired.", ErrorCodes.InvalidRefreshToken);
        }

        var user = await _users.GetByIdAsync(existing.UserId, cancellationToken);
        if (user is null || !user.IsActive)
        {
            existing.Revoke(now, "User inactive");
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            throw new UnauthorizedException("The refresh token is invalid.", ErrorCodes.InvalidRefreshToken);
        }

        var response = await IssueTokensAsync(user, cancellationToken);
        existing.Revoke(now, "Rotated", _tokenService.HashRefreshToken(response.RefreshToken));
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Refresh token rotated for user {UserId}", user.Id);
        return response;
    }

    public async Task LogoutAsync(Guid userId, RefreshTokenRequest request, CancellationToken cancellationToken)
    {
        var token = await _refreshTokens.GetByHashAsync(_tokenService.HashRefreshToken(request.RefreshToken), cancellationToken);
        if (token is null || token.UserId != userId)
        {
            // Logout is idempotent and must not reveal whether a token exists.
            return;
        }

        token.Revoke(UtcNow, "Logout");
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("User {UserId} logged out", userId);
    }

    private async Task<AuthResponse> IssueTokensAsync(User user, CancellationToken cancellationToken)
    {
        var accessToken = _tokenService.CreateAccessToken(user);
        var rawRefreshToken = _tokenService.GenerateRefreshToken();
        var refreshToken = RefreshToken.Issue(user.Id, _tokenService.HashRefreshToken(rawRefreshToken), UtcNow, TimeSpan.FromDays(_jwtOptions.RefreshTokenDays));
        await _refreshTokens.AddAsync(refreshToken, cancellationToken);

        return new AuthResponse(accessToken.Token, accessToken.ExpiresAtUtc, rawRefreshToken, refreshToken.ExpiresAtUtc, user.ToDto());
    }

    private async Task RevokeAllAsync(Guid userId, DateTime now, string reason, CancellationToken cancellationToken)
    {
        foreach (var token in await _refreshTokens.GetActiveForUserAsync(userId, now, cancellationToken))
        {
            token.Revoke(now, reason);
        }
    }

    internal static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}
