namespace Analytics.Application.Contracts;

public enum TrendGranularity
{
    Daily = 0,
    Weekly = 1,
    Monthly = 2,
}

/// <summary>Date range (UTC calendar days, inclusive) and optional store filter. Defaults to the last 30 days.</summary>
public record AnalyticsFilter
{
    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }

    public Guid? StoreId { get; init; }
}

public sealed record TrendFilter : AnalyticsFilter
{
    public TrendGranularity Granularity { get; init; } = TrendGranularity.Daily;
}

public sealed record PeriodDto(DateOnly From, DateOnly To)
{
    public int Days => To.DayNumber - From.DayNumber + 1;
}

public sealed record RatingCountDto(int Rating, int Count);

public sealed record KpiSummaryDto(
    int TotalFeedback,
    decimal AverageRating,
    decimal CsatPercent,
    decimal PositivePercent,
    decimal NeutralPercent,
    decimal NegativePercent,
    IReadOnlyList<RatingCountDto> RatingDistribution);

/// <summary>Change versus the previous period of equal length (null when there is no baseline).</summary>
public sealed record KpiChangeDto(decimal? TotalFeedbackChangePercent, decimal? AverageRatingChange, decimal? CsatChange, decimal? NegativePercentChange);

public sealed record DashboardSummaryDto(PeriodDto Period, KpiSummaryDto Current, KpiSummaryDto Previous, KpiChangeDto Change);

public sealed record TrendPointDto(DateOnly PeriodStart, int Count, decimal AverageRating, decimal CsatPercent, int Positive, int Neutral, int Negative);

public sealed record CategoryBreakdownDto(string Category, int Count, decimal Percent, decimal AverageRating, decimal NegativePercent, decimal? ChangePercent);

public sealed record StorePerformanceDto(Guid StoreId, string StoreName, int Count, decimal AverageRating, decimal CsatPercent, decimal NegativePercent);

public sealed record RecentFeedbackDto(
    Guid FeedbackId, Guid StoreId, string StoreName, int Rating, string Category, string Sentiment, string? CommentExcerpt, DateTime SubmittedAtUtc);

/// <summary>Everything the store-manager landing page needs, in one call.</summary>
public sealed record DashboardDto(
    DashboardSummaryDto Summary,
    IReadOnlyList<TrendPointDto> Trend,
    IReadOnlyList<CategoryBreakdownDto> Categories,
    IReadOnlyList<StorePerformanceDto> Stores,
    IReadOnlyList<RecentFeedbackDto> RecentNegative,
    DateTime GeneratedAtUtc);
