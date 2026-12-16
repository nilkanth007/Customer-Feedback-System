using BuildingBlocks.Common.Caching;
using Feedback.Application.Abstractions;

namespace Feedback.Application.Categorization;

public interface ICategoryRuleProvider
{
    Task<IReadOnlyList<KeywordRule>> GetRulesAsync(CancellationToken cancellationToken);
}

/// <summary>Loads keyword rules from the database and caches them in memory.</summary>
public sealed class CachedCategoryRuleProvider : ICategoryRuleProvider
{
    public const string CacheKey = "category-rules:v1";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

    private readonly ICategoryRuleRepository _repository;
    private readonly ICacheService _cache;

    public CachedCategoryRuleProvider(ICategoryRuleRepository repository, ICacheService cache)
    {
        _repository = repository;
        _cache = cache;
    }

    public async Task<IReadOnlyList<KeywordRule>> GetRulesAsync(CancellationToken cancellationToken) =>
        await _cache.GetOrCreateAsync<List<KeywordRule>>(
            CacheKey,
            async ct => [.. await _repository.GetActiveRulesAsync(ct)],
            CacheDuration,
            cancellationToken: cancellationToken);
}
