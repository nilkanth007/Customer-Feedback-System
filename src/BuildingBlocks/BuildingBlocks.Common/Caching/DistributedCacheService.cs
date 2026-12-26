using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BuildingBlocks.Common.Caching;

/// <summary>
/// <see cref="ICacheService"/> implementation on top of <see cref="IDistributedCache"/>
/// (Redis when configured and reachable, otherwise an in-memory cache). Values are stored as JSON;
/// a cache that stops answering is treated as a miss, so requests fall back to the data source.
/// </summary>
public sealed class DistributedCacheService : ICacheService
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly IDistributedCache _cache;
    private readonly ILogger<DistributedCacheService> _logger;
    private readonly CacheOptions _options;

    public DistributedCacheService(IDistributedCache cache, IOptions<CacheOptions> options, ILogger<DistributedCacheService> logger)
    {
        _cache = cache;
        _logger = logger;
        _options = options.Value;
    }

    public async Task<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> factory,
        TimeSpan? ttl = null,
        string? region = null,
        CancellationToken cancellationToken = default)
    {
        var effectiveKey = region is null ? key : $"{region}:{await GetRegionVersionAsync(region, cancellationToken)}:{key}";

        var cached = await TryGetAsync(effectiveKey, cancellationToken);
        if (cached is not null)
        {
            _logger.LogDebug("Cache hit for {CacheKey}", effectiveKey);
            return JsonSerializer.Deserialize<T>(cached, SerializerOptions)!;
        }

        _logger.LogDebug("Cache miss for {CacheKey}", effectiveKey);
        var value = await factory(cancellationToken);
        await TrySetAsync(effectiveKey, JsonSerializer.SerializeToUtf8Bytes(value, SerializerOptions), ttl ?? DefaultTtl, cancellationToken);
        return value;
    }

    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            await _cache.RemoveAsync(key, cancellationToken);
        }
        catch (Exception ex) when (IsCacheFailure(ex))
        {
            _logger.LogWarning(ex, "Failed to remove cache key {CacheKey}", key);
        }
    }

    public async Task InvalidateRegionAsync(string region, CancellationToken cancellationToken = default)
    {
        // Bumping the version makes every previously cached key unreachable; old entries expire via TTL.
        await TrySetAsync(VersionKey(region), System.Text.Encoding.UTF8.GetBytes(Guid.NewGuid().ToString("N")), TimeSpan.FromDays(7), cancellationToken);
        _logger.LogDebug("Cache region {CacheRegion} invalidated", region);
    }

    private TimeSpan DefaultTtl => TimeSpan.FromSeconds(_options.DefaultTtlSeconds);

    private static string VersionKey(string region) => $"region-version:{region}";

    private async Task<string> GetRegionVersionAsync(string region, CancellationToken cancellationToken)
    {
        var bytes = await TryGetAsync(VersionKey(region), cancellationToken);
        return bytes is null ? "0" : System.Text.Encoding.UTF8.GetString(bytes);
    }

    private async Task<byte[]?> TryGetAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            return await _cache.GetAsync(key, cancellationToken);
        }
        catch (Exception ex) when (IsCacheFailure(ex))
        {
            _logger.LogWarning(ex, "Cache read failed for {CacheKey}; falling back to the data source", key);
            return null;
        }
    }

    private async Task TrySetAsync(string key, byte[] value, TimeSpan ttl, CancellationToken cancellationToken)
    {
        try
        {
            await _cache.SetAsync(key, value, new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl }, cancellationToken);
        }
        catch (Exception ex) when (IsCacheFailure(ex))
        {
            _logger.LogWarning(ex, "Cache write failed for {CacheKey}", key);
        }
    }

    private static bool IsCacheFailure(Exception ex) => ex is not OperationCanceledException;
}
