using Analytics.Application.Abstractions;
using Analytics.Application.Contracts;
using Analytics.Application.Services;
using Analytics.Domain;
using BuildingBlocks.Domain;

namespace Analytics.UnitTests;

public class KpiCalculatorTests
{
    private static readonly Guid StoreA = Guid.NewGuid();
    private static readonly Guid StoreB = Guid.NewGuid();

    internal static DailyStoreSummary Day(Guid store, DateOnly date, params (int Rating, string Sentiment)[] feedback)
    {
        var summary = DailyStoreSummary.Create(store, store == StoreA ? "Alpha" : "Beta", date);
        foreach (var (rating, sentiment) in feedback)
        {
            summary.Apply(rating, sentiment, string.Empty);
        }

        return summary;
    }

    [Fact]
    public void Summarize_computes_average_csat_and_sentiment_split()
    {
        var rows = new[]
        {
            Day(StoreA, new DateOnly(2026, 12, 1), (5, SentimentKind.Positive), (4, SentimentKind.Positive)),
            Day(StoreB, new DateOnly(2026, 12, 2), (1, SentimentKind.Negative), (3, SentimentKind.Neutral)),
        };

        var kpis = KpiCalculator.Summarize(rows);

        Assert.Equal(4, kpis.TotalFeedback);
        Assert.Equal(3.25m, kpis.AverageRating);
        Assert.Equal(50m, kpis.CsatPercent);
        Assert.Equal(50m, kpis.PositivePercent);
        Assert.Equal(25m, kpis.NeutralPercent);
        Assert.Equal(25m, kpis.NegativePercent);
        Assert.Equal([1, 0, 1, 1, 1], kpis.RatingDistribution.Select(r => r.Count));
    }

    [Fact]
    public void Summarize_of_nothing_is_all_zero()
    {
        var kpis = KpiCalculator.Summarize([]);

        Assert.Equal(0, kpis.TotalFeedback);
        Assert.Equal(0m, kpis.AverageRating);
        Assert.Equal(0m, kpis.CsatPercent);
    }

    [Fact]
    public void Compare_returns_nulls_without_baseline_and_deltas_otherwise()
    {
        var current = KpiCalculator.Summarize([Day(StoreA, new DateOnly(2026, 12, 2), (5, SentimentKind.Positive), (5, SentimentKind.Positive))]);
        var previous = KpiCalculator.Summarize([Day(StoreA, new DateOnly(2026, 11, 2), (1, SentimentKind.Negative))]);
        var empty = KpiCalculator.Summarize([]);

        var change = KpiCalculator.Compare(current, previous);

        Assert.Equal(100m, change.TotalFeedbackChangePercent);
        Assert.Equal(4m, change.AverageRatingChange);
        Assert.Equal(100m, change.CsatChange);
        Assert.Equal(-100m, change.NegativePercentChange);
        Assert.Null(KpiCalculator.Compare(current, empty).TotalFeedbackChangePercent);
        Assert.Null(KpiCalculator.Compare(empty, previous).AverageRatingChange);
    }

    [Fact]
    public void Daily_trend_fills_missing_days()
    {
        var period = new PeriodDto(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 5));
        var rows = new[] { Day(StoreA, new DateOnly(2026, 12, 3), (4, SentimentKind.Positive)) };

        var trend = KpiCalculator.Trend(rows, period, TrendGranularity.Daily);

        Assert.Equal(5, trend.Count);
        Assert.Equal(1, trend[2].Count);
        Assert.Equal(100m, trend[2].CsatPercent);
        Assert.Equal(0, trend[0].Count);
    }

    [Fact]
    public void Weekly_and_monthly_trends_bucket_by_period_start()
    {
        var period = new PeriodDto(new DateOnly(2026, 11, 25), new DateOnly(2026, 12, 10));
        var rows = new[]
        {
            Day(StoreA, new DateOnly(2026, 11, 30), (5, SentimentKind.Positive)),
            Day(StoreA, new DateOnly(2026, 12, 1), (1, SentimentKind.Negative)),
            Day(StoreB, new DateOnly(2026, 12, 6), (3, SentimentKind.Neutral)),
        };

        var weekly = KpiCalculator.Trend(rows, period, TrendGranularity.Weekly);
        var monthly = KpiCalculator.Trend(rows, period, TrendGranularity.Monthly);

        Assert.Equal(new DateOnly(2026, 11, 23), weekly[0].PeriodStart);
        // Nov 30 (Mon), Dec 1 (Tue) and Dec 6 (Sun) all fall in the week starting Monday Nov 30.
        Assert.Equal(3, weekly.Single(p => p.PeriodStart == new DateOnly(2026, 11, 30)).Count);
        Assert.Equal(3, weekly.Count);
        Assert.Equal(2, monthly.Count);
        Assert.Equal(1, monthly[0].Count);
        Assert.Equal(2, monthly[1].Count);
    }

    [Theory]
    [InlineData(2026, 12, 16, TrendGranularity.Weekly, 2026, 12, 14)]
    [InlineData(2026, 12, 14, TrendGranularity.Weekly, 2026, 12, 14)]
    [InlineData(2026, 12, 20, TrendGranularity.Weekly, 2026, 12, 14)]
    [InlineData(2026, 12, 20, TrendGranularity.Monthly, 2026, 12, 1)]
    [InlineData(2026, 12, 20, TrendGranularity.Daily, 2026, 12, 20)]
    public void BucketStart_uses_monday_weeks_and_month_start(int y, int m, int d, TrendGranularity granularity, int ey, int em, int ed) =>
        Assert.Equal(new DateOnly(ey, em, ed), KpiCalculator.BucketStart(new DateOnly(y, m, d), granularity));

    [Fact]
    public void Stores_are_ranked_by_csat()
    {
        var rows = new[]
        {
            Day(StoreA, new DateOnly(2026, 12, 1), (2, SentimentKind.Negative), (5, SentimentKind.Positive)),
            Day(StoreB, new DateOnly(2026, 12, 1), (5, SentimentKind.Positive)),
        };

        var stores = KpiCalculator.Stores(rows);

        Assert.Equal("Beta", stores[0].StoreName);
        Assert.Equal(100m, stores[0].CsatPercent);
        Assert.Equal(50m, stores[1].NegativePercent);
    }

    [Fact]
    public void Categories_include_share_and_change_versus_previous_period()
    {
        var current = new[] { new CategoryAggregate("Pricing", 6, 12, 3), new CategoryAggregate("Cleanliness", 4, 16, 0), new CategoryAggregate("Other", 0, 0, 0) };
        var previous = new[] { new CategoryAggregate("Pricing", 3, 9, 1) };

        var categories = KpiCalculator.Categories(current, previous);

        Assert.Equal(2, categories.Count);
        Assert.Equal("Pricing", categories[0].Category);
        Assert.Equal(60m, categories[0].Percent);
        Assert.Equal(2m, categories[0].AverageRating);
        Assert.Equal(50m, categories[0].NegativePercent);
        Assert.Equal(100m, categories[0].ChangePercent);
        Assert.Null(categories[1].ChangePercent);
    }

    [Theory]
    [InlineData(1, 3, 33.3)]
    [InlineData(0, 0, 0)]
    public void Percent_rounds_to_one_decimal(int part, int total, decimal expected) =>
        Assert.Equal(expected, KpiCalculator.Percent(part, total));
}

public class DomainTests
{
    [Fact]
    public void Store_summary_counts_ratings_and_sentiment()
    {
        var summary = DailyStoreSummary.Create(Guid.NewGuid(), "Old", new DateOnly(2026, 12, 1));

        summary.Apply(1, SentimentKind.Negative, "New Name");
        summary.Apply(2, SentimentKind.Neutral, "");
        summary.Apply(3, SentimentKind.Neutral, "");
        summary.Apply(4, SentimentKind.Positive, "");
        summary.Apply(5, SentimentKind.Positive, "");

        Assert.Equal(5, summary.TotalCount);
        Assert.Equal(15, summary.RatingSum);
        Assert.Equal("New Name", summary.StoreName);
        Assert.Equal([1, 1, 1, 1, 1], new[] { summary.Rating1Count, summary.Rating2Count, summary.Rating3Count, summary.Rating4Count, summary.Rating5Count });
        Assert.Equal((2, 2, 1), (summary.PositiveCount, summary.NeutralCount, summary.NegativeCount));
        Assert.Throws<DomainException>(() => summary.Apply(9, SentimentKind.Neutral, ""));
        Assert.Throws<DomainException>(() => DailyStoreSummary.Create(Guid.Empty, "x", new DateOnly(2026, 1, 1)));
    }

    [Fact]
    public void Category_summary_apply_and_remove_are_symmetric()
    {
        var summary = DailyCategorySummary.Create(Guid.NewGuid(), new DateOnly(2026, 12, 1), "Pricing");

        summary.Apply(2, SentimentKind.Negative);
        summary.Remove(2, SentimentKind.Negative);
        summary.Remove(2, SentimentKind.Negative);

        Assert.Equal((0, 0, 0), (summary.Count, summary.RatingSum, summary.NegativeCount));
        Assert.Throws<DomainException>(() => DailyCategorySummary.Create(Guid.NewGuid(), new DateOnly(2026, 12, 1), ""));
    }

    [Fact]
    public void Snapshot_category_can_change()
    {
        var snapshot = FeedbackSnapshot.Create(Guid.NewGuid(), Guid.NewGuid(), "S", 1, "Other", SentimentKind.Negative, -1m, "bad", DateTime.UtcNow);
        snapshot.ChangeCategory("Pricing");
        Assert.Equal("Pricing", snapshot.Category);
    }
}
