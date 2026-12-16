using BuildingBlocks.Common.Messaging;
using BuildingBlocks.Contracts;
using Feedback.Application.Categorization;
using Feedback.Application.Contracts;
using Feedback.Domain;
using Feedback.Infrastructure.Outbox;
using Feedback.Infrastructure.Persistence;
using Feedback.Infrastructure.Repositories;
using Feedback.Infrastructure.Seeding;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TestSupport;

namespace Feedback.UnitTests;

public class InfrastructureTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);

    private static FeedbackDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<FeedbackDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static async Task<(Store A, Store B)> SeedAsync(FeedbackDbContext db)
    {
        var a = Store.Create("A", "Alpha", "Pune");
        var b = Store.Create("B", "Beta", "Pune");
        db.Stores.AddRange(a, b);
        var customer = Guid.NewGuid();
        db.Feedback.AddRange(
            CustomerFeedback.Submit(customer, a.Id, 5, "great staff", FeedbackChannel.InStore, null, FeedbackCategory.StaffBehaviour, Sentiment.Positive, 0.9m, Now.AddDays(-3)),
            CustomerFeedback.Submit(customer, a.Id, 1, "dirty floor", FeedbackChannel.InStore, null, FeedbackCategory.Cleanliness, Sentiment.Negative, -0.9m, Now.AddDays(-2)),
            CustomerFeedback.Submit(Guid.NewGuid(), b.Id, 3, null, FeedbackChannel.Online, null, FeedbackCategory.Other, Sentiment.Neutral, 0m, Now.AddDays(-1)));
        await db.SaveChangesAsync();
        return (a, b);
    }

    [Fact]
    public async Task Search_filters_sorts_and_pages()
    {
        await using var db = CreateContext();
        var (a, _) = await SeedAsync(db);
        var repository = new FeedbackRepository(db);

        var byStore = await repository.SearchAsync(new FeedbackListQuery { StoreId = a.Id }, CancellationToken.None);
        var negative = await repository.SearchAsync(new FeedbackListQuery { Sentiment = Sentiment.Negative }, CancellationToken.None);
        var byRating = await repository.SearchAsync(new FeedbackListQuery { SortBy = "rating", SortDirection = "asc", PageSize = 2 }, CancellationToken.None);
        var search = await repository.SearchAsync(new FeedbackListQuery { Search = "floor", MinRating = 1, MaxRating = 2 }, CancellationToken.None);
        var dated = await repository.SearchAsync(new FeedbackListQuery { FromUtc = Now.AddDays(-2.5), ToUtc = Now, Category = FeedbackCategory.Cleanliness, SortDirection = "asc" }, CancellationToken.None);

        Assert.Equal(2, byStore.TotalCount);
        Assert.Equal("Alpha", byStore.Items[0].StoreName);
        Assert.Equal(1, Assert.Single(negative.Items).Rating);
        Assert.Equal(3, byRating.TotalCount);
        Assert.Equal(2, byRating.Items.Count);
        Assert.Equal(1, byRating.Items[0].Rating);
        Assert.Single(search.Items);
        Assert.Single(dated.Items);
    }

    [Fact]
    public async Task Customer_history_and_lookups_work()
    {
        await using var db = CreateContext();
        await SeedAsync(db);
        var customer = db.Feedback.First().CustomerId;
        var feedbackRepository = new FeedbackRepository(db);

        var mine = await feedbackRepository.GetByCustomerAsync(customer, 1, 10, CancellationToken.None);
        var stores = await new StoreRepository(db).GetActiveAsync(CancellationToken.None);
        var dto = await feedbackRepository.GetDtoByIdAsync(mine.Items[0].Id, CancellationToken.None);

        Assert.Equal(2, mine.TotalCount);
        Assert.True(mine.Items[0].CreatedAtUtc > mine.Items[1].CreatedAtUtc);
        Assert.Equal(["Alpha", "Beta"], stores.Select(s => s.Name));
        Assert.NotNull(dto);
    }

    [Fact]
    public async Task Soft_deleted_feedback_is_hidden()
    {
        await using var db = CreateContext();
        await SeedAsync(db);
        var entity = await db.Feedback.FirstAsync();
        entity.SoftDelete(Now);
        await db.SaveChangesAsync();

        var all = await new FeedbackRepository(db).SearchAsync(new FeedbackListQuery(), CancellationToken.None);

        Assert.Equal(2, all.TotalCount);
    }

    private static OutboxDispatcher Dispatcher(FeedbackDbContext db, IEventBus bus) =>
        new(db, bus, new FakeTimeProvider(), Options.Create(new OutboxOptions { BatchSize = 10, MaxAttempts = 2 }), NullLogger<OutboxDispatcher>.Instance);

    private static void Enqueue(FeedbackDbContext db, int count)
    {
        var outbox = new EfIntegrationEventOutbox(db, new HttpContextAccessor());
        for (var i = 0; i < count; i++)
        {
            outbox.Enqueue(
                new FeedbackRecategorizedEvent
                {
                    FeedbackId = Guid.NewGuid(), StoreId = Guid.NewGuid(), PreviousCategory = "Other", NewCategory = "Pricing",
                    Rating = 3, Sentiment = "Neutral", SubmittedAtUtc = Now, OccurredAtUtc = Now.AddSeconds(i),
                },
                EventRoutingKeys.FeedbackRecategorized);
        }

        db.SaveChanges();
    }

    [Fact]
    public async Task Outbox_publishes_pending_messages_in_order_and_marks_them_processed()
    {
        await using var db = CreateContext();
        Enqueue(db, 3);
        var published = new List<OutgoingMessage>();
        var bus = new Mock<IEventBus>();
        bus.Setup(b => b.PublishAsync(It.IsAny<OutgoingMessage>(), It.IsAny<CancellationToken>()))
            .Callback<OutgoingMessage, CancellationToken>((m, _) => published.Add(m))
            .Returns(Task.CompletedTask);

        var first = await Dispatcher(db, bus.Object).DispatchPendingAsync(CancellationToken.None);
        var again = await Dispatcher(db, bus.Object).DispatchPendingAsync(CancellationToken.None);

        Assert.Equal(new OutboxDispatchResult(3, false), first);
        Assert.Equal(new OutboxDispatchResult(0, false), again);
        Assert.All(db.OutboxMessages, m => Assert.NotNull(m.ProcessedAtUtc));
        Assert.Equal(db.OutboxMessages.OrderBy(m => m.OccurredAtUtc).Select(m => m.Id), published.Select(p => p.MessageId));
        Assert.Contains("\"newCategory\":\"Pricing\"", published[0].Payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Outbox_failure_records_attempt_and_stops_batch()
    {
        await using var db = CreateContext();
        Enqueue(db, 2);
        var bus = new Mock<IEventBus>();
        bus.Setup(b => b.PublishAsync(It.IsAny<OutgoingMessage>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("broker down"));
        var dispatcher = Dispatcher(db, bus.Object);

        Assert.Equal(new OutboxDispatchResult(0, true), await dispatcher.DispatchPendingAsync(CancellationToken.None));
        await dispatcher.DispatchPendingAsync(CancellationToken.None);
        Assert.Equal(new OutboxDispatchResult(0, true), await dispatcher.DispatchPendingAsync(CancellationToken.None));

        var first = db.OutboxMessages.OrderBy(m => m.OccurredAtUtc).First();
        Assert.Equal(2, first.Attempts);
        Assert.Equal("broker down", first.LastError);
        // Once the first message has used all its attempts it is skipped and the next one is tried.
        Assert.Equal(1, db.OutboxMessages.Count(m => m.Attempts == 1));
        Assert.Equal(0, await dispatcher.PurgeProcessedAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Seeder_creates_reference_data_and_sample_feedback_with_events()
    {
        await using var db = CreateContext();
        var rules = new CachedCategoryRuleProvider(new CategoryRuleRepository(db), TestCache.PassThrough());
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Seed:SampleFeedbackCount"] = "25" }).Build();
        var seeder = new FeedbackDataSeeder(
            db, new KeywordFeedbackCategorizer(rules), new LexiconSentimentAnalyzer(), new EfIntegrationEventOutbox(db, new HttpContextAccessor()),
            configuration, new FakeTimeProvider(), NullLogger<FeedbackDataSeeder>.Instance);

        await seeder.SeedAsync(CancellationToken.None);
        await seeder.SeedAsync(CancellationToken.None);

        Assert.Equal(FeedbackDataSeeder.DefaultStores.Count, db.Stores.Count());
        Assert.True(db.CategoryKeywordRules.Any());
        Assert.Equal(25, db.Feedback.Count());
        Assert.Equal(25, db.OutboxMessages.Count());
        Assert.Contains(db.Feedback, f => f.Category != FeedbackCategory.Other);
    }
}

public class OutboxBackoffTests
{
    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 4)]
    [InlineData(3, 16)]
    [InlineData(10, 60)]
    [InlineData(50, 60)]
    public void Delay_grows_exponentially_after_failures_and_is_capped(int failures, int expectedSeconds)
    {
        var service = new OutboxProcessorService(
            Mock.Of<Microsoft.Extensions.DependencyInjection.IServiceScopeFactory>(),
            Options.Create(new OutboxOptions { PollingIntervalSeconds = 2, MaxBackoffSeconds = 60 }),
            NullLogger<OutboxProcessorService>.Instance);

        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), service.NextDelay(failures));
    }
}

public class ValidatorTests
{
    private static readonly FakeTimeProvider Clock = new();
    private readonly Feedback.Application.Validators.SubmitFeedbackRequestValidator _submit = new(Clock);

    [Fact]
    public void Valid_submission_passes() =>
        Assert.True(_submit.Validate(new SubmitFeedbackRequest(Guid.NewGuid(), 4, "Nice", FeedbackChannel.InStore, DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime), null)).IsValid);

    [Fact]
    public void Low_rating_requires_meaningful_comment()
    {
        var result = _submit.Validate(new SubmitFeedbackRequest(Guid.NewGuid(), 2, "bad", FeedbackChannel.InStore, null, null));

        Assert.Contains(result.Errors, e => e.PropertyName == "Comment");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public void Rating_must_be_between_1_and_5(int rating) =>
        Assert.Contains(_submit.Validate(new SubmitFeedbackRequest(Guid.NewGuid(), rating, "long enough comment", FeedbackChannel.InStore, null, null)).Errors, e => e.PropertyName == "Rating");

    [Fact]
    public void Store_channel_and_dates_are_validated()
    {
        var today = DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime);
        var result = _submit.Validate(new SubmitFeedbackRequest(Guid.Empty, 4, "ok", (FeedbackChannel)42, today.AddDays(10), (FeedbackCategory)77));
        var old = _submit.Validate(new SubmitFeedbackRequest(Guid.NewGuid(), 4, "ok", FeedbackChannel.InStore, today.AddDays(-200), null));

        Assert.Contains(result.Errors, e => e.PropertyName == "StoreId");
        Assert.Contains(result.Errors, e => e.PropertyName == "Channel");
        Assert.Contains(result.Errors, e => e.PropertyName == "VisitDate");
        Assert.Contains(result.Errors, e => e.PropertyName == "CategoryHint");
        Assert.Contains(old.Errors, e => e.PropertyName == "VisitDate");
    }

    [Fact]
    public void Comment_with_control_characters_or_too_long_is_rejected()
    {
        Assert.False(_submit.Validate(new SubmitFeedbackRequest(Guid.NewGuid(), 4, "bad\u0000char", FeedbackChannel.InStore, null, null)).IsValid);
        Assert.False(_submit.Validate(new SubmitFeedbackRequest(Guid.NewGuid(), 4, new string('x', 2001), FeedbackChannel.InStore, null, null)).IsValid);
    }

    [Fact]
    public void List_query_rules()
    {
        var validator = new Feedback.Application.Validators.FeedbackListQueryValidator();

        Assert.True(validator.Validate(new FeedbackListQuery()).IsValid);
        var invalid = validator.Validate(new FeedbackListQuery
        {
            Page = 0, PageSize = 500, MinRating = 5, MaxRating = 2, FromUtc = DateTime.UtcNow, ToUtc = DateTime.UtcNow.AddDays(-1),
            Search = "<script>", SortBy = "name", SortDirection = "sideways",
        });

        Assert.Equal(7, invalid.Errors.Count);
    }

    [Fact]
    public void Recategorize_requires_known_category() =>
        Assert.False(new Feedback.Application.Validators.RecategorizeFeedbackRequestValidator().Validate(new RecategorizeFeedbackRequest((FeedbackCategory)50)).IsValid);
}
