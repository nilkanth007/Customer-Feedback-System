using BuildingBlocks.Common.Exceptions;
using BuildingBlocks.Common.Pagination;
using BuildingBlocks.Common.Security;
using Identity.Application.Abstractions;
using Identity.Application.Contracts;
using Microsoft.Extensions.Logging;

namespace Identity.Application.Services;

public interface IUserService
{
    Task<UserDto> GetByIdAsync(Guid userId, CancellationToken cancellationToken);

    Task<PagedResult<UserDto>> GetUsersAsync(int page, int pageSize, string? role, CancellationToken cancellationToken);

    Task<UserDto> ChangeRoleAsync(Guid targetUserId, string role, Guid actingUserId, CancellationToken cancellationToken);

    Task<UserDto> SetActiveAsync(Guid targetUserId, bool isActive, Guid actingUserId, CancellationToken cancellationToken);
}

/// <summary>User profile and administration use cases.</summary>
public sealed class UserService : IUserService
{
    private readonly IUserRepository _users;
    private readonly IRefreshTokenRepository _refreshTokens;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _clock;
    private readonly ILogger<UserService> _logger;

    public UserService(IUserRepository users, IRefreshTokenRepository refreshTokens, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<UserService> logger)
    {
        _users = users;
        _refreshTokens = refreshTokens;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _logger = logger;
    }

    public async Task<UserDto> GetByIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await _users.GetByIdAsync(userId, cancellationToken) ?? throw new NotFoundException("User", userId);
        return user.ToDto();
    }

    public async Task<PagedResult<UserDto>> GetUsersAsync(int page, int pageSize, string? role, CancellationToken cancellationToken)
    {
        if (role is not null && !Roles.IsValid(role))
        {
            throw new RequestValidationException("role", $"Role must be one of: {string.Join(", ", Roles.All)}.");
        }

        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, PageRequest.MaxPageSize);
        var result = await _users.GetPagedAsync(page, pageSize, role, cancellationToken);
        return new PagedResult<UserDto>(result.Items.Select(u => u.ToDto()).ToList(), result.Page, result.PageSize, result.TotalCount);
    }

    public async Task<UserDto> ChangeRoleAsync(Guid targetUserId, string role, Guid actingUserId, CancellationToken cancellationToken)
    {
        if (targetUserId == actingUserId)
        {
            throw new ConflictException("You cannot change your own role.");
        }

        var user = await _users.GetByIdAsync(targetUserId, cancellationToken) ?? throw new NotFoundException("User", targetUserId);
        var previousRole = user.Role;
        user.ChangeRole(role);
        await RevokeSessionsAsync(user.Id, "Role changed", cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("User {ActingUserId} changed role of {UserId} from {PreviousRole} to {NewRole}", actingUserId, user.Id, previousRole, role);
        return user.ToDto();
    }

    public async Task<UserDto> SetActiveAsync(Guid targetUserId, bool isActive, Guid actingUserId, CancellationToken cancellationToken)
    {
        if (targetUserId == actingUserId)
        {
            throw new ConflictException("You cannot change the status of your own account.");
        }

        var user = await _users.GetByIdAsync(targetUserId, cancellationToken) ?? throw new NotFoundException("User", targetUserId);
        if (isActive)
        {
            user.Activate();
        }
        else
        {
            user.Deactivate();
            await RevokeSessionsAsync(user.Id, "Account deactivated", cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("User {ActingUserId} set active={IsActive} for {UserId}", actingUserId, isActive, user.Id);
        return user.ToDto();
    }

    private async Task RevokeSessionsAsync(Guid userId, string reason, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        foreach (var token in await _refreshTokens.GetActiveForUserAsync(userId, now, cancellationToken))
        {
            token.Revoke(now, reason);
        }
    }
}
