using System.Text.Json.Serialization;
using BuildingBlocks.Common.Pagination;
using BuildingBlocks.Common.Security;
using Identity.Application.Contracts;
using Identity.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Identity.Api.Controllers;

public sealed record SetUserStatusRequest([property: JsonRequired] bool IsActive);

/// <summary>Current-user profile and user administration (Admin only).</summary>
[ApiController]
[Route("api/users")]
[Authorize]
[Produces("application/json")]
public sealed class UsersController : ControllerBase
{
    private readonly IUserService _userService;
    private readonly ICurrentUser _currentUser;

    public UsersController(IUserService userService, ICurrentUser currentUser)
    {
        _userService = userService;
        _currentUser = currentUser;
    }

    /// <summary>Returns the profile of the signed-in user.</summary>
    [HttpGet("me")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    public Task<UserDto> Me(CancellationToken cancellationToken) =>
        _userService.GetByIdAsync(_currentUser.RequireUserId(), cancellationToken);

    /// <summary>Lists users, optionally filtered by role.</summary>
    [HttpGet]
    [Authorize(Policy = Policies.AdminOnly)]
    [ProducesResponseType<PagedResult<UserDto>>(StatusCodes.Status200OK)]
    public Task<PagedResult<UserDto>> GetUsers([FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string? role = null, CancellationToken cancellationToken = default) =>
        _userService.GetUsersAsync(page, pageSize, role, cancellationToken);

    [HttpGet("{id:guid}")]
    [Authorize(Policy = Policies.AdminOnly)]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<UserDto> GetUser(Guid id, CancellationToken cancellationToken) =>
        _userService.GetByIdAsync(id, cancellationToken);

    /// <summary>Changes a user's role (e.g. promotes a customer to StoreManager).</summary>
    [HttpPut("{id:guid}/role")]
    [Authorize(Policy = Policies.AdminOnly)]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<UserDto> ChangeRole(Guid id, ChangeRoleRequest request, CancellationToken cancellationToken) =>
        _userService.ChangeRoleAsync(id, request.Role, _currentUser.RequireUserId(), cancellationToken);

    /// <summary>Activates or deactivates a user account.</summary>
    [HttpPut("{id:guid}/status")]
    [Authorize(Policy = Policies.AdminOnly)]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    public Task<UserDto> SetStatus(Guid id, SetUserStatusRequest request, CancellationToken cancellationToken) =>
        _userService.SetActiveAsync(id, request.IsActive, _currentUser.RequireUserId(), cancellationToken);
}
