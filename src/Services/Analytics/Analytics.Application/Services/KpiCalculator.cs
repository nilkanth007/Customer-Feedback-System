using Analytics.Application.Contracts;
using Analytics.Domain;

namespace Analytics.Application.Services;

/// <summary>Pure KPI math over pre-aggregated daily rows (easy to unit test).</summary>
internal static class KpiCalculator
{
    public static KpiSummaryDto Summarize(IReadOnlyCollection<DailyStoreSummary> rows)
    {
        var total = rows.Sum(r => r.TotalCount);
        int[] ratings =
        [
            rows.Sum(r => r.Rating1Count), rows.Sum(r => r.Rating2Count), rows.Sum(r => r.Rating3Count),
            rows.Sum(r => r.Rating4Count), rows.Sum(r => r.Rating5Count),
        ];

        return new KpiSummaryDto(
            total,
            Average(rows.Sum(r => r.RatingSum), total),
            Percent(ratings[3] + ratings[4], total),
            Percent(rows.Sum(r => r.PositiveCount), total),
            Percent(rows.Sum(r => r.NeutralCount), total),
            Percent(rows.Sum(r => r.NegativeCount), total),
            ratings.Select((count, index) => new RatingCountDto(index + 1, count)).ToList());
    }

    public static KpiChangeDto Compare(KpiSummaryDto current, KpiSummaryDto previous)
    {
        if (previous.TotalFeedback == 0)
        {
            return new KpiChangeDto(null, null, null, null);
        }

        return new KpiChangeDto(
            ChangePercent(current.TotalFeedback, previous.TotalFeedback),
            current.TotalFeedback == 0 ? null : decimal.Round(current.AverageRating - previous.AverageRating, 2),
            current.TotalFeedback == 0 ? null : decimal.Round(current.CsatPercent - previous.CsatPercent, 1),
            current.TotalFeedback == 0 ? null : decimal.Round(current.NegativePercent - previous.NegativePercent, 1));
    }

    public static IReadOnlyList<TrendPointDto> Trend(IReadOnlyCollection<DailyStoreSummary> rows, PeriodDto period, TrendGranularity granularity)
    {
        var buckets = rows
            .GroupBy(r => BucketStart(r.Date, granularity))
            .ToDictionary(g => g.Key, g => g.ToList());

        var points = new List<TrendPointDto>();
        for (var start = BucketStart(period.From, granularity); start <= period.To; start = NextBucket(start, granularity))
        {
            var bucket = buckets.GetValueOrDefault(start) ?? [];
            var total = bucket.Sum(r => r.TotalCount);
            points.Add(new TrendPointDto(
                start,
                total,
                Average(bucket.Sum(r => r.RatingSum), total),
                Percent(bucket.Sum(r => r.Rating4Count + r.Rating5Count), total),
                bucket.Sum(r => r.PositiveCount),
                bucket.Sum(r => r.NeutralCount),
                bucket.Sum(r => r.NegativeCount)));
        }

        return points;
    }

    public static IReadOnlyList<StorePerformanceDto> Stores(IReadOnlyCollection<DailyStoreSummary> rows) =>
        rows.GroupBy(r => r.StoreId)
            .Select(g =>
            {
                var total = g.Sum(r => r.TotalCount);
                return new StorePerformanceDto(
                    g.Key,
                    g.OrderByDescending(r => r.Date).First().StoreName,
                    total,
                    Average(g.Sum(r => r.RatingSum), total),
                    Percent(g.Sum(r => r.Rating4Count + r.Rating5Count), total),
                    Percent(g.Sum(r => r.NegativeCount), total));
            })
            .OrderByDescending(s => s.CsatPercent)
            .ThenByDescending(s => s.Count)
            .ToList();

    public static IReadOnlyList<CategoryBreakdownDto> Categories(
        IReadOnlyCollection<Abstractions.CategoryAggregate> current,
        IReadOnlyCollection<Abstractions.CategoryAggregate> previous)
    {
        var total = current.Sum(c => c.Count);
        var previousByCategory = previous.ToDictionary(p => p.Category, p => p.Count, StringComparer.Ordinal);

        return current
            .Where(c => c.Count > 0)
            .Select(c => new CategoryBreakdownDto(
                c.Category,
                c.Count,
                Percent(c.Count, total),
                Average(c.RatingSum, c.Count),
                Percent(c.NegativeCount, c.Count),
                previousByCategory.TryGetValue(c.Category, out var before) && before > 0 ? ChangePercent(c.Count, before) : null))
            .OrderByDescending(c => c.Count)
            .ThenBy(c => c.Category, StringComparer.Ordinal)
            .ToList();
    }

    public static DateOnly BucketStart(DateOnly date, TrendGranularity granularity) => granularity switch
    {
        TrendGranularity.Weekly => date.AddDays(-(((int)date.DayOfWeek + 6) % 7)),
        TrendGranularity.Monthly => new DateOnly(date.Year, date.Month, 1),
        _ => date,
    };

    private static DateOnly NextBucket(DateOnly start, TrendGranularity granularity) => granularity switch
    {
        TrendGranularity.Weekly => start.AddDays(7),
        TrendGranularity.Monthly => start.AddMonths(1),
        _ => start.AddDays(1),
    };

    public static decimal Average(int sum, int count) => count == 0 ? 0m : decimal.Round(sum / (decimal)count, 2);

    public static decimal Percent(int part, int total) => total == 0 ? 0m : decimal.Round(part * 100m / total, 1);

    public static decimal? ChangePercent(int current, int previous) =>
        previous == 0 ? null : decimal.Round((current - previous) * 100m / previous, 1);
}
