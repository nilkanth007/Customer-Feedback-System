namespace BuildingBlocks.Contracts;

/// <summary>
/// Base contract for events exchanged between microservices over the message broker.
/// </summary>
public abstract record IntegrationEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();

    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;
}
