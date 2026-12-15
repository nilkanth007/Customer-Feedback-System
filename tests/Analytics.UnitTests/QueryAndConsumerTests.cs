using Analytics.Application.Consumers;
using Analytics.Application.Contracts;
using Analytics.Application.Services;
using Analytics.Application.Validators;
using Analytics.Domain;
using Analytics.Infrastructure.Persistence;
using Analytics.Infrastructure.Repositories;
using BuildingBlocks.Common.Caching;
using BuildingBlocks.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TestSupport;

namespace Analytics.UnitTests;

public class QueryAndConsumerTests
{
    private static readonly Guid Store = Guid.NewGuid();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero));

    private static AnalyticsDbContext CreateContext(string name) =>
        new(new DbContextOptionsBuilder<AnalyticsDbContext>().UseInMemoryDatabase(name).Options);

    private static FeedbackSubmittedEvent Submitted(int rating, string sentiment, string category, DateTime at) => new()
    {
        FeedbackId = Guid.NewGuid(),
        StoreId = Store,
        StoreName = "Alpha",
        Rating = rating,
        Category = category,
        Sentiment = sentiment,
        SentimentScore = rating >= 4 ? 0.5m : -0.5m,
        CommentExcerpt = "text",
        SubmittedAtUtc = at,
    };

    private async Task HandleAsync(string db, FeedbackSubmittedEvent evt, ICacheService? cache = null)
    {
        await using var context = CreateContext(db);
        var repository = new AnalyticsRepository(context);
        var consumer = new FeedbackSubmittedConsumer(repository, new UnitOfWork(context), cache ?? TestCache.Create(), _clock, NullLogger<FeedbackSubmittedConsumer>.Instance);
        await consumer.HandleAsync(evt, CancellationToken.None);
    }

    [Fact]
    public async Task Submitted_events_update_aggregates_idempotently()
    {
        var db = Guid.NewGuid().ToString();
        var at = new DateTime(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc);
        var first = Submitted(5, SentimentKind.Positive, "StaffBehaviour", at);

        await HandleAsync(db, first);
        await HandleAsync(db, first);
        await HandleAsync(db, Submitted(1, SentimentKind.Negative, "StaffBehaviour", at.AddHours(2)));

        await using var context = CreateContext(db);
        var day = await context.DailyStoreSummaries.SingleAsync();
        var category = await context.DailyCategorySummaries.SingleAsync();
        Assert.Equal(2, day.TotalCount);
        Assert.Equal(6, day.RatingSum);
        Assert.Equal(2, category.Count);
        Assert.Equal(1, category.NegativeCount);
        Assert.Equal(2, await context.FeedbackSnapshots.CountAsync());
        Assert.Equal(2, await context.ProcessedEvents.CountAsync());
    }

    [Fact]
    public async Task Recategorized_event_moves_counts_between_categories()
    {
        var db = Guid.NewGuid().ToString();
        var at = new DateTime(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc);
        var submitted = Submitted(2, SentimentKind.Negative, "Other", at);
        await HandleAsync(db, submitted);
        var recategorized = new FeedbackRecategorizedEvent
        {
            FeedbackId = submitted.FeedbackId, StoreId = Store, PreviousCategory = "Other", NewCategory = "Cleanliness",
            Rating = 2, Sentiment = SentimentKind.Negative, SubmittedAtUtc = at,
        };

        for (var i = 0; i < 2; i++)
        {
            await using var context = CreateContext(db);
            var consumer = new FeedbackRecategorizedConsumer(
                new AnalyticsRepository(context), new UnitOfWork(context), TestCache.Create(), _clock, NullLogger<FeedbackRecategorizedConsumer>.Instance);
            await consumer.HandleAsync(recategorized, CancellationToken.None);
        }

        await using var verify = CreateContext(db);
        Assert.Equal(0, (await verify.DailyCategorySummaries.SingleAsync(c => c.Category == "Other")).Count);
        Assert.Equal(1, (await verify.DailyCategorySummaries.SingleAsync(c => c.Category == "Cleanliness")).NegativeCount);
        Assert.Equal("Cleanliness", (await verify.FeedbackSnapshots.SingleAsync()).Category);
    }

    [Fact]
    public async Task Dashboard_reflects_processed_events_and_cache_is_invalidated_by_new_events()
    {
        var db = Guid.NewGuid().ToString();
        var cache = TestCache.Create();
        var today = _clock.GetUtcNow().UtcDateTime;
        await HandleAsync(db, Submitted(5, SentimentKind.Positive, "Pricing", today.AddDays(-1)), cache);
        await HandleAsync(db, Submitted(1, SentimentKind.Negative, "Pricing", today.AddDays(-35)), cache);

        DashboardDto first;
        await using (var context = CreateContext(db))
        {
            first = await new AnalyticsQueryService(new AnalyticsRepository(context), cache, _clock)
                .GetDashboardAsync(new TrendFilter(), CancellationToken.None);
        }

        await HandleAsync(db, Submitted(2, SentimentKind.Negative, "Cleanliness", today), cache);

        await using var after = CreateContext(db);
        var second = await new AnalyticsQueryService(new AnalyticsRepository(after), cache, _clock).GetDashboardAsync(new TrendFilter(), CancellationToken.None);

        Assert.Equal(1, first.Summary.Current.TotalFeedback);
        Assert.Equal(1, first.Summary.Previous.TotalFeedback);
        Assert.Equal(30, first.Trend.Count);
        Assert.Equal(2, second.Summary.Current.TotalFeedback);
        Assert.Equal(2, second.Categories.Count);
        Assert.Single(second.Stores);
        Assert.Equal(2, second.RecentNegative.Count);
        Assert.Equal(2, second.RecentNegative[0].Rating);
    }

    [Fact]
    public async Task Individual_queries_use_repository_and_store_filter()
    {
        var db = Guid.NewGuid().ToString();
        var today = _clock.GetUtcNow().UtcDateTime;
        await HandleAsync(db, Submitted(4, SentimentKind.Positive, "Pricing", today));
        await using var context = CreateContext(db);
        var service = new AnalyticsQueryService(new AnalyticsRepository(context), TestCache.PassThrough(), _clock);
        var filter = new AnalyticsFilter { StoreId = Store };

        Assert.Equal(1, (await service.GetSummaryAsync(filter, CancellationToken.None)).Current.TotalFeedback);
        Assert.Equal(5, (await service.GetTrendAsync(new TrendFilter { Granularity = TrendGranularity.Weekly }, CancellationToken.None)).Count);
        Assert.Single(await service.GetCategoryBreakdownAsync(filter, CancellationToken.None));
        Assert.Single(await service.GetStorePerformanceAsync(filter, CancellationToken.None));
        Assert.Empty(await service.GetRecentNegativeAsync(500, Store, CancellationToken.None));
        Assert.Equal(0, (await service.GetSummaryAsync(new AnalyticsFilter { StoreId = Guid.NewGuid() }, CancellationToken.None)).Current.TotalFeedback);
    }

    [Fact]
    public void Default_period_is_last_30_days_and_previous_period_is_adjacent()
    {
        var service = new AnalyticsQueryService(Mock.Of<Analytics.Application.Abstractions.IAnalyticsRepository>(), TestCache.PassThrough(), _clock);

        var period = service.ResolvePeriod(new AnalyticsFilter());
        var previous = AnalyticsQueryService.PreviousPeriod(period);

        Assert.Equal(new DateOnly(2026, 11, 16), period.From);
        Assert.Equal(new DateOnly(2026, 12, 15), period.To);
        Assert.Equal(30, period.Days);
        Assert.Equal(new DateOnly(2026, 11, 15), previous.To);
        Assert.Equal(30, previous.Days);
    }

    [Fact]
    public void Filter_validation()
    {
        var validator = new TrendFilterValidator();

        Assert.True(validator.Validate(new TrendFilter()).IsValid);
        Assert.False(validator.Validate(new TrendFilter { From = new DateOnly(2026, 12, 10), To = new DateOnly(2026, 12, 1) }).IsValid);
        Assert.False(validator.Validate(new TrendFilter { From = new DateOnly(2024, 1, 1), To = new DateOnly(2026, 1, 1) }).IsValid);
        Assert.False(validator.Validate(new TrendFilter { StoreId = Guid.Empty }).IsValid);
        Assert.False(validator.Validate(new TrendFilter { Granularity = (TrendGranularity)9 }).IsValid);
    }
}
