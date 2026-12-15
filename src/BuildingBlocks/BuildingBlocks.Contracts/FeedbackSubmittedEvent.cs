namespace BuildingBlocks.Contracts;

/// <summary>
/// Published by the Feedback service once a feedback entry has been persisted.
/// </summary>
public sealed record FeedbackSubmittedEvent : IntegrationEvent
{
    public required Guid FeedbackId { get; init; }

    public required Guid StoreId { get; init; }

    public required string StoreName { get; init; }

    public required int Rating { get; init; }

    public required string Category { get; init; }

    public required string Sentiment { get; init; }

    public decimal SentimentScore { get; init; }

    public string? CommentExcerpt { get; init; }

    public required DateTime SubmittedAtUtc { get; init; }
}
