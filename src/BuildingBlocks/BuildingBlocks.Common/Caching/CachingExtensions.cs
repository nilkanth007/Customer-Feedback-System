using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace BuildingBlocks.Common.Caching;

public static class CachingExtensions
{
    /// <summary>
    /// Registers <see cref="ICacheService"/> on Redis when <c>Redis:Enabled</c> is true and the server answers at
    /// startup; otherwise on an in-memory cache, so the service keeps working without Redis. A "redis" health
    /// check reports Degraded (never Unhealthy) when Redis is not in use or stops answering.
    /// </summary>
    public static IServiceCollection AddCaching(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<CacheOptions>()
            .Bind(configuration.GetSection(CacheOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<RedisOptions>()
            .Bind(configuration.GetSection(RedisOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<ICacheService, DistributedCacheService>();

        var redis = configuration.GetSection(RedisOptions.SectionName).Get<RedisOptions>() ?? new RedisOptions();
        if (!redis.Enabled)
        {
            services.AddDistributedMemoryCache();
            return services;
        }

        var connection = TryConnect(redis, out var error);
        if (connection is null)
        {
            services.AddDistributedMemoryCache();
            services.AddHostedService(sp => new RedisFallbackNotice(sp.GetRequiredService<ILogger<RedisFallbackNotice>>(), redis.ConnectionString, error));
            services.AddHealthChecks().AddCheck("redis",
                () => HealthCheckResult.Degraded($"Redis at {redis.ConnectionString} was not reachable at startup; using the in-memory cache."),
                tags: ["ready"]);
            return services;
        }

        services.AddSingleton(connection);
        services.AddStackExchangeRedisCache(options =>
        {
            options.ConnectionMultiplexerFactory = () => Task.FromResult(connection);
            options.InstanceName = redis.InstanceName;
        });
        services.AddHealthChecks().Add(new HealthCheckRegistration(
            "redis", _ => new RedisHealthCheck(connection), HealthStatus.Degraded, ["ready"]));
        return services;
    }

    /// <summary>Connects once with a short timeout; returns null (and the reason) when the server does not answer.</summary>
    internal static IConnectionMultiplexer? TryConnect(RedisOptions redis, out string? error)
    {
        try
        {
            var options = ConfigurationOptions.Parse(redis.ConnectionString);
            options.AbortOnConnectFail = true;
            options.ConnectTimeout = redis.ConnectTimeoutMilliseconds;
            options.ConnectRetry = 1;
            error = null;
            return ConnectionMultiplexer.Connect(options);
        }
        catch (Exception ex) when (ex is RedisConnectionException or RedisException or ArgumentException)
        {
            error = ex.Message;
            return null;
        }
    }
}

/// <summary>Reports Degraded (not Unhealthy) when Redis stops answering: the cache then falls back to the data source.</summary>
internal sealed class RedisHealthCheck : IHealthCheck
{
    private readonly IConnectionMultiplexer _connection;

    public RedisHealthCheck(IConnectionMultiplexer connection) => _connection = connection;

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var latency = await _connection.GetDatabase().PingAsync();
            return HealthCheckResult.Healthy($"Redis answered in {latency.TotalMilliseconds:0.#} ms.");
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, "Redis is not answering; reads fall back to the database.", ex);
        }
    }
}

/// <summary>Logs once at startup that the in-memory cache is used because Redis could not be reached.</summary>
internal sealed class RedisFallbackNotice : IHostedService
{
    private readonly ILogger<RedisFallbackNotice> _logger;
    private readonly string _connectionString;
    private readonly string? _error;

    public RedisFallbackNotice(ILogger<RedisFallbackNotice> logger, string connectionString, string? error)
    {
        _logger = logger;
        _connectionString = connectionString;
        _error = error;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogWarning("Redis at {RedisConnection} is not reachable ({RedisError}); using the in-memory cache instead", _connectionString, _error);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
