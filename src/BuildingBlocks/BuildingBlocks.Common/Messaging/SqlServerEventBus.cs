using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BuildingBlocks.Common.Messaging;

/// <summary>Raised when a message is published but no queue has subscribed to its routing key yet.</summary>
public sealed class NoSubscriberException : Exception
{
    public NoSubscriberException(string routingKey)
        : base($"No queue subscribes to '{routingKey}' yet; the message will be retried.")
    {
        RoutingKey = routingKey;
    }

    public string RoutingKey { get; }
}

/// <summary>
/// Publishes a message by inserting one row per subscribed queue into <c>messaging.Messages</c> (topic-style
/// fan-out). If nobody subscribes to the routing key yet - for example the Analytics service has never
/// started - the publish fails so the transactional outbox keeps the message and retries later.
/// </summary>
public sealed class SqlServerEventBus : IEventBus
{
    private const string PublishSql = """
        INSERT INTO messaging.Messages (Queue, MessageId, RoutingKey, Payload, CorrelationId, EnqueuedAtUtc, VisibleAfterUtc)
        SELECT s.Queue, @MessageId, @RoutingKey, @Payload, @CorrelationId, SYSUTCDATETIME(), SYSUTCDATETIME()
        FROM messaging.Subscriptions s
        WHERE s.RoutingKey = @RoutingKey
        """;

    private readonly MessagingOptions _options;
    private readonly ILogger<SqlServerEventBus> _logger;

    public SqlServerEventBus(IOptions<MessagingOptions> options, ILogger<SqlServerEventBus> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task PublishAsync(OutgoingMessage message, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_options.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = PublishSql;
        command.Parameters.AddWithValue("@MessageId", message.MessageId);
        command.Parameters.AddWithValue("@RoutingKey", message.RoutingKey);
        command.Parameters.AddWithValue("@Payload", message.Payload);
        command.Parameters.AddWithValue("@CorrelationId", (object?)message.CorrelationId ?? DBNull.Value);

        var queued = await command.ExecuteNonQueryAsync(cancellationToken);
        if (queued == 0)
        {
            _logger.LogWarning("No queue subscribes to {RoutingKey} yet; message {MessageId} will be retried", message.RoutingKey, message.MessageId);
            throw new NoSubscriberException(message.RoutingKey);
        }

        _logger.LogInformation("Published {RoutingKey} message {MessageId} to {QueueCount} queue(s)", message.RoutingKey, message.MessageId, queued);
    }
}

/// <summary>Used when messaging is disabled (unit and integration tests).</summary>
public sealed class NoOpEventBus : IEventBus
{
    private readonly ILogger<NoOpEventBus> _logger;

    public NoOpEventBus(ILogger<NoOpEventBus> logger) => _logger = logger;

    public Task PublishAsync(OutgoingMessage message, CancellationToken cancellationToken)
    {
        _logger.LogDebug("Messaging disabled - skipped {RoutingKey} message {MessageId}", message.RoutingKey, message.MessageId);
        return Task.CompletedTask;
    }
}
