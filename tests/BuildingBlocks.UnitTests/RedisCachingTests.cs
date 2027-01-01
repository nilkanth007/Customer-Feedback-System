using BuildingBlocks.Common.Caching;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace BuildingBlocks.UnitTests;

/// <summary>Runs only when a Redis server is available: set CFS_TEST_REDIS, e.g. localhost:18379 (docker compose up -d redis).</summary>
public sealed class RedisFactAttribute : FactAttribute
{
    public RedisFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CFS_TEST_REDIS")))
        {
            Skip = "Set CFS_TEST_REDIS to a Redis connection string (for example localhost:18379) to run the Redis tests.";
        }
    }
}

public sealed class RedisCachingTests
{
    private static ServiceProvider Build(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddCaching(configuration);
        return services.BuildServiceProvider();
    }

    /// <summary>Fails with a clear message when CFS_TEST_REDIS is set but nothing answers there.</summary>
    private static void AssertRedisConnected(ServiceProvider provider) =>
        Assert.True(provider.GetService<IConnectionMultiplexer>() is not null,
            $"No Redis server answered at {Environment.GetEnvironmentVariable("CFS_TEST_REDIS")} (CFS_TEST_REDIS). Start Redis there (docker compose up -d redis), or unset the variable.");

    private static async Task<int> CountFactoryCalls(ICacheService cache, string key, int reads, string? region = null)
    {
        var calls = 0;
        for (var i = 0; i < reads; i++)
        {
            await cache.GetOrCreateAsync(key, _ => Task.FromResult(++calls), region: region);
        }

        return calls;
    }

    [Fact]
    public async Task Disabled_redis_uses_the_memory_cache_without_a_redis_health_check()
    {
        await using var provider = Build(new() { ["Redis:Enabled"] = "false" });

        Assert.IsType<MemoryDistributedCache>(provider.GetRequiredService<IDistributedCache>());
        Assert.DoesNotContain(provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations, r => r.Name == "redis");
        Assert.Equal(1, await CountFactoryCalls(provider.GetRequiredService<ICacheService>(), "k", 3));
    }

    [Fact]
    public async Task Unreachable_redis_falls_back_to_the_memory_cache_and_reports_degraded()
    {
        await using var provider = Build(new()
        {
            ["Redis:Enabled"] = "true",
            ["Redis:ConnectionString"] = "127.0.0.1:1",
            ["Redis:ConnectTimeoutMilliseconds"] = "300",
        });

        Assert.IsType<MemoryDistributedCache>(provider.GetRequiredService<IDistributedCache>());
        Assert.Single(provider.GetServices<IHostedService>(), s => s is RedisFallbackNotice);
        var report = await provider.GetRequiredService<HealthCheckService>().CheckHealthAsync();
        Assert.Equal(HealthStatus.Degraded, report.Entries["redis"].Status);
        Assert.Equal(HealthStatus.Degraded, report.Status); // a missing Redis must not make the service unready
        Assert.Equal(1, await CountFactoryCalls(provider.GetRequiredService<ICacheService>(), "k", 3)); // the memory cache still caches
    }

    [Fact]
    public void Redis_options_are_validated()
    {
        using var provider = Build(new() { ["Redis:Enabled"] = "false", ["Redis:ConnectTimeoutMilliseconds"] = "1" });

        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<RedisOptions>>().Value);
    }

    [RedisFact]
    public async Task Reachable_redis_is_used_with_the_service_prefix_and_reports_healthy()
    {
        var connectionString = Environment.GetEnvironmentVariable("CFS_TEST_REDIS")!;
        var prefix = $"cfs:test:{Guid.NewGuid():N}:";
        await using var provider = Build(new()
        {
            ["Redis:Enabled"] = "true",
            ["Redis:ConnectionString"] = connectionString,
            ["Redis:InstanceName"] = prefix,
        });
        AssertRedisConnected(provider);
        var cache = provider.GetRequiredService<ICacheService>();
        var redis = provider.GetRequiredService<IConnectionMultiplexer>().GetDatabase();

        Assert.IsAssignableFrom<RedisCache>(provider.GetRequiredService<IDistributedCache>());
        Assert.Equal(1, await CountFactoryCalls(cache, "stores", 3)); // later reads are served from Redis
        Assert.True(await redis.KeyExistsAsync(prefix + "stores")); // stored under the service prefix
        var ttl = await redis.KeyTimeToLiveAsync(prefix + "stores");
        Assert.True(ttl > TimeSpan.Zero, "entries expire");

        Assert.Equal(1, await CountFactoryCalls(cache, "dashboard", 2, region: "analytics"));
        await cache.InvalidateRegionAsync("analytics");
        Assert.Equal(1, await CountFactoryCalls(cache, "dashboard", 2, region: "analytics")); // fresh entry after invalidation

        await cache.RemoveAsync("stores");
        Assert.False(await redis.KeyExistsAsync(prefix + "stores"));

        var report = await provider.GetRequiredService<HealthCheckService>().CheckHealthAsync();
        Assert.Equal(HealthStatus.Healthy, report.Entries["redis"].Status);
    }

    [RedisFact]
    public async Task Values_written_by_one_service_instance_are_read_by_another()
    {
        var settings = new Dictionary<string, string?>
        {
            ["Redis:Enabled"] = "true",
            ["Redis:ConnectionString"] = Environment.GetEnvironmentVariable("CFS_TEST_REDIS"),
            ["Redis:InstanceName"] = $"cfs:test:{Guid.NewGuid():N}:",
        };
        await using var first = Build(settings);
        await using var second = Build(settings);
        AssertRedisConnected(first);

        await first.GetRequiredService<ICacheService>().GetOrCreateAsync("shared", _ => Task.FromResult("from first"));
        var value = await second.GetRequiredService<ICacheService>().GetOrCreateAsync("shared", _ => Task.FromResult("from second"));

        Assert.Equal("from first", value); // both copies of a service share one Redis cache
    }
}
