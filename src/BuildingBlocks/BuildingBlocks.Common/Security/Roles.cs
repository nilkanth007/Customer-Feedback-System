namespace BuildingBlocks.Common.Security;

/// <summary>Application roles used for role-based access control.</summary>
public static class Roles
{
    public const string Customer = "Customer";
    public const string StoreManager = "StoreManager";
    public const string Admin = "Admin";

    public static readonly IReadOnlyList<string> All = [Customer, StoreManager, Admin];

    public static bool IsValid(string? role) => role is not null && All.Contains(role, StringComparer.Ordinal);
}

/// <summary>Named authorization policies shared by all services.</summary>
public static class Policies
{
    public const string CustomerOnly = nameof(CustomerOnly);
    public const string ManagerOrAdmin = nameof(ManagerOrAdmin);
    public const string AdminOnly = nameof(AdminOnly);
    public const string AnyAuthenticatedUser = nameof(AnyAuthenticatedUser);
}

/// <summary>Short JWT claim names used in access tokens.</summary>
public static class CustomClaimTypes
{
    public const string Subject = "sub";
    public const string Name = "name";
    public const string Role = "role";
}
