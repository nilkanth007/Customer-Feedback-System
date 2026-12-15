using BuildingBlocks.Domain;

namespace Analytics.Domain;

/// <summary>Read-model copy of a feedback entry used for "recent negative feedback" lists.</summary>
public sealed class FeedbackSnapshot : Entity
{
    private FeedbackSnapshot()
    {
    }

    public Guid StoreId { get; private set; }

    public string StoreName { get; private set; } = string.Empty;

    public int Rating { get; private set; }

    public string Category { get; private set; } = string.Empty;

    public string Sentiment { get; private set; } = string.Empty;

    public decimal SentimentScore { get; private set; }

    public string? CommentExcerpt { get; private set; }

    public DateTime SubmittedAtUtc { get; private set; }

    public static FeedbackSnapshot Create(
        Guid feedbackId, Guid storeId, string storeName, int rating, string category, string sentiment, decimal sentimentScore, string? commentExcerpt, DateTime submittedAtUtc) =>
        new()
        {
            Id = feedbackId,
            StoreId = storeId,
            StoreName = storeName,
            Rating = rating,
            Category = category,
            Sentiment = sentiment,
            SentimentScore = sentimentScore,
            CommentExcerpt = commentExcerpt,
            SubmittedAtUtc = submittedAtUtc,
        };

    public void ChangeCategory(string category) => Category = category;
}

/// <summary>Records processed integration event ids so redelivered messages are ignored (idempotency).</summary>
public sealed class ProcessedEvent
{
    public Guid EventId { get; set; }

    public string EventType { get; set; } = string.Empty;

    public DateTime ProcessedAtUtc { get; set; }
}
