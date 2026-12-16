using BuildingBlocks.Common.Caching;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TestSupport;

namespace BuildingBlocks.UnitTests;

public class DistributedCacheServiceTests
{
    [Fact]
    public async Task GetOrCreate_invokes_factory_once_then_serves_from_cache()
    {
        var cache = TestCache.Create();
        var calls = 0;

        Task<List<int>> Factory(CancellationToken _)
        {
            calls++;
            return Task.FromResult(new List<int> { 1, 2, 3 });
        }

        var first = await cache.GetOrCreateAsync("numbers", Factory);
        var second = await cache.GetOrCreateAsync("numbers", Factory);

        Assert.Equal(1, calls);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task InvalidateRegion_forces_reload_of_region_entries()
    {
        var cache = TestCache.Create();
        var version = 0;
        Task<int> Factory(CancellationToken _) => Task.FromResult(++version);

        Assert.Equal(1, await cache.GetOrCreateAsync("k", Factory, region: "reports"));
        Assert.Equal(1, await cache.GetOrCreateAsync("k", Factory, region: "reports"));

        await cache.InvalidateRegionAsync("reports");

        Assert.Equal(2, await cache.GetOrCreateAsync("k", Factory, region: "reports"));
    }

    [Fact]
    public async Task Remove_evicts_entry()
    {
        var cache = TestCache.Create();
        var calls = 0;
        Task<string> Factory(CancellationToken _) => Task.FromResult($"v{++calls}");

        await cache.GetOrCreateAsync("key", Factory);
        await cache.RemoveAsync("key");

        Assert.Equal("v2", await cache.GetOrCreateAsync("key", Factory));
    }

    [Fact]
    public async Task Cache_failures_fall_back_to_the_data_source()
    {
        var broken = new Mock<IDistributedCache>();
        broken.Setup(c => c.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("redis down"));
        broken.Setup(c => c.SetAsync(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<DistributedCacheEntryOptions>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("redis down"));
        broken.Setup(c => c.RemoveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("redis down"));
        var cache = new DistributedCacheService(broken.Object, Options.Create(new CacheOptions()), NullLogger<DistributedCacheService>.Instance);

        var value = await cache.GetOrCreateAsync("key", _ => Task.FromResult(42), region: "r");
        await cache.RemoveAsync("key");
        await cache.InvalidateRegionAsync("r");

        Assert.Equal(42, value);
    }
}
