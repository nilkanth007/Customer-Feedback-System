using System.ComponentModel.DataAnnotations;

namespace Identity.Infrastructure.Security;

/// <summary>Settings for at-rest protection of personal data (<c>Encryption</c> section).</summary>
public sealed class EncryptionOptions
{
    public const string SectionName = "Encryption";

    /// <summary>Secret key (32+ chars) used for the keyed email lookup hash (HMAC-SHA256).</summary>
    [Required]
    [MinLength(32)]
    public string EmailHashKey { get; set; } = string.Empty;

    /// <summary>Data Protection application name; must be identical on every instance of the service.</summary>
    [Required]
    public string ApplicationName { get; set; } = "CFS.Identity";
}
