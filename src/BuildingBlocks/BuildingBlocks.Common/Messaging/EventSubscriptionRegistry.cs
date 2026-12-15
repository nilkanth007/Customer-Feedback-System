using Microsoft.Extensions.DependencyInjection;

namespace BuildingBlocks.Common.Messaging;

/// <summary>Maps a routing key to the event type and the scoped consumer that handles it.</summary>
public sealed record EventSubscription(string RoutingKey, Type EventType, Func<IServiceProvider, object, CancellationToken, Task> Dispatch);

/// <summary>All event subscriptions of a service; consumed from a single queue to preserve ordering.</summary>
public sealed class EventSubscriptionRegistry
{
    private readonly Dictionary<string, EventSubscription> _subscriptions = new(StringComparer.Ordinal);

    public IReadOnlyCollection<EventSubscription> Subscriptions => _subscriptions.Values;

    public void Add<TEvent>(string routingKey) =>
        _subscriptions[routingKey] = new EventSubscription(
            routingKey,
            typeof(TEvent),
            (services, message, cancellationToken) =>
                services.GetRequiredService<IIntegrationEventConsumer<TEvent>>().HandleAsync((TEvent)message, cancellationToken));

    public EventSubscription? Find(string routingKey) => _subscriptions.GetValueOrDefault(routingKey);
}
