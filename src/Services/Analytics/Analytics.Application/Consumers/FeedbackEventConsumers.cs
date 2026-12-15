using Analytics.Application.Abstractions;
using Analytics.Application.Services;
using Analytics.Domain;
using BuildingBlocks.Common.Caching;
using BuildingBlocks.Common.Messaging;
using BuildingBlocks.Contracts;
using Microsoft.Extensions.Logging;

namespace Analytics.Application.Consumers;

/// <summary>Updates the pre-aggregated reporting tables when new feedback is submitted.</summary>
public sealed class FeedbackSubmittedConsumer : IIntegrationEventConsumer<FeedbackSubmittedEvent>
{
    private readonly IAnalyticsRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICacheService _cache;
    private readonly TimeProvider _clock;
    private readonly ILogger<FeedbackSubmittedConsumer> _logger;

    public FeedbackSubmittedConsumer(IAnalyticsRepository repository, IUnitOfWork unitOfWork, ICacheService cache, TimeProvider clock, ILogger<FeedbackSubmittedConsumer> logger)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
        _cache = cache;
        _clock = clock;
        _logger = logger;
    }

    public async Task HandleAsync(FeedbackSubmittedEvent integrationEvent, CancellationToken cancellationToken)
    {
        if (await _repository.IsProcessedAsync(integrationEvent.EventId, cancellationToken))
        {
            _logger.LogDebug("Event {EventId} already processed; skipping", integrationEvent.EventId);
            return;
        }

        var date = DateOnly.FromDateTime(integrationEvent.SubmittedAtUtc);

        var storeDay = await _repository.GetStoreDayAsync(integrationEvent.StoreId, date, cancellationToken);
        if (storeDay is null)
        {
            storeDay = DailyStoreSummary.Create(integrationEvent.StoreId, integrationEvent.StoreName, date);
            _repository.AddStoreDay(storeDay);
        }

        storeDay.Apply(integrationEvent.Rating, integrationEvent.Sentiment, integrationEvent.StoreName);

        var categoryDay = await _repository.GetCategoryDayAsync(integrationEvent.StoreId, date, integrationEvent.Category, cancellationToken);
        if (categoryDay is null)
        {
            categoryDay = DailyCategorySummary.Create(integrationEvent.StoreId, date, integrationEvent.Category);
            _repository.AddCategoryDay(categoryDay);
        }

        categoryDay.Apply(integrationEvent.Rating, integrationEvent.Sentiment);

        if (await _repository.GetSnapshotAsync(integrationEvent.FeedbackId, cancellationToken) is null)
        {
            _repository.AddSnapshot(FeedbackSnapshot.Create(
                integrationEvent.FeedbackId, integrationEvent.StoreId, integrationEvent.StoreName, integrationEvent.Rating, integrationEvent.Category,
                integrationEvent.Sentiment, integrationEvent.SentimentScore, integrationEvent.CommentExcerpt, integrationEvent.SubmittedAtUtc));
        }

        _repository.MarkProcessed(integrationEvent.EventId, nameof(FeedbackSubmittedEvent), _clock.GetUtcNow().UtcDateTime);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await _cache.InvalidateRegionAsync(AnalyticsCache.Region, cancellationToken);

        _logger.LogInformation("Aggregated feedback {FeedbackId} for store {StoreId} on {Date} ({Category}, {Sentiment})",
            integrationEvent.FeedbackId, integrationEvent.StoreId, date, integrationEvent.Category, integrationEvent.Sentiment);
    }
}

/// <summary>Moves a feedback entry between category aggregates when a manager re-categorizes it.</summary>
public sealed class FeedbackRecategorizedConsumer : IIntegrationEventConsumer<FeedbackRecategorizedEvent>
{
    private readonly IAnalyticsRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICacheService _cache;
    private readonly TimeProvider _clock;
    private readonly ILogger<FeedbackRecategorizedConsumer> _logger;

    public FeedbackRecategorizedConsumer(IAnalyticsRepository repository, IUnitOfWork unitOfWork, ICacheService cache, TimeProvider clock, ILogger<FeedbackRecategorizedConsumer> logger)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
        _cache = cache;
        _clock = clock;
        _logger = logger;
    }

    public async Task HandleAsync(FeedbackRecategorizedEvent integrationEvent, CancellationToken cancellationToken)
    {
        if (await _repository.IsProcessedAsync(integrationEvent.EventId, cancellationToken))
        {
            return;
        }

        var date = DateOnly.FromDateTime(integrationEvent.SubmittedAtUtc);
        var previous = await _repository.GetCategoryDayAsync(integrationEvent.StoreId, date, integrationEvent.PreviousCategory, cancellationToken);
        previous?.Remove(integrationEvent.Rating, integrationEvent.Sentiment);

        var next = await _repository.GetCategoryDayAsync(integrationEvent.StoreId, date, integrationEvent.NewCategory, cancellationToken);
        if (next is null)
        {
            next = DailyCategorySummary.Create(integrationEvent.StoreId, date, integrationEvent.NewCategory);
            _repository.AddCategoryDay(next);
        }

        next.Apply(integrationEvent.Rating, integrationEvent.Sentiment);

        var snapshot = await _repository.GetSnapshotAsync(integrationEvent.FeedbackId, cancellationToken);
        snapshot?.ChangeCategory(integrationEvent.NewCategory);

        _repository.MarkProcessed(integrationEvent.EventId, nameof(FeedbackRecategorizedEvent), _clock.GetUtcNow().UtcDateTime);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await _cache.InvalidateRegionAsync(AnalyticsCache.Region, cancellationToken);

        _logger.LogInformation("Moved feedback {FeedbackId} from {PreviousCategory} to {NewCategory}",
            integrationEvent.FeedbackId, integrationEvent.PreviousCategory, integrationEvent.NewCategory);
    }
}
