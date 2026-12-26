using System.ComponentModel.DataAnnotations;

namespace BuildingBlocks.Common.Caching;

/// <summary>
/// Redis cache settings bound from the <c>Redis</c> configuration section. Locally the Redis server is
/// Garnet (a Redis-compatible server from Microsoft that start.bat runs); any Redis server works.
/// </summary>
public sealed class RedisOptions
{
    public const string SectionName = "Redis";

    /// <summary>When false, or when the server cannot be reached at startup, an in-memory cache is used.</summary>
    public bool Enabled { get; set; }

    /// <summary>StackExchange.Redis connection string, e.g. <c>localhost:18379</c>.</summary>
    public string ConnectionString { get; set; } = "localhost:18379";

    /// <summary>Key prefix that keeps each service's entries apart, e.g. <c>cfs:analytics:</c>.</summary>
    [Required]
    public string InstanceName { get; set; } = "cfs:";

    /// <summary>How long to wait for the server at startup before falling back to the in-memory cache.</summary>
    [Range(100, 30_000)]
    public int ConnectTimeoutMilliseconds { get; set; } = 3000;
}
