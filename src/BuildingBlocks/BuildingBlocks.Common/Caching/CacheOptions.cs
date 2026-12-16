using System.ComponentModel.DataAnnotations;

namespace BuildingBlocks.Common.Caching;

/// <summary>Cache settings bound from the <c>Cache</c> configuration section.</summary>
public sealed class CacheOptions
{
    public const string SectionName = "Cache";

    /// <summary>How long cached values live unless a shorter time is given.</summary>
    [Range(1, 86_400)]
    public int DefaultTtlSeconds { get; set; } = 300;
}
