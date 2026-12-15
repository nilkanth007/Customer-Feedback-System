using System.Text.Json;
using BuildingBlocks.Common.Http;
using BuildingBlocks.Common.Messaging;
using BuildingBlocks.Contracts;
using Feedback.Application.Abstractions;
using Feedback.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;

namespace Feedback.Infrastructure.Outbox;

/// <summary>Adds events to the outbox table of the current <see cref="FeedbackDbContext"/> unit of work.</summary>
internal sealed class EfIntegrationEventOutbox : IIntegrationEventOutbox
{
    private readonly FeedbackDbContext _db;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public EfIntegrationEventOutbox(FeedbackDbContext db, IHttpContextAccessor httpContextAccessor)
    {
        _db = db;
        _httpContextAccessor = httpContextAccessor;
    }

    public void Enqueue<TEvent>(TEvent integrationEvent, string routingKey)
        where TEvent : IntegrationEvent
    {
        var httpContext = _httpContextAccessor.HttpContext;
        _db.OutboxMessages.Add(new OutboxMessage
        {
            Id = integrationEvent.EventId,
            RoutingKey = routingKey,
            Payload = JsonSerializer.Serialize(integrationEvent, MessagingJson.Options),
            CorrelationId = httpContext is null ? null : CorrelationIdMiddleware.GetCorrelationId(httpContext),
            OccurredAtUtc = integrationEvent.OccurredAtUtc,
        });
    }
}
