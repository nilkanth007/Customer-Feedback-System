using BuildingBlocks.Domain;

namespace Analytics.Domain;

/// <summary>Pre-aggregated feedback counts per store, day and category.</summary>
public sealed class DailyCategorySummary : Entity
{
    private DailyCategorySummary()
    {
    }

    public Guid StoreId { get; private set; }

    public DateOnly Date { get; private set; }

    public string Category { get; private set; } = string.Empty;

    public int Count { get; private set; }

    public int RatingSum { get; private set; }

    public int NegativeCount { get; private set; }

    public static DailyCategorySummary Create(Guid storeId, DateOnly date, string category) =>
        string.IsNullOrWhiteSpace(category)
            ? throw new DomainException("Category is required.")
            : new DailyCategorySummary { StoreId = storeId, Date = date, Category = category };

    public void Apply(int rating, string sentiment)
    {
        Count++;
        RatingSum += rating;
        if (sentiment == SentimentKind.Negative)
        {
            NegativeCount++;
        }
    }

    /// <summary>Reverses <see cref="Apply"/> (used when feedback is re-categorized).</summary>
    public void Remove(int rating, string sentiment)
    {
        if (Count == 0)
        {
            return;
        }

        Count--;
        RatingSum = Math.Max(0, RatingSum - rating);
        if (sentiment == SentimentKind.Negative && NegativeCount > 0)
        {
            NegativeCount--;
        }
    }
}
