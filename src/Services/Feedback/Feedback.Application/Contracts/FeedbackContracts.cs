using System.Text.Json.Serialization;
using BuildingBlocks.Common.Pagination;
using Feedback.Domain;

namespace Feedback.Application.Contracts;

public sealed record SubmitFeedbackRequest(
    [property: JsonRequired] Guid StoreId,
    [property: JsonRequired] int Rating,
    string? Comment,
    [property: JsonRequired] FeedbackChannel Channel,
    DateOnly? VisitDate,
    FeedbackCategory? CategoryHint);

public sealed record RecategorizeFeedbackRequest([property: JsonRequired] FeedbackCategory Category);

public sealed record FeedbackDto(
    Guid Id,
    Guid CustomerId,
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
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

public sealed record StoreDto(Guid Id, string Code, string Name, string City);

public sealed record LookupItem(string Value, string Label);

public sealed record LookupsDto(IReadOnlyList<LookupItem> Categories, IReadOnlyList<LookupItem> Channels, IReadOnlyList<LookupItem> Sentiments);

/// <summary>Filters for the manager feedback list.</summary>
public sealed record FeedbackListQuery : PageRequest
{
    public Guid? StoreId { get; init; }

    public FeedbackCategory? Category { get; init; }

    public Sentiment? Sentiment { get; init; }

    public int? MinRating { get; init; }

    public int? MaxRating { get; init; }

    public DateTime? FromUtc { get; init; }

    public DateTime? ToUtc { get; init; }

    public string? Search { get; init; }

    /// <summary><c>createdAt</c> (default) or <c>rating</c>.</summary>
    public string SortBy { get; init; } = "createdAt";

    /// <summary><c>desc</c> (default) or <c>asc</c>.</summary>
    public string SortDirection { get; init; } = "desc";
}
