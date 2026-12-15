namespace Identity.Application.Contracts;

public sealed record RegisterRequest(string FullName, string Email, string Password, string ConfirmPassword);

public sealed record LoginRequest(string Email, string Password);

public sealed record RefreshTokenRequest(string RefreshToken);

public sealed record ChangeRoleRequest(string Role);

public sealed record UserDto(Guid Id, string FullName, string Email, string Role, bool IsActive, DateTime CreatedAtUtc, DateTime? LastLoginAtUtc);

public sealed record AuthResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTime RefreshTokenExpiresAtUtc,
    UserDto User);
