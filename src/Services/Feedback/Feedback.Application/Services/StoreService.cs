using BuildingBlocks.Common.Caching;
using Feedback.Application.Abstractions;
using Feedback.Application.Contracts;
using Feedback.Domain;

namespace Feedback.Application.Services;

public interface IStoreService
{
    Task<IReadOnlyList<StoreDto>> GetActiveStoresAsync(CancellationToken cancellationToken);

    LookupsDto GetLookups();
}

/// <summary>Store reference data (cached in memory) and enum lookups for the UI.</summary>
public sealed class StoreService : IStoreService
{
    public const string ActiveStoresCacheKey = "stores:active:v1";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

    private static readonly LookupsDto Lookups = new(
        Enum.GetValues<FeedbackCategory>().Select(c => new LookupItem(c.ToString(), Humanize(c.ToString()))).ToList(),
        Enum.GetValues<FeedbackChannel>().Select(c => new LookupItem(c.ToString(), Humanize(c.ToString()))).ToList(),
        Enum.GetValues<Sentiment>().Select(c => new LookupItem(c.ToString(), c.ToString())).ToList());

    private readonly IStoreRepository _stores;
    private readonly ICacheService _cache;

    public StoreService(IStoreRepository stores, ICacheService cache)
    {
        _stores = stores;
        _cache = cache;
    }

    public async Task<IReadOnlyList<StoreDto>> GetActiveStoresAsync(CancellationToken cancellationToken) =>
        await _cache.GetOrCreateAsync<List<StoreDto>>(
            ActiveStoresCacheKey,
            async ct => [.. await _stores.GetActiveAsync(ct)],
            CacheDuration,
            cancellationToken: cancellationToken);

    public LookupsDto GetLookups() => Lookups;

    internal static string Humanize(string value) => value switch
    {
        nameof(FeedbackCategory.StaffBehaviour) => "Staff Behaviour",
        nameof(FeedbackCategory.CheckoutWaitTime) => "Checkout / Wait Time",
        _ => string.Concat(value.Select((c, i) => i > 0 && char.IsUpper(c) ? " " + c : c.ToString())),
    };
}
