namespace ApiGateway.GraphQL;

// The gateway's own read models for the GraphQL API. They mirror the JSON the Feedback and Analytics services
// return, so the gateway stays independent of the services' code (it shares no assemblies with them).

public enum FeedbackCategory
{
    Other,
    ProductQuality,
    StaffBehaviour,
    Cleanliness,
    Pricing,
    CheckoutWaitTime,
    ProductAvailability,
}

public enum Sentiment
{
    Negative,
    Neutral,
    Positive,
}

public enum FeedbackChannel
{
    InStore,
    Online,
    MobileApp,
    Phone,
}

public enum CategorySource
{
    Automatic,
    Manual,
}

public enum TrendGranularity
{
    Daily,
    Weekly,
    Monthly,
}

public sealed record Store(Guid Id, string Code, string Name, string City);

/// <summary>One feedback entry. The customer's identity is deliberately not exposed.</summary>
public sealed record Feedback(
    Guid Id,
    Guid StoreId,
    string StoreName,
    int Rating,
    string? Comment,
    FeedbackChannel Channel,
    DateOnly? VisitDate,
    FeedbackCategory Category,
    CategorySource CategorySource,
    Sentiment Sentiment,
    decimal SentimentScore,
    DateTime CreatedAtUtc);

public sealed record FeedbackPage(IReadOnlyList<Feedback> Items, int Page, int PageSize, int TotalCount);

public sealed record Period(DateOnly From, DateOnly To);

public sealed record RatingCount(int Rating, int Count);

public sealed record Kpis(
    int TotalFeedback,
    decimal AverageRating,
    decimal CsatPercent,
    decimal PositivePercent,
    decimal NeutralPercent,
    decimal NegativePercent,
    IReadOnlyList<RatingCount> RatingDistribution);

public sealed record KpiChange(decimal? TotalFeedbackChangePercent, decimal? AverageRatingChange, decimal? CsatChange, decimal? NegativePercentChange);

public sealed record DashboardSummary(Period Period, Kpis Current, Kpis Previous, KpiChange Change);

public sealed record TrendPoint(DateOnly PeriodStart, int Count, decimal AverageRating, decimal CsatPercent, int Positive, int Neutral, int Negative);

public sealed record CategoryBreakdown(string Category, int Count, decimal Percent, decimal AverageRating, decimal NegativePercent, decimal? ChangePercent);

public sealed record StorePerformance(Guid StoreId, string StoreName, int Count, decimal AverageRating, decimal CsatPercent, decimal NegativePercent);

public sealed record RecentFeedback(Guid FeedbackId, Guid StoreId, string StoreName, int Rating, string Category, string Sentiment, string? CommentExcerpt, DateTime SubmittedAtUtc);

public sealed record Dashboard(
    DashboardSummary Summary,
    IReadOnlyList<TrendPoint> Trend,
    IReadOnlyList<CategoryBreakdown> Categories,
    IReadOnlyList<StorePerformance> Stores,
    IReadOnlyList<RecentFeedback> RecentNegative,
    DateTime GeneratedAtUtc);
