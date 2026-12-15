using System.ComponentModel.DataAnnotations;

namespace Identity.Application;

/// <summary>Account lockout settings bound from the <c>AccountSecurity</c> configuration section.</summary>
public sealed class AccountSecurityOptions
{
    public const string SectionName = "AccountSecurity";

    [Range(1, 20)]
    public int MaxFailedLoginAttempts { get; set; } = 5;

    [Range(1, 1440)]
    public int LockoutMinutes { get; set; } = 15;
}
