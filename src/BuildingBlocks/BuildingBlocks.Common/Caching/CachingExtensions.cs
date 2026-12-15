using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingBlocks.Common.Caching;

public static class CachingExtensions
{
    /// <summary>
    /// Registers Redis as the distributed cache (or an in-memory fallback when <c>Redis:Enabled</c> is false)
    /// together with <see cref="ICacheService"/> and a Redis health check.
    /// </summary>
    public static IServiceCollection AddRedisCaching(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(RedisOptions.SectionName);
        services.AddOptions<RedisOptions>().Bind(section).ValidateDataAnnotations().ValidateOnStart();
        var options = section.Get<RedisOptions>() ?? new RedisOptions();

        if (options.Enabled)
        {
            services.AddStackExchangeRedisCache(redis =>
            {
                redis.Configuration = options.ConnectionString;
                redis.InstanceName = options.InstanceName;
            });
            services.AddHealthChecks().AddRedis(options.ConnectionString, name: "redis", tags: ["ready"]);
        }
        else
        {
            services.AddDistributedMemoryCache();
        }

        services.AddSingleton<ICacheService, DistributedCacheService>();
        return services;
    }
}
