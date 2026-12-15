namespace BuildingBlocks.Common.Messaging;

/// <summary>A serialized message ready to be published to the broker.</summary>
/// <param name="MessageId">Unique id, used by consumers for idempotency.</param>
/// <param name="RoutingKey">Topic routing key, e.g. <c>feedback.submitted</c>.</param>
/// <param name="Payload">JSON payload.</param>
/// <param name="CorrelationId">Optional correlation id propagated for tracing.</param>
public sealed record OutgoingMessage(Guid MessageId, string RoutingKey, string Payload, string? CorrelationId = null);

/// <summary>Publishes integration events to the message broker.</summary>
public interface IEventBus
{
    Task PublishAsync(OutgoingMessage message, CancellationToken cancellationToken);
}

/// <summary>Handles an integration event delivered by the broker.</summary>
public interface IIntegrationEventConsumer<in TEvent>
{
    Task HandleAsync(TEvent integrationEvent, CancellationToken cancellationToken);
}

/// <summary>JSON settings shared by publishers and consumers.</summary>
public static class MessagingJson
{
    public static readonly System.Text.Json.JsonSerializerOptions Options = new(System.Text.Json.JsonSerializerDefaults.Web);
}
