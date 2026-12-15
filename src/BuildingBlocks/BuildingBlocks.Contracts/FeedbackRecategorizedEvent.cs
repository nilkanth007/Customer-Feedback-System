namespace BuildingBlocks.Contracts;

/// <summary>
/// Published by the Feedback service when a manager changes the category of a feedback entry.
/// </summary>
public sealed record FeedbackRecategorizedEvent : IntegrationEvent
{
    public required Guid FeedbackId { get; init; }

    public required Guid StoreId { get; init; }

    public required string PreviousCategory { get; init; }

    public required string NewCategory { get; init; }

    public required int Rating { get; init; }

    public required string Sentiment { get; init; }

    public required DateTime SubmittedAtUtc { get; init; }
}
