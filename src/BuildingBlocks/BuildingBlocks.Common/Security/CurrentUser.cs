using System.Security.Claims;
using BuildingBlocks.Common.Exceptions;
using Microsoft.AspNetCore.Http;

namespace BuildingBlocks.Common.Security;

/// <summary>Information about the authenticated caller of the current request.</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    Guid? UserId { get; }

    string? Role { get; }

    bool IsInRole(string role);

    /// <summary>Returns the user id or throws <see cref="UnauthorizedException"/>.</summary>
    Guid RequireUserId();
}

internal sealed class HttpContextCurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _accessor;

    public HttpContextCurrentUser(IHttpContextAccessor accessor) => _accessor = accessor;

    private ClaimsPrincipal? Principal => _accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public Guid? UserId =>
        Guid.TryParse(Principal?.FindFirstValue(CustomClaimTypes.Subject) ?? Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public string? Role => Principal?.FindFirstValue(CustomClaimTypes.Role);

    public bool IsInRole(string role) => Principal?.IsInRole(role) == true;

    public Guid RequireUserId() => UserId ?? throw new UnauthorizedException("Authentication is required.");
}
