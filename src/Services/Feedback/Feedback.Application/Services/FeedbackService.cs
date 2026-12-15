using BuildingBlocks.Common.Exceptions;
using BuildingBlocks.Common.Pagination;
using BuildingBlocks.Common.Sanitization;
using BuildingBlocks.Common.Security;
using BuildingBlocks.Contracts;
using Feedback.Application.Abstractions;
using Feedback.Application.Categorization;
using Feedback.Application.Contracts;
using Feedback.Domain;
using Microsoft.Extensions.Logging;

namespace Feedback.Application.Services;

public interface IFeedbackService
{
    Task<FeedbackDto> SubmitAsync(SubmitFeedbackRequest request, CancellationToken cancellationToken);

    Task<FeedbackDto> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<PagedResult<FeedbackDto>> SearchAsync(FeedbackListQuery query, CancellationToken cancellationToken);

    Task<PagedResult<FeedbackDto>> GetMineAsync(int page, int pageSize, CancellationToken cancellationToken);

    Task<FeedbackDto> RecategorizeAsync(Guid id, RecategorizeFeedbackRequest request, CancellationToken cancellationToken);
}

/// <summary>Feedback submission, retrieval and manager re-categorization.</summary>
public sealed class FeedbackService : IFeedbackService
{
    private const int ExcerptLength = 200;

    private readonly IFeedbackRepository _feedback;
    private readonly IStoreRepository _stores;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IIntegrationEventOutbox _outbox;
    private readonly IFeedbackCategorizer _categorizer;
    private readonly ISentimentAnalyzer _sentimentAnalyzer;
    private readonly IInputSanitizer _sanitizer;
    private readonly ICurrentUser _currentUser;
    private readonly TimeProvider _clock;
    private readonly ILogger<FeedbackService> _logger;

    public FeedbackService(
        IFeedbackRepository feedback,
        IStoreRepository stores,
        IUnitOfWork unitOfWork,
        IIntegrationEventOutbox outbox,
        IFeedbackCategorizer categorizer,
        ISentimentAnalyzer sentimentAnalyzer,
        IInputSanitizer sanitizer,
        ICurrentUser currentUser,
        TimeProvider clock,
        ILogger<FeedbackService> logger)
    {
        _feedback = feedback;
        _stores = stores;
        _unitOfWork = unitOfWork;
        _outbox = outbox;
        _categorizer = categorizer;
        _sentimentAnalyzer = sentimentAnalyzer;
        _sanitizer = sanitizer;
        _currentUser = currentUser;
        _clock = clock;
        _logger = logger;
    }

    public async Task<FeedbackDto> SubmitAsync(SubmitFeedbackRequest request, CancellationToken cancellationToken)
    {
        var customerId = _currentUser.RequireUserId();
        var store = await _stores.GetByIdAsync(request.StoreId, cancellationToken);
        if (store is not { IsActive: true })
        {
            throw new RequestValidationException(nameof(request.StoreId), "The selected store does not exist or is inactive.");
        }

        var comment = _sanitizer.Sanitize(request.Comment);
        var categorization = await _categorizer.CategorizeAsync(comment, cancellationToken);
        var category = request.CategoryHint is { } hint && hint != FeedbackCategory.Other ? hint : categorization.Category;
        var sentiment = _sentimentAnalyzer.Analyze(request.Rating, comment);
        var now = _clock.GetUtcNow().UtcDateTime;

        var feedback = CustomerFeedback.Submit(
            customerId, store.Id, request.Rating, comment, request.Channel, request.VisitDate, category, sentiment.Sentiment, sentiment.Score, now);

        await _feedback.AddAsync(feedback, cancellationToken);
        _outbox.Enqueue(CreateSubmittedEvent(feedback, store), EventRoutingKeys.FeedbackSubmitted);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Feedback {FeedbackId} submitted for store {StoreId}: rating {Rating}, category {Category} (confidence {Confidence}), sentiment {Sentiment}",
            feedback.Id, store.Id, feedback.Rating, feedback.Category, categorization.Confidence, feedback.Sentiment);

        return ToDto(feedback, store.Name);
    }

    public async Task<FeedbackDto> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var dto = await _feedback.GetDtoByIdAsync(id, cancellationToken);

        // Customers may only see their own feedback; return 404 rather than 403 to avoid leaking existence.
        if (dto is null || (!IsManager() && dto.CustomerId != _currentUser.RequireUserId()))
        {
            throw new NotFoundException("Feedback", id);
        }

        return dto;
    }

    public Task<PagedResult<FeedbackDto>> SearchAsync(FeedbackListQuery query, CancellationToken cancellationToken) =>
        _feedback.SearchAsync(query, cancellationToken);

    public Task<PagedResult<FeedbackDto>> GetMineAsync(int page, int pageSize, CancellationToken cancellationToken) =>
        _feedback.GetByCustomerAsync(
            _currentUser.RequireUserId(), Math.Max(page, 1), Math.Clamp(pageSize, 1, PageRequest.MaxPageSize), cancellationToken);

    public async Task<FeedbackDto> RecategorizeAsync(Guid id, RecategorizeFeedbackRequest request, CancellationToken cancellationToken)
    {
        var feedback = await _feedback.GetByIdAsync(id, cancellationToken) ?? throw new NotFoundException("Feedback", id);
        var previous = feedback.Recategorize(request.Category, _clock.GetUtcNow().UtcDateTime);

        if (previous != request.Category)
        {
            _outbox.Enqueue(
                new FeedbackRecategorizedEvent
                {
                    FeedbackId = feedback.Id,
                    StoreId = feedback.StoreId,
                    PreviousCategory = previous.ToString(),
                    NewCategory = request.Category.ToString(),
                    Rating = feedback.Rating,
                    Sentiment = feedback.Sentiment.ToString(),
                    SubmittedAtUtc = feedback.CreatedAtUtc,
                },
                EventRoutingKeys.FeedbackRecategorized);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Feedback {FeedbackId} recategorized from {PreviousCategory} to {NewCategory} by {UserId}",
            feedback.Id, previous, request.Category, _currentUser.UserId);

        return await _feedback.GetDtoByIdAsync(id, cancellationToken) ?? throw new NotFoundException("Feedback", id);
    }

    private bool IsManager() => _currentUser.IsInRole(Roles.StoreManager) || _currentUser.IsInRole(Roles.Admin);

    private static FeedbackSubmittedEvent CreateSubmittedEvent(CustomerFeedback feedback, Store store) => new()
    {
        FeedbackId = feedback.Id,
        StoreId = store.Id,
        StoreName = store.Name,
        Rating = feedback.Rating,
        Category = feedback.Category.ToString(),
        Sentiment = feedback.Sentiment.ToString(),
        SentimentScore = feedback.SentimentScore,
        CommentExcerpt = feedback.Comment is { Length: > ExcerptLength } c ? string.Concat(c.AsSpan(0, ExcerptLength), "...") : feedback.Comment,
        SubmittedAtUtc = feedback.CreatedAtUtc,
    };

    internal static FeedbackDto ToDto(CustomerFeedback f, string storeName) => new(
        f.Id, f.CustomerId, f.StoreId, storeName, f.Rating, f.Comment, f.Channel, f.VisitDate, f.Category, f.CategorySource,
        f.Sentiment, f.SentimentScore, f.CreatedAtUtc, f.UpdatedAtUtc);
}
