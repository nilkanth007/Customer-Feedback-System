using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace BuildingBlocks.Common.Messaging;

/// <summary>
/// Publishes persistent messages to the topic exchange using publisher confirms, so a
/// publish only succeeds once the broker has taken responsibility for the message.
/// Messages are published as <c>mandatory</c>: if no queue is bound for the routing key yet
/// (for example the consumer has not started), the broker returns the message and the publish
/// fails, so the outbox keeps it and retries instead of the event being silently dropped.
/// </summary>
public sealed class RabbitMqEventBus : IEventBus, IAsyncDisposable
{
    private readonly IRabbitMqConnection _connection;
    private readonly RabbitMqOptions _options;
    private readonly ILogger<RabbitMqEventBus> _logger;
    private readonly SemaphoreSlim _channelLock = new(1, 1);
    private IChannel? _channel;

    public RabbitMqEventBus(IRabbitMqConnection connection, IOptions<RabbitMqOptions> options, ILogger<RabbitMqEventBus> logger)
    {
        _connection = connection;
        _options = options.Value;
        _logger = logger;
    }

    public async Task PublishAsync(OutgoingMessage message, CancellationToken cancellationToken)
    {
        await _channelLock.WaitAsync(cancellationToken);
        try
        {
            var channel = await GetChannelAsync(cancellationToken);
            var properties = new BasicProperties
            {
                MessageId = message.MessageId.ToString(),
                CorrelationId = message.CorrelationId,
                ContentType = "application/json",
                DeliveryMode = DeliveryModes.Persistent,
                Type = message.RoutingKey,
                Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds()),
            };

            await channel.BasicPublishAsync(
                exchange: _options.Exchange,
                routingKey: message.RoutingKey,
                mandatory: true,
                basicProperties: properties,
                body: Encoding.UTF8.GetBytes(message.Payload),
                cancellationToken: cancellationToken);

            _logger.LogInformation("Published {RoutingKey} message {MessageId}", message.RoutingKey, message.MessageId);
        }
        catch (PublishReturnException ex)
        {
            _logger.LogWarning("No queue is bound for {RoutingKey} yet (broker reply {ReplyCode} {ReplyText}); message {MessageId} will be retried",
                message.RoutingKey, ex.ReplyCode, ex.ReplyText, message.MessageId);
            throw;
        }
        catch
        {
            // Drop a possibly broken channel; it will be recreated on the next publish.
            await ResetChannelAsync();
            throw;
        }
        finally
        {
            _channelLock.Release();
        }
    }

    private async Task<IChannel> GetChannelAsync(CancellationToken cancellationToken)
    {
        if (_channel is { IsOpen: true })
        {
            return _channel;
        }

        var connection = await _connection.GetConnectionAsync(cancellationToken);
        _channel = await connection.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true),
            cancellationToken);
        await _channel.ExchangeDeclareAsync(_options.Exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken);
        return _channel;
    }

    private async Task ResetChannelAsync()
    {
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
            _channel = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await ResetChannelAsync();
        _channelLock.Dispose();
    }
}

/// <summary>Used when messaging is disabled (tests or isolated local runs).</summary>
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
