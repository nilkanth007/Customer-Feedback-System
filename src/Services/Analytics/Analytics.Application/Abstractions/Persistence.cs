using Analytics.Application.Contracts;
using Analytics.Domain;

namespace Analytics.Application.Abstractions;

public sealed record CategoryAggregate(string Category, int Count, int RatingSum, int NegativeCount);

public interface IAnalyticsRepository
{
    Task<bool> IsProcessedAsync(Guid eventId, CancellationToken cancellationToken);

    void MarkProcessed(Guid eventId, string eventType, DateTime processedAtUtc);

    Task<DailyStoreSummary?> GetStoreDayAsync(Guid storeId, DateOnly day, CancellationToken cancellationToken);

    void AddStoreDay(DailyStoreSummary summary);

    Task<DailyCategorySummary?> GetCategoryDayAsync(Guid storeId, DateOnly day, string category, CancellationToken cancellationToken);

    void AddCategoryDay(DailyCategorySummary summary);

    Task<FeedbackSnapshot?> GetSnapshotAsync(Guid feedbackId, CancellationToken cancellationToken);

    void AddSnapshot(FeedbackSnapshot snapshot);

    Task<IReadOnlyList<DailyStoreSummary>> GetStoreDaysAsync(DateOnly fromDay, DateOnly toDay, Guid? storeId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CategoryAggregate>> GetCategoryTotalsAsync(DateOnly fromDay, DateOnly toDay, Guid? storeId, CancellationToken cancellationToken);

    Task<IReadOnlyList<RecentFeedbackDto>> GetRecentNegativeAsync(int take, Guid? storeId, CancellationToken cancellationToken);
}

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}
