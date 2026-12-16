using BuildingBlocks.Common.Pagination;
using BuildingBlocks.Contracts;
using Feedback.Application.Contracts;
using Feedback.Domain;

namespace Feedback.Application.Abstractions;

public interface IFeedbackRepository
{
    Task AddAsync(CustomerFeedback feedback, CancellationToken cancellationToken);

    Task<CustomerFeedback?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<FeedbackDto?> GetDtoByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<PagedResult<FeedbackDto>> SearchAsync(FeedbackListQuery query, CancellationToken cancellationToken);

    Task<PagedResult<FeedbackDto>> GetByCustomerAsync(Guid customerId, int page, int pageSize, CancellationToken cancellationToken);
}

public interface IStoreRepository
{
    Task<Store?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<StoreDto>> GetActiveAsync(CancellationToken cancellationToken);
}

public sealed record KeywordRule(FeedbackCategory Category, string Keyword, int Weight);

public interface ICategoryRuleRepository
{
    Task<IReadOnlyList<KeywordRule>> GetActiveRulesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Transactional outbox: events are stored in the same database transaction as the business
/// change and published to the message queue afterwards, so no event is lost or published for a rolled-back change.
/// </summary>
public interface IIntegrationEventOutbox
{
    void Enqueue<TEvent>(TEvent integrationEvent, string routingKey)
        where TEvent : IntegrationEvent;
}

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}
