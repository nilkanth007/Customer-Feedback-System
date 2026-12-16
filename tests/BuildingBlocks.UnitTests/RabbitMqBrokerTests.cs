using System.Text.Json;
using BuildingBlocks.Common.Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace BuildingBlocks.UnitTests;

/// <summary>Runs only when a broker is available: set CFS_TEST_RABBITMQ=host:port:user:password.</summary>
public sealed class BrokerFactAttribute : FactAttribute
{
    public BrokerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CFS_TEST_RABBITMQ")))
        {
            Skip = "Set CFS_TEST_RABBITMQ=host:port:user:password to run broker tests.";
        }
    }
}

public sealed record PingEvent(string Text);

public sealed class PingConsumer : IIntegrationEventConsumer<PingEvent>
{
    public static readonly TaskCompletionSource<string> Received = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static int _calls;

    public static int Calls => Volatile.Read(ref _calls);

    public Task HandleAsync(PingEvent integrationEvent, CancellationToken cancellationToken)
    {
        if (Interlocked.Increment(ref _calls) == 1)
        {
            throw new InvalidOperationException("transient failure");
        }

        Received.TrySetResult(integrationEvent.Text);
        return Task.CompletedTask;
    }
}

public class RabbitMqBrokerTests
{
    private static RabbitMqOptions Options()
    {
        var parts = Environment.GetEnvironmentVariable("CFS_TEST_RABBITMQ")!.Split(':');
        return new RabbitMqOptions
        {
            HostName = parts[0], Port = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture), UserName = parts[2], Password = parts[3],
            Exchange = $"cfs.test.{Guid.NewGuid():N}", DeadLetterExchange = $"cfs.test.dlx.{Guid.NewGuid():N}", MaxDeliveryAttempts = 3,
        };
    }

    [BrokerFact]
    public async Task Published_message_is_consumed_with_retry_and_bad_messages_are_dead_lettered()
    {
        var options = Microsoft.Extensions.Options.Options.Create(Options());
        await using var connection = new RabbitMqConnection(options, NullLogger<RabbitMqConnection>.Instance);
        var queue = $"cfs.test.{Guid.NewGuid():N}";
        var registry = new EventSubscriptionRegistry();
        registry.Add<PingEvent>("test.ping");
        var services = new ServiceCollection().AddScoped<IIntegrationEventConsumer<PingEvent>, PingConsumer>().BuildServiceProvider();
        using var consumer = new RabbitMqConsumerService(connection, services.GetRequiredService<IServiceScopeFactory>(), registry, options, NullLogger<RabbitMqConsumerService>.Instance, queue);
        await using var bus = new RabbitMqEventBus(connection, options, NullLogger<RabbitMqEventBus>.Instance);

        await consumer.StartAsync(CancellationToken.None);
        await Task.Delay(1000);
        await bus.PublishAsync(new OutgoingMessage(Guid.NewGuid(), "test.ping", JsonSerializer.Serialize(new PingEvent("hello"), MessagingJson.Options), "corr-1"), CancellationToken.None);
        await bus.PublishAsync(new OutgoingMessage(Guid.NewGuid(), "test.ping", "{ not json", null), CancellationToken.None);

        Assert.Equal("hello", await PingConsumer.Received.Task.WaitAsync(TimeSpan.FromSeconds(15)));
        Assert.True(PingConsumer.Calls >= 2);

        var health = await new RabbitMqHealthCheck(connection).CheckHealthAsync(new Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckContext());
        Assert.Equal(Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Healthy, health.Status);

        await using var channel = await (await connection.GetConnectionAsync(CancellationToken.None)).CreateChannelAsync();
        uint deadLettered = 0;
        for (var i = 0; i < 20 && deadLettered == 0; i++)
        {
            await Task.Delay(250);
            deadLettered = (await channel.QueueDeclarePassiveAsync($"{queue}.dlq")).MessageCount;
        }

        Assert.Equal(1u, deadLettered);
        await consumer.StopAsync(CancellationToken.None);
        await channel.QueueDeleteAsync(queue);
        await channel.QueueDeleteAsync($"{queue}.dlq");
        await channel.ExchangeDeleteAsync(options.Value.Exchange);
        await channel.ExchangeDeleteAsync(options.Value.DeadLetterExchange);
    }

    [BrokerFact]
    public async Task Publishing_with_no_queue_bound_fails_so_the_outbox_keeps_the_message()
    {
        var options = Microsoft.Extensions.Options.Options.Create(Options());
        await using var connection = new RabbitMqConnection(options, NullLogger<RabbitMqConnection>.Instance);
        await using var bus = new RabbitMqEventBus(connection, options, NullLogger<RabbitMqEventBus>.Instance);

        await Assert.ThrowsAsync<RabbitMQ.Client.Exceptions.PublishReturnException>(() =>
            bus.PublishAsync(new OutgoingMessage(Guid.NewGuid(), "nobody.listens", "{}"), CancellationToken.None));

        await using var channel = await (await connection.GetConnectionAsync(CancellationToken.None)).CreateChannelAsync();
        await channel.ExchangeDeleteAsync(options.Value.Exchange);
    }

    [Fact]
    public async Task Health_check_reports_unhealthy_when_broker_is_unreachable()
    {
        var options = Microsoft.Extensions.Options.Options.Create(new RabbitMqOptions { HostName = "127.0.0.1", Port = 1 });
        await using var connection = new RabbitMqConnection(options, NullLogger<RabbitMqConnection>.Instance);

        var result = await new RabbitMqHealthCheck(connection).CheckHealthAsync(new Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckContext());

        Assert.Equal(Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Unhealthy, result.Status);
    }

    [Fact]
    public async Task NoOp_bus_accepts_messages_when_messaging_is_disabled()
    {
        var bus = new NoOpEventBus(NullLogger<NoOpEventBus>.Instance);
        await bus.PublishAsync(new OutgoingMessage(Guid.NewGuid(), "x", "{}"), CancellationToken.None);
    }

    [Fact]
    public void Messaging_registration_respects_enabled_flag()
    {
        var disabled = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["RabbitMq:Enabled"] = "false" }).Build();
        var enabled = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["RabbitMq:Enabled"] = "true", ["RabbitMq:Password"] = "x" }).Build();

        var off = new ServiceCollection().AddLogging().AddRabbitMqMessaging(disabled)
            .AddIntegrationEventConsumer<PingEvent, PingConsumer>("test.ping").AddRabbitMqConsumer(disabled, "q");
        var on = new ServiceCollection().AddLogging().AddRabbitMqMessaging(enabled)
            .AddIntegrationEventConsumer<PingEvent, PingConsumer>("test.ping").AddRabbitMqConsumer(enabled, "q");

        Assert.IsType<NoOpEventBus>(off.BuildServiceProvider().GetRequiredService<IEventBus>());
        Assert.DoesNotContain(off, d => d.ServiceType == typeof(Microsoft.Extensions.Hosting.IHostedService));
        Assert.Contains(on, d => d.ServiceType == typeof(Microsoft.Extensions.Hosting.IHostedService));
        Assert.Single(on, d => d.ServiceType == typeof(EventSubscriptionRegistry));
        Assert.NotNull(on.BuildServiceProvider().GetRequiredService<EventSubscriptionRegistry>().Find("test.ping"));
    }
}
