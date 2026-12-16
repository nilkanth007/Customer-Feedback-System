using System.Text.Json;
using BuildingBlocks.Common.Hosting;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Serilog.Context;

namespace BuildingBlocks.Common.Messaging;

/// <summary>A message taken from the queue (leased) for processing.</summary>
internal sealed record ReceivedMessage(long Id, Guid MessageId, string RoutingKey, string Payload, string? CorrelationId, int DeliveryCount);

/// <summary>
/// Background consumer for one queue stored in SQL Server. At start-up it registers the queue's
/// subscriptions (one per handled routing key). It then repeatedly leases the oldest visible message
/// (<c>READPAST</c> + <c>UPDLOCK</c> so competing consumers never take the same row), dispatches it to the
/// scoped <see cref="IIntegrationEventConsumer{TEvent}"/>, deletes it on success, and on failure makes it
/// visible again after an exponential back-off. After <see cref="MessagingOptions.MaxDeliveryAttempts"/>
/// deliveries the message is dead-lettered (kept with <c>DeadLetteredAtUtc</c> set) for inspection.
/// </summary>
public sealed class SqlServerQueueConsumerService : BackgroundService
{
    private const string SubscribeSql = """
        IF NOT EXISTS (SELECT 1 FROM messaging.Subscriptions WHERE RoutingKey = @RoutingKey AND Queue = @Queue)
            INSERT INTO messaging.Subscriptions (RoutingKey, Queue) VALUES (@RoutingKey, @Queue)
        """;

    private const string ReceiveSql = """
        WITH next AS (
            SELECT TOP (1) *
            FROM messaging.Messages WITH (ROWLOCK, UPDLOCK, READPAST)
            WHERE Queue = @Queue AND DeadLetteredAtUtc IS NULL AND VisibleAfterUtc <= SYSUTCDATETIME()
            ORDER BY Id)
        UPDATE next
        SET DeliveryCount = DeliveryCount + 1,
            VisibleAfterUtc = DATEADD(second, @LeaseSeconds, SYSUTCDATETIME())
        OUTPUT inserted.Id, inserted.MessageId, inserted.RoutingKey, inserted.Payload, inserted.CorrelationId, inserted.DeliveryCount
        """;

    private const string CompleteSql = "DELETE FROM messaging.Messages WHERE Id = @Id";

    private const string RetrySql = """
        UPDATE messaging.Messages
        SET VisibleAfterUtc = DATEADD(second, @DelaySeconds, SYSUTCDATETIME()), LastError = @Error
        WHERE Id = @Id
        """;

    private const string DeadLetterSql = """
        UPDATE messaging.Messages
        SET DeadLetteredAtUtc = SYSUTCDATETIME(), LastError = @Error
        WHERE Id = @Id
        """;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly EventSubscriptionRegistry _registry;
    private readonly MessagingOptions _options;
    private readonly ILogger<SqlServerQueueConsumerService> _logger;
    private readonly string _queue;

    public SqlServerQueueConsumerService(
        IServiceScopeFactory scopeFactory,
        EventSubscriptionRegistry registry,
        IOptions<MessagingOptions> options,
        ILogger<SqlServerQueueConsumerService> logger,
        string queue)
    {
        _scopeFactory = scopeFactory;
        _registry = registry;
        _options = options.Value;
        _logger = logger;
        _queue = queue;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await StartupRetry.ExecuteAsync(SubscribeAsync, _logger, $"Subscribing queue {_queue}", maxAttempts: 30, cancellationToken: stoppingToken);
        _logger.LogInformation("Consuming {RoutingKeys} from queue {Queue}", string.Join(", ", _registry.Subscriptions.Select(s => s.RoutingKey)), _queue);

        var idleDelay = TimeSpan.FromMilliseconds(_options.PollIntervalMilliseconds);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await ProcessNextAsync(stoppingToken))
                {
                    await Task.Delay(idleDelay, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Queue {Queue} could not be read; retrying in 5s", _queue);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    internal async Task SubscribeAsync(CancellationToken cancellationToken)
    {
        await SqlServerQueueSchema.EnsureCreatedAsync(_options.ConnectionString, _logger, cancellationToken);
        await using var connection = await OpenAsync(cancellationToken);
        foreach (var subscription in _registry.Subscriptions)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = SubscribeSql;
            command.Parameters.AddWithValue("@RoutingKey", subscription.RoutingKey);
            command.Parameters.AddWithValue("@Queue", _queue);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    /// <summary>Processes one message. Returns false when the queue was empty.</summary>
    internal async Task<bool> ProcessNextAsync(CancellationToken cancellationToken)
    {
        var message = await ReceiveAsync(cancellationToken);
        if (message is null)
        {
            return false;
        }

        using var correlation = LogContext.PushProperty("CorrelationId", message.CorrelationId ?? message.MessageId.ToString());

        var subscription = _registry.Find(message.RoutingKey);
        object? payload = null;
        try
        {
            if (subscription is not null)
            {
                payload = JsonSerializer.Deserialize(message.Payload, subscription.EventType, MessagingJson.Options);
            }
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Message {MessageId} on {Queue} is not valid JSON", message.MessageId, _queue);
        }

        if (subscription is null || payload is null)
        {
            _logger.LogError("Dead-lettering unprocessable message {MessageId} with routing key {RoutingKey}", message.MessageId, message.RoutingKey);
            await ExecuteAsync(DeadLetterSql, message.Id, "Unknown routing key or invalid payload", null, cancellationToken);
            return true;
        }

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            await subscription.Dispatch(scope.ServiceProvider, payload, cancellationToken);
            await ExecuteAsync(CompleteSql, message.Id, null, null, cancellationToken);
            _logger.LogDebug("Processed {RoutingKey} message {MessageId}", message.RoutingKey, message.MessageId);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var error = ex.Message.Length > 2000 ? ex.Message[..2000] : ex.Message;
            if (message.DeliveryCount >= _options.MaxDeliveryAttempts)
            {
                _logger.LogError(ex, "Message {MessageId} ({RoutingKey}) failed {Attempts} times; dead-lettering", message.MessageId, message.RoutingKey, message.DeliveryCount);
                await ExecuteAsync(DeadLetterSql, message.Id, error, null, cancellationToken);
            }
            else
            {
                var delay = RetryDelaySeconds(message.DeliveryCount);
                _logger.LogWarning(ex, "Attempt {Attempt}/{MaxAttempts} failed for message {MessageId} ({RoutingKey}); retrying in {Delay}s",
                    message.DeliveryCount, _options.MaxDeliveryAttempts, message.MessageId, message.RoutingKey, delay);
                await ExecuteAsync(RetrySql, message.Id, error, delay, cancellationToken);
            }
        }

        return true;
    }

    /// <summary>2, 4, 8, 16... seconds, capped at 5 minutes.</summary>
    internal static int RetryDelaySeconds(int deliveryCount) => (int)Math.Min(300, Math.Pow(2, Math.Clamp(deliveryCount, 1, 9)));

    private async Task<ReceivedMessage?> ReceiveAsync(CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = ReceiveSql;
        command.Parameters.AddWithValue("@Queue", _queue);
        command.Parameters.AddWithValue("@LeaseSeconds", _options.LeaseSeconds);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new ReceivedMessage(
            reader.GetInt64(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3),
            await reader.IsDBNullAsync(4, cancellationToken) ? null : reader.GetString(4), reader.GetInt32(5));
    }

    private async Task ExecuteAsync(string sql, long id, string? error, int? delaySeconds, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("@Id", id);
        if (error is not null)
        {
            command.Parameters.AddWithValue("@Error", error);
        }

        if (delaySeconds is not null)
        {
            command.Parameters.AddWithValue("@DelaySeconds", delaySeconds.Value);
        }

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<SqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqlConnection(_options.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }
}
