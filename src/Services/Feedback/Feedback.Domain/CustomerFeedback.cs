using BuildingBlocks.Domain;

namespace Feedback.Domain;

/// <summary>A single piece of customer feedback for a store visit (aggregate root).</summary>
public sealed class CustomerFeedback : Entity
{
    public const int MinRating = 1;
    public const int MaxRating = 5;
    public const int MaxCommentLength = 2000;

    private CustomerFeedback()
    {
    }

    public Guid CustomerId { get; private set; }

    public Guid StoreId { get; private set; }

    public Store? Store { get; }

    public int Rating { get; private set; }

    public string? Comment { get; private set; }

    public FeedbackChannel Channel { get; private set; }

    public DateOnly? VisitDate { get; private set; }

    public FeedbackCategory Category { get; private set; }

    public CategorySource CategorySource { get; private set; }

    public Sentiment Sentiment { get; private set; }

    /// <summary>Sentiment score in the range [-1, 1].</summary>
    public decimal SentimentScore { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime? UpdatedAtUtc { get; private set; }

    public bool IsDeleted { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static CustomerFeedback Submit(
        Guid customerId,
        Guid storeId,
        int rating,
        string? comment,
        FeedbackChannel channel,
        DateOnly? visitDate,
        FeedbackCategory category,
        Sentiment sentiment,
        decimal sentimentScore,
        DateTime nowUtc)
    {
        if (customerId == Guid.Empty)
        {
            throw new DomainException("Customer is required.");
        }

        if (storeId == Guid.Empty)
        {
            throw new DomainException("Store is required.");
        }

        if (rating is < MinRating or > MaxRating)
        {
            throw new DomainException($"Rating must be between {MinRating} and {MaxRating}.");
        }

        if (comment?.Length > MaxCommentLength)
        {
            throw new DomainException($"Comment cannot exceed {MaxCommentLength} characters.");
        }

        if (visitDate.HasValue && visitDate.Value > DateOnly.FromDateTime(nowUtc).AddDays(1))
        {
            throw new DomainException("Visit date cannot be in the future.");
        }

        if (sentimentScore is < -1m or > 1m)
        {
            throw new DomainException("Sentiment score must be between -1 and 1.");
        }

        return new CustomerFeedback
        {
            CustomerId = customerId,
            StoreId = storeId,
            Rating = rating,
            Comment = string.IsNullOrWhiteSpace(comment) ? null : comment,
            Channel = channel,
            VisitDate = visitDate,
            Category = category,
            CategorySource = CategorySource.Automatic,
            Sentiment = sentiment,
            SentimentScore = decimal.Round(sentimentScore, 3),
            CreatedAtUtc = nowUtc,
        };
    }

    /// <summary>Manager override of the automatically assigned category.</summary>
    /// <returns>The previous category.</returns>
    public FeedbackCategory Recategorize(FeedbackCategory category, DateTime nowUtc)
    {
        if (!Enum.IsDefined(category))
        {
            throw new DomainException("Unknown category.");
        }

        var previous = Category;
        Category = category;
        CategorySource = CategorySource.Manual;
        UpdatedAtUtc = nowUtc;
        return previous;
    }

    public void SoftDelete(DateTime nowUtc)
    {
        IsDeleted = true;
        UpdatedAtUtc = nowUtc;
    }
}
