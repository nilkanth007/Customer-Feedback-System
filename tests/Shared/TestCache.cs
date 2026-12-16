using BuildingBlocks.Common.Caching;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace TestSupport;

internal static class TestCache
{
    /// <summary>A real <see cref="DistributedCacheService"/> over an in-memory distributed cache.</summary>
    public static ICacheService Create() =>
        new DistributedCacheService(
            new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())),
            Options.Create(new CacheOptions()),
            NullLogger<DistributedCacheService>.Instance);

    /// <summary>A cache that never caches (always invokes the factory).</summary>
    public static ICacheService PassThrough()
    {
        var mock = new Mock<ICacheService>();
        mock.Setup(c => c.GetOrCreateAsync(It.IsAny<string>(), It.IsAny<Func<CancellationToken, Task<It.IsAnyType>>>(), It.IsAny<TimeSpan?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(new InvocationFunc(invocation =>
            {
                var factory = (Delegate)invocation.Arguments[1];
                return factory.DynamicInvoke(invocation.Arguments[4])!;
            }));
        return mock.Object;
    }
}
