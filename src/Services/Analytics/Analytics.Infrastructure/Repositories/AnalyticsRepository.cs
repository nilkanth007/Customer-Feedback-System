using Analytics.Application.Abstractions;
using Analytics.Application.Contracts;
using Analytics.Domain;
using Analytics.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Analytics.Infrastructure.Repositories;

internal sealed class AnalyticsRepository : IAnalyticsRepository
{
    private readonly AnalyticsDbContext _db;

    public AnalyticsRepository(AnalyticsDbContext db) => _db = db;

    public Task<bool> IsProcessedAsync(Guid eventId, CancellationToken cancellationToken) =>
        _db.ProcessedEvents.AsNoTracking().AnyAsync(e => e.EventId == eventId, cancellationToken);

    public void MarkProcessed(Guid eventId, string eventType, DateTime processedAtUtc) =>
        _db.ProcessedEvents.Add(new ProcessedEvent { EventId = eventId, EventType = eventType, ProcessedAtUtc = processedAtUtc });

    public Task<DailyStoreSummary?> GetStoreDayAsync(Guid storeId, DateOnly day, CancellationToken cancellationToken) =>
        _db.DailyStoreSummaries.FirstOrDefaultAsync(s => s.StoreId == storeId && s.Date == day, cancellationToken);

    public void AddStoreDay(DailyStoreSummary summary) => _db.DailyStoreSummaries.Add(summary);

    public Task<DailyCategorySummary?> GetCategoryDayAsync(Guid storeId, DateOnly day, string category, CancellationToken cancellationToken) =>
        _db.DailyCategorySummaries.FirstOrDefaultAsync(s => s.StoreId == storeId && s.Date == day && s.Category == category, cancellationToken);

    public void AddCategoryDay(DailyCategorySummary summary) => _db.DailyCategorySummaries.Add(summary);

    public Task<FeedbackSnapshot?> GetSnapshotAsync(Guid feedbackId, CancellationToken cancellationToken) =>
        _db.FeedbackSnapshots.FirstOrDefaultAsync(s => s.Id == feedbackId, cancellationToken);

    public void AddSnapshot(FeedbackSnapshot snapshot) => _db.FeedbackSnapshots.Add(snapshot);

    public async Task<IReadOnlyList<DailyStoreSummary>> GetStoreDaysAsync(DateOnly fromDay, DateOnly toDay, Guid? storeId, CancellationToken cancellationToken)
    {
        var query = _db.DailyStoreSummaries.AsNoTracking().Where(s => s.Date >= fromDay && s.Date <= toDay);
        if (storeId.HasValue)
        {
            query = query.Where(s => s.StoreId == storeId);
        }

        return await query.ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CategoryAggregate>> GetCategoryTotalsAsync(DateOnly fromDay, DateOnly toDay, Guid? storeId, CancellationToken cancellationToken)
    {
        var query = _db.DailyCategorySummaries.AsNoTracking().Where(s => s.Date >= fromDay && s.Date <= toDay);
        if (storeId.HasValue)
        {
            query = query.Where(s => s.StoreId == storeId);
        }

        // Aggregated in SQL Server (GROUP BY) - only one row per category is transferred.
        return await query
            .GroupBy(s => s.Category)
            .Select(g => new CategoryAggregate(g.Key, g.Sum(s => s.Count), g.Sum(s => s.RatingSum), g.Sum(s => s.NegativeCount)))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RecentFeedbackDto>> GetRecentNegativeAsync(int take, Guid? storeId, CancellationToken cancellationToken)
    {
        var query = _db.FeedbackSnapshots.AsNoTracking().Where(s => s.Sentiment == SentimentKind.Negative);
        if (storeId.HasValue)
        {
            query = query.Where(s => s.StoreId == storeId);
        }

        return await query
            .OrderByDescending(s => s.SubmittedAtUtc)
            .Take(take)
            .Select(s => new RecentFeedbackDto(s.Id, s.StoreId, s.StoreName, s.Rating, s.Category, s.Sentiment, s.CommentExcerpt, s.SubmittedAtUtc))
            .ToListAsync(cancellationToken);
    }
}

internal sealed class UnitOfWork : IUnitOfWork
{
    private readonly AnalyticsDbContext _db;

    public UnitOfWork(AnalyticsDbContext db) => _db = db;

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
