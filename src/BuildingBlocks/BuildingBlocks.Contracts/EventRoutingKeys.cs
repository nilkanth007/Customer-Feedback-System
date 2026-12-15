namespace BuildingBlocks.Contracts;

/// <summary>
/// Routing keys used on the shared topic exchange.
/// </summary>
public static class EventRoutingKeys
{
    public const string FeedbackSubmitted = "feedback.submitted";
    public const string FeedbackRecategorized = "feedback.recategorized";
}
