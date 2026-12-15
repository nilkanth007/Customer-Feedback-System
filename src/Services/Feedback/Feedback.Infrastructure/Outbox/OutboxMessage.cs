namespace Feedback.Infrastructure.Outbox;

/// <summary>An integration event waiting to be published (transactional outbox row).</summary>
public sealed class OutboxMessage
{
    public Guid Id { get; set; }

    public string RoutingKey { get; set; } = string.Empty;

    public string Payload { get; set; } = string.Empty;

    public string? CorrelationId { get; set; }

    public DateTime OccurredAtUtc { get; set; }

    public DateTime? ProcessedAtUtc { get; set; }

    public int Attempts { get; set; }

    public string? LastError { get; set; }
}
