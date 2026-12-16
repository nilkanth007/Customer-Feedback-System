using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingBlocks.Common.Caching;

public static class CachingExtensions
{
    /// <summary>
    /// Registers an in-memory cache behind <see cref="ICacheService"/>. Each service keeps its own cache, which
    /// is all this system needs: a cached value is only ever read and invalidated by the service that owns it.
    /// To share a cache between several copies of a service, register another <c>IDistributedCache</c>
    /// (for example SQL Server or Redis) here; nothing else changes.
    /// </summary>
    public static IServiceCollection AddCaching(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<CacheOptions>()
            .Bind(configuration.GetSection(CacheOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddDistributedMemoryCache();
        services.AddSingleton<ICacheService, DistributedCacheService>();
        return services;
    }
}
