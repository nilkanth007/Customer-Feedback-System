using System.ComponentModel.DataAnnotations;

namespace BuildingBlocks.Common.Caching;

/// <summary>Redis cache settings bound from the <c>Redis</c> configuration section.</summary>
public sealed class RedisOptions
{
    public const string SectionName = "Redis";

    /// <summary>When false an in-process memory cache is used instead (handy for local runs without Redis).</summary>
    public bool Enabled { get; set; } = true;

    public string ConnectionString { get; set; } = "localhost:6379";

    /// <summary>Key prefix that isolates each service's entries, e.g. <c>cfs:analytics:</c>.</summary>
    [Required]
    public string InstanceName { get; set; } = "cfs:";

    [Range(1, 86_400)]
    public int DefaultTtlSeconds { get; set; } = 300;
}
