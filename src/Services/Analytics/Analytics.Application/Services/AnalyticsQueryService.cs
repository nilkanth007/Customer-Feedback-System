using Analytics.Application.Abstractions;
using Analytics.Application.Contracts;
using BuildingBlocks.Common.Caching;

namespace Analytics.Application.Services;

public interface IAnalyticsQueryService
{
    Task<DashboardDto> GetDashboardAsync(TrendFilter filter, CancellationToken cancellationToken);

    Task<DashboardSummaryDto> GetSummaryAsync(AnalyticsFilter filter, CancellationToken cancellationToken);

    Task<IReadOnlyList<TrendPointDto>> GetTrendAsync(TrendFilter filter, CancellationToken cancellationToken);

    Task<IReadOnlyList<CategoryBreakdownDto>> GetCategoryBreakdownAsync(AnalyticsFilter filter, CancellationToken cancellationToken);

    Task<IReadOnlyList<StorePerformanceDto>> GetStorePerformanceAsync(AnalyticsFilter filter, CancellationToken cancellationToken);

    Task<IReadOnlyList<RecentFeedbackDto>> GetRecentNegativeAsync(int take, Guid? storeId, CancellationToken cancellationToken);
}

public static class AnalyticsCache
{
    /// <summary>All analytics results live in this region; it is invalidated whenever a new event is processed.</summary>
    public const string Region = "analytics";
}

/// <summary>Read side of the reporting service. Every result is cached in memory (cache-aside).</summary>
public sealed class AnalyticsQueryService : IAnalyticsQueryService
{
    public const int DefaultPeriodDays = 30;
    public const int MaxRecentItems = 50;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

    private readonly IAnalyticsRepository _repository;
    private readonly ICacheService _cache;
    private readonly TimeProvider _clock;

    public AnalyticsQueryService(IAnalyticsRepository repository, ICacheService cache, TimeProvider clock)
    {
        _repository = repository;
        _cache = cache;
        _clock = clock;
    }

    public Task<DashboardDto> GetDashboardAsync(TrendFilter filter, CancellationToken cancellationToken)
    {
        var period = ResolvePeriod(filter);
        return Cached($"dashboard:{Key(period, filter.StoreId)}:{filter.Granularity}", async ct =>
        {
            var previous = PreviousPeriod(period);
            var rows = await _repository.GetStoreDaysAsync(previous.From, period.To, filter.StoreId, ct);
            var currentRows = rows.Where(r => r.Date >= period.From).ToList();

            return new DashboardDto(
                BuildSummary(period, currentRows, rows.Where(r => r.Date < period.From).ToList()),
                KpiCalculator.Trend(currentRows, period, filter.Granularity),
                await LoadCategoriesAsync(period, filter.StoreId, ct),
                KpiCalculator.Stores(currentRows),
                await _repository.GetRecentNegativeAsync(10, filter.StoreId, ct),
                _clock.GetUtcNow().UtcDateTime);
        }, cancellationToken);
    }

    public Task<DashboardSummaryDto> GetSummaryAsync(AnalyticsFilter filter, CancellationToken cancellationToken)
    {
        var period = ResolvePeriod(filter);
        return Cached($"summary:{Key(period, filter.StoreId)}", async ct =>
        {
            var previous = PreviousPeriod(period);
            var rows = await _repository.GetStoreDaysAsync(previous.From, period.To, filter.StoreId, ct);
            return BuildSummary(period, rows.Where(r => r.Date >= period.From).ToList(), rows.Where(r => r.Date < period.From).ToList());
        }, cancellationToken);
    }

    public Task<IReadOnlyList<TrendPointDto>> GetTrendAsync(TrendFilter filter, CancellationToken cancellationToken)
    {
        var period = ResolvePeriod(filter);
        return Cached($"trend:{Key(period, filter.StoreId)}:{filter.Granularity}", async ct =>
            KpiCalculator.Trend(await _repository.GetStoreDaysAsync(period.From, period.To, filter.StoreId, ct), period, filter.Granularity),
            cancellationToken);
    }

    public Task<IReadOnlyList<CategoryBreakdownDto>> GetCategoryBreakdownAsync(AnalyticsFilter filter, CancellationToken cancellationToken)
    {
        var period = ResolvePeriod(filter);
        return Cached($"categories:{Key(period, filter.StoreId)}", ct => LoadCategoriesAsync(period, filter.StoreId, ct), cancellationToken);
    }

    public Task<IReadOnlyList<StorePerformanceDto>> GetStorePerformanceAsync(AnalyticsFilter filter, CancellationToken cancellationToken)
    {
        var period = ResolvePeriod(filter);
        return Cached($"stores:{Key(period, filter.StoreId)}", async ct =>
            KpiCalculator.Stores(await _repository.GetStoreDaysAsync(period.From, period.To, filter.StoreId, ct)),
            cancellationToken);
    }

    public Task<IReadOnlyList<RecentFeedbackDto>> GetRecentNegativeAsync(int take, Guid? storeId, CancellationToken cancellationToken)
    {
        take = Math.Clamp(take, 1, MaxRecentItems);
        return Cached($"recent-negative:{take}:{storeId?.ToString() ?? "all"}", ct => _repository.GetRecentNegativeAsync(take, storeId, ct), cancellationToken);
    }

    internal PeriodDto ResolvePeriod(AnalyticsFilter filter)
    {
        var today = DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime);
        var to = filter.To ?? today;
        var from = filter.From ?? to.AddDays(-(DefaultPeriodDays - 1));
        return new PeriodDto(from, to);
    }

    internal static PeriodDto PreviousPeriod(PeriodDto period) =>
        new(period.From.AddDays(-period.Days), period.From.AddDays(-1));

    private static DashboardSummaryDto BuildSummary(PeriodDto period, IReadOnlyCollection<Domain.DailyStoreSummary> current, IReadOnlyCollection<Domain.DailyStoreSummary> previous)
    {
        var currentKpis = KpiCalculator.Summarize(current);
        var previousKpis = KpiCalculator.Summarize(previous);
        return new DashboardSummaryDto(period, currentKpis, previousKpis, KpiCalculator.Compare(currentKpis, previousKpis));
    }

    private async Task<IReadOnlyList<CategoryBreakdownDto>> LoadCategoriesAsync(PeriodDto period, Guid? storeId, CancellationToken cancellationToken)
    {
        var previous = PreviousPeriod(period);
        var current = await _repository.GetCategoryTotalsAsync(period.From, period.To, storeId, cancellationToken);
        var before = await _repository.GetCategoryTotalsAsync(previous.From, previous.To, storeId, cancellationToken);
        return KpiCalculator.Categories(current, before);
    }

    private static string Key(PeriodDto period, Guid? storeId) => $"{period.From:yyyyMMdd}-{period.To:yyyyMMdd}:{storeId?.ToString() ?? "all"}";

    private Task<T> Cached<T>(string key, Func<CancellationToken, Task<T>> factory, CancellationToken cancellationToken) =>
        _cache.GetOrCreateAsync(key, factory, CacheDuration, AnalyticsCache.Region, cancellationToken);
}
