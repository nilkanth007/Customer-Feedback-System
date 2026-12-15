using System.Security.Cryptography;
using BuildingBlocks.Contracts;
using Feedback.Application.Abstractions;
using Feedback.Application.Categorization;
using Feedback.Domain;
using Feedback.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Feedback.Infrastructure.Seeding;

/// <summary>
/// Seeds reference data (stores, categorization keyword rules) and, optionally, realistic demo
/// feedback so the manager dashboard has something to show on a fresh local environment.
/// Demo feedback goes through the real categorizer, sentiment analyzer and outbox.
/// </summary>
public sealed class FeedbackDataSeeder
{
    public static readonly IReadOnlyList<Store> DefaultStores =
    [
        Store.Create("STR-001", "Downtown Market", "Pune", Guid.Parse("11111111-0000-0000-0000-000000000001")),
        Store.Create("STR-002", "Riverside Superstore", "Mumbai", Guid.Parse("11111111-0000-0000-0000-000000000002")),
        Store.Create("STR-003", "Airport Express", "Bengaluru", Guid.Parse("11111111-0000-0000-0000-000000000003")),
        Store.Create("STR-004", "Lakeside Mall Outlet", "Hyderabad", Guid.Parse("11111111-0000-0000-0000-000000000004")),
        Store.Create("STR-005", "Hillview Neighbourhood Store", "Nagpur", Guid.Parse("11111111-0000-0000-0000-000000000005")),
    ];

    private static readonly Dictionary<FeedbackCategory, (string Keyword, int Weight)[]> DefaultRules = new()
    {
        [FeedbackCategory.ProductQuality] = [("quality", 3), ("fresh", 2), ("stale", 3), ("rotten", 3), ("expired", 3), ("damaged", 2), ("broken", 2), ("taste", 2), ("defective", 3)],
        [FeedbackCategory.StaffBehaviour] = [("staff", 3), ("rude", 3), ("friendly", 2), ("helpful", 2), ("cashier", 2), ("employee", 2), ("polite", 2), ("attitude", 3), ("service", 1)],
        [FeedbackCategory.Cleanliness] = [("clean", 3), ("dirty", 3), ("messy", 2), ("smell", 2), ("hygiene", 3), ("washroom", 3), ("floor", 1), ("tidy", 2), ("filthy", 3)],
        [FeedbackCategory.Pricing] = [("price", 3), ("expensive", 3), ("cheap", 2), ("discount", 2), ("offer", 1), ("overpriced", 3), ("costly", 3), ("value for money", 3), ("affordable", 2)],
        [FeedbackCategory.CheckoutWaitTime] = [("queue", 3), ("wait", 3), ("waiting", 3), ("checkout", 3), ("billing", 3), ("counter", 2), ("line", 1), ("slow", 2), ("long time", 3)],
        [FeedbackCategory.ProductAvailability] = [("stock", 3), ("out of stock", 4), ("unavailable", 3), ("available", 2), ("missing", 2), ("shelf", 2), ("variety", 2), ("couldn't find", 3), ("find", 1)],
    };

    private static readonly (int Rating, string Comment)[] SampleComments =
    [
        (5, "Staff were very friendly and helpful, great experience!"),
        (5, "Store was spotless and clean, loved shopping here."),
        (4, "Good quality fresh vegetables, will come again."),
        (4, "Prices are reasonable and there was a nice discount on snacks."),
        (4, "Quick checkout today, billing counter was efficient."),
        (3, "Average visit, nothing special."),
        (3, "Some items were missing from the shelf but staff helped me find alternatives."),
        (3, "Prices are a bit expensive compared to other stores."),
        (2, "Had to wait in a long queue at checkout for 20 minutes."),
        (2, "The milk I bought was expired, quality check needed."),
        (2, "Washroom was dirty and the floor near the dairy section was messy."),
        (1, "Cashier was extremely rude and unhelpful when I asked a question."),
        (1, "My favourite products are always out of stock, very disappointing."),
        (1, "Overpriced and poor quality, the bread was stale."),
        (5, "Excellent service, the employee went out of the way to help."),
        (4, "Great variety and everything was available."),
        (2, "Billing was slow and only one counter was open."),
        (5, string.Empty),
        (4, string.Empty),
        (3, string.Empty),
    ];

    private readonly FeedbackDbContext _db;
    private readonly IFeedbackCategorizer _categorizer;
    private readonly ISentimentAnalyzer _sentimentAnalyzer;
    private readonly IIntegrationEventOutbox _outbox;
    private readonly IConfiguration _configuration;
    private readonly TimeProvider _clock;
    private readonly ILogger<FeedbackDataSeeder> _logger;

    public FeedbackDataSeeder(
        FeedbackDbContext db,
        IFeedbackCategorizer categorizer,
        ISentimentAnalyzer sentimentAnalyzer,
        IIntegrationEventOutbox outbox,
        IConfiguration configuration,
        TimeProvider clock,
        ILogger<FeedbackDataSeeder> logger)
    {
        _db = db;
        _categorizer = categorizer;
        _sentimentAnalyzer = sentimentAnalyzer;
        _outbox = outbox;
        _configuration = configuration;
        _clock = clock;
        _logger = logger;
    }

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        if (!await _db.Stores.AnyAsync(cancellationToken))
        {
            _db.Stores.AddRange(DefaultStores.Select(s => Store.Create(s.Code, s.Name, s.City, s.Id)));
            await _db.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Seeded {Count} stores", DefaultStores.Count);
        }

        if (!await _db.CategoryKeywordRules.AnyAsync(cancellationToken))
        {
            var rules = DefaultRules.SelectMany(r => r.Value.Select(k => CategoryKeywordRule.Create(r.Key, k.Keyword, k.Weight))).ToList();
            _db.CategoryKeywordRules.AddRange(rules);
            await _db.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Seeded {Count} categorization keyword rules", rules.Count);
        }

        var sampleCount = _configuration.GetValue("Seed:SampleFeedbackCount", 0);
        if (sampleCount > 0 && !await _db.Feedback.IgnoreQueryFilters().AnyAsync(cancellationToken))
        {
            await SeedSampleFeedbackAsync(sampleCount, cancellationToken);
        }
    }

    private async Task SeedSampleFeedbackAsync(int count, CancellationToken cancellationToken)
    {
        var stores = await _db.Stores.AsNoTracking().ToListAsync(cancellationToken);
        var customers = Enumerable.Range(0, 25).Select(_ => Guid.NewGuid()).ToArray();
        var now = _clock.GetUtcNow().UtcDateTime;

        for (var i = 0; i < count; i++)
        {
            var store = stores[RandomNumberGenerator.GetInt32(stores.Count)];
            var (rating, comment) = SampleComments[RandomNumberGenerator.GetInt32(SampleComments.Length)];
            var createdAt = now.AddDays(-RandomNumberGenerator.GetInt32(0, 60)).AddMinutes(-RandomNumberGenerator.GetInt32(0, 1440));
            var text = string.IsNullOrEmpty(comment) ? null : comment;

            var category = (await _categorizer.CategorizeAsync(text, cancellationToken)).Category;
            var sentiment = _sentimentAnalyzer.Analyze(rating, text);
            var channel = (FeedbackChannel)RandomNumberGenerator.GetInt32(0, 4);
            var feedback = CustomerFeedback.Submit(
                customers[RandomNumberGenerator.GetInt32(customers.Length)], store.Id, rating, text, channel,
                DateOnly.FromDateTime(createdAt), category, sentiment.Sentiment, sentiment.Score, createdAt);

            _db.Feedback.Add(feedback);
            _outbox.Enqueue(
                new FeedbackSubmittedEvent
                {
                    FeedbackId = feedback.Id,
                    StoreId = store.Id,
                    StoreName = store.Name,
                    Rating = rating,
                    Category = category.ToString(),
                    Sentiment = sentiment.Sentiment.ToString(),
                    SentimentScore = sentiment.Score,
                    CommentExcerpt = text,
                    SubmittedAtUtc = createdAt,
                    OccurredAtUtc = createdAt,
                },
                EventRoutingKeys.FeedbackSubmitted);
        }

        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Seeded {Count} sample feedback entries", count);
    }
}
