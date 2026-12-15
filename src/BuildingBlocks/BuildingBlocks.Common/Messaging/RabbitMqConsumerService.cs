using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Serilog.Context;

namespace BuildingBlocks.Common.Messaging;

/// <summary>
/// Background consumer that binds one durable queue to the topic exchange for every registered
/// routing key and dispatches each message to the matching scoped
/// <see cref="IIntegrationEventConsumer{TEvent}"/>. Messages are processed one at a time, in order.
/// Failures are retried in-process with exponential back-off and finally dead-lettered to
/// <c>&lt;queue&gt;.dlq</c> so they can be inspected and replayed.
/// </summary>
public sealed class RabbitMqConsumerService : BackgroundService
{
    private readonly IRabbitMqConnection _connection;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly EventSubscriptionRegistry _registry;
    private readonly RabbitMqOptions _options;
    private readonly ILogger<RabbitMqConsumerService> _logger;
    private readonly string _queueName;
    private IChannel? _channel;

    public RabbitMqConsumerService(
        IRabbitMqConnection connection,
        IServiceScopeFactory scopeFactory,
        EventSubscriptionRegistry registry,
        IOptions<RabbitMqOptions> options,
        ILogger<RabbitMqConsumerService> logger,
        string queueName)
    {
        _connection = connection;
        _scopeFactory = scopeFactory;
        _registry = registry;
        _options = options.Value;
        _logger = logger;
        _queueName = queueName;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await StartConsumingAsync(stoppingToken);
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "RabbitMQ consumer for {Queue} failed to start; retrying in 10s", _queueName);
                await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
            }
        }
    }

    private async Task StartConsumingAsync(CancellationToken cancellationToken)
    {
        var connection = await _connection.GetConnectionAsync(cancellationToken);
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
        }

        _channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

        var deadLetterQueue = $"{_queueName}.dlq";
        await _channel.ExchangeDeclareAsync(_options.Exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken);
        await _channel.ExchangeDeclareAsync(_options.DeadLetterExchange, ExchangeType.Direct, durable: true, autoDelete: false, cancellationToken: cancellationToken);
        await _channel.QueueDeclareAsync(deadLetterQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
        await _channel.QueueBindAsync(deadLetterQueue, _options.DeadLetterExchange, _queueName, cancellationToken: cancellationToken);

        var arguments = new Dictionary<string, object?>
        {
            ["x-dead-letter-exchange"] = _options.DeadLetterExchange,
            ["x-dead-letter-routing-key"] = _queueName,
        };
        await _channel.QueueDeclareAsync(_queueName, durable: true, exclusive: false, autoDelete: false, arguments: arguments, cancellationToken: cancellationToken);
        foreach (var subscription in _registry.Subscriptions)
        {
            await _channel.QueueBindAsync(_queueName, _options.Exchange, subscription.RoutingKey, cancellationToken: cancellationToken);
        }

        await _channel.BasicQosAsync(0, _options.PrefetchCount, global: false, cancellationToken);

        var consumer = new AsyncEventingBasicConsumer(_channel);
        consumer.ReceivedAsync += (_, delivery) => OnMessageAsync(delivery, cancellationToken);
        await _channel.BasicConsumeAsync(_queueName, autoAck: false, consumer, cancellationToken);

        _logger.LogInformation("Consuming {RoutingKeys} from queue {Queue}",
            string.Join(", ", _registry.Subscriptions.Select(s => s.RoutingKey)), _queueName);
    }

    private async Task OnMessageAsync(BasicDeliverEventArgs delivery, CancellationToken cancellationToken)
    {
        var channel = _channel!;
        var messageId = delivery.BasicProperties.MessageId ?? "unknown";
        using var correlation = LogContext.PushProperty("CorrelationId", delivery.BasicProperties.CorrelationId ?? messageId);

        var subscription = _registry.Find(delivery.RoutingKey);
        object? message = null;
        try
        {
            if (subscription is not null)
            {
                message = JsonSerializer.Deserialize(Encoding.UTF8.GetString(delivery.Body.Span), subscription.EventType, MessagingJson.Options);
            }
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Message {MessageId} on {Queue} is not valid JSON", messageId, _queueName);
        }

        if (subscription is null || message is null)
        {
            _logger.LogError("Dead-lettering unprocessable message {MessageId} with routing key {RoutingKey}", messageId, delivery.RoutingKey);
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, cancellationToken);
            return;
        }

        if (await TryHandleAsync(subscription, message, messageId, cancellationToken))
        {
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken);
        }
        else
        {
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: false, cancellationToken);
        }
    }

    private async Task<bool> TryHandleAsync(EventSubscription subscription, object message, string messageId, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= _options.MaxDeliveryAttempts; attempt++)
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                await subscription.Dispatch(scope.ServiceProvider, message, cancellationToken);
                _logger.LogDebug("Processed {RoutingKey} message {MessageId}", subscription.RoutingKey, messageId);
                return true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException && attempt < _options.MaxDeliveryAttempts)
            {
                _logger.LogWarning(ex, "Attempt {Attempt}/{MaxAttempts} failed for message {MessageId} ({RoutingKey})",
                    attempt, _options.MaxDeliveryAttempts, messageId, subscription.RoutingKey);
                await Task.Delay(TimeSpan.FromMilliseconds(200 * Math.Pow(2, attempt)), cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Message {MessageId} ({RoutingKey}) failed after {MaxAttempts} attempts; dead-lettering",
                    messageId, subscription.RoutingKey, _options.MaxDeliveryAttempts);
            }
        }

        return false;
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        if (_channel is { IsOpen: true })
        {
            await _channel.CloseAsync(cancellationToken);
        }

        if (_channel is not null)
        {
            await _channel.DisposeAsync();
        }
    }
}
