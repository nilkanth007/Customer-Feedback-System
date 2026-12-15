namespace BuildingBlocks.Common.Caching;

/// <summary>
/// Cache-aside abstraction over the distributed cache (Redis).
/// Cache failures never break a request: the value is loaded from the source instead.
/// </summary>
public interface ICacheService
{
    /// <summary>
    /// Returns the cached value for <paramref name="key"/> or loads it with <paramref name="factory"/>
    /// and caches it. When <paramref name="region"/> is supplied the key is scoped to the region's
    /// current version, so <see cref="InvalidateRegionAsync"/> evicts every entry of the region at once.
    /// </summary>
    Task<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> factory,
        TimeSpan? ttl = null,
        string? region = null,
        CancellationToken cancellationToken = default);

    Task RemoveAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Invalidates all entries cached under <paramref name="region"/>.</summary>
    Task InvalidateRegionAsync(string region, CancellationToken cancellationToken = default);
}
