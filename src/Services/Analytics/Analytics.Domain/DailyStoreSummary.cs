using BuildingBlocks.Domain;

namespace Analytics.Domain;

/// <summary>
/// Pre-aggregated feedback statistics for one store on one (UTC) day. Dashboard queries read
/// these small rows instead of scanning raw feedback.
/// </summary>
public sealed class DailyStoreSummary : Entity
{
    private DailyStoreSummary()
    {
    }

    public Guid StoreId { get; private set; }

    public string StoreName { get; private set; } = string.Empty;

    public DateOnly Date { get; private set; }

    public int TotalCount { get; private set; }

    public int RatingSum { get; private set; }

    public int Rating1Count { get; private set; }

    public int Rating2Count { get; private set; }

    public int Rating3Count { get; private set; }

    public int Rating4Count { get; private set; }

    public int Rating5Count { get; private set; }

    public int PositiveCount { get; private set; }

    public int NeutralCount { get; private set; }

    public int NegativeCount { get; private set; }

    public static DailyStoreSummary Create(Guid storeId, string storeName, DateOnly date) =>
        storeId == Guid.Empty
            ? throw new DomainException("Store id is required.")
            : new DailyStoreSummary { StoreId = storeId, StoreName = storeName, Date = date };

    public void Apply(int rating, string sentiment, string storeName)
    {
        if (rating is < 1 or > 5)
        {
            throw new DomainException("Rating must be between 1 and 5.");
        }

        TotalCount++;
        RatingSum += rating;
        StoreName = string.IsNullOrWhiteSpace(storeName) ? StoreName : storeName;

        switch (rating)
        {
            case 1: Rating1Count++; break;
            case 2: Rating2Count++; break;
            case 3: Rating3Count++; break;
            case 4: Rating4Count++; break;
            default: Rating5Count++; break;
        }

        switch (sentiment)
        {
            case SentimentKind.Positive: PositiveCount++; break;
            case SentimentKind.Negative: NegativeCount++; break;
            default: NeutralCount++; break;
        }
    }
}
