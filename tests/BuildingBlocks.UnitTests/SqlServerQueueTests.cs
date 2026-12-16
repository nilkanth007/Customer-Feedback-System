using System.Collections.Concurrent;
using BuildingBlocks.Common.Messaging;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingBlocks.UnitTests;

/// <summary>Runs only when a SQL Server is available: set CFS_TEST_SQLSERVER to a connection string (no database name).</summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CFS_TEST_SQLSERVER")))
        {
            Skip = "Set CFS_TEST_SQLSERVER to a SQL Server connection string to run the message queue tests.";
        }
    }
}

public sealed record PingEvent(string Text);

public sealed class RecordingConsumer : IIntegrationEventConsumer<PingEvent>
{
    public static readonly ConcurrentQueue<string> Received = new();

    public Task HandleAsync(PingEvent integrationEvent, CancellationToken cancellationToken)
    {
        if (integrationEvent.Text == "fail")
        {
            throw new InvalidOperationException("handler failure");
        }

        Received.Enqueue(integrationEvent.Text);
        return Task.CompletedTask;
    }
}

public sealed class SqlServerQueueTests : IAsyncLifetime
{
    private readonly string _database = $"CFS_QueueTest_{Guid.NewGuid():N}";
    private string _connectionString = string.Empty;

    public async Task InitializeAsync()
    {
        var server = Environment.GetEnvironmentVariable("CFS_TEST_SQLSERVER");
        if (string.IsNullOrWhiteSpace(server))
        {
            return;
        }

        _connectionString = new SqlConnectionStringBuilder(server) { InitialCatalog = _database }.ConnectionString;
        await SqlServerQueueSchema.EnsureCreatedAsync(_connectionString, NullLogger.Instance, CancellationToken.None);
        await SqlServerQueueSchema.EnsureCreatedAsync(_connectionString, NullLogger.Instance, CancellationToken.None); // idempotent
    }

    public async Task DisposeAsync()
    {
        if (string.IsNullOrEmpty(_connectionString))
        {
            return;
        }

        SqlConnection.ClearAllPools();
        var master = new SqlConnectionStringBuilder(_connectionString) { InitialCatalog = "master" }.ConnectionString;
        await using var connection = new SqlConnection(master);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"ALTER DATABASE [{_database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_database}];";
        await command.ExecuteNonQueryAsync();
    }

    private Microsoft.Extensions.Options.IOptions<MessagingOptions> Options(int maxAttempts = 3) =>
        Microsoft.Extensions.Options.Options.Create(new MessagingOptions { ConnectionString = _connectionString, MaxDeliveryAttempts = maxAttempts, LeaseSeconds = 30 });

    private SqlServerQueueConsumerService Consumer(string queue, int maxAttempts = 3)
    {
        var registry = new EventSubscriptionRegistry();
        registry.Add<PingEvent>("test.ping");
        var services = new ServiceCollection().AddScoped<IIntegrationEventConsumer<PingEvent>, RecordingConsumer>().BuildServiceProvider();
        return new SqlServerQueueConsumerService(services.GetRequiredService<IServiceScopeFactory>(), registry, Options(maxAttempts),
            NullLogger<SqlServerQueueConsumerService>.Instance, queue);
    }

    private SqlServerEventBus Bus() => new(Options(), NullLogger<SqlServerEventBus>.Instance);

    private static OutgoingMessage Message(string text, string routingKey = "test.ping") =>
        new(Guid.NewGuid(), routingKey, System.Text.Json.JsonSerializer.Serialize(new PingEvent(text), MessagingJson.Options), "corr-1");

    private async Task<T> ScalarAsync<T>(string sql)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private Task<int> MakeAllVisibleAsync() =>
        ScalarAsync<int>("UPDATE messaging.Messages SET VisibleAfterUtc = DATEADD(second, -1, SYSUTCDATETIME()); SELECT @@ROWCOUNT;");

    [SqlServerFact]
    public async Task Publishing_with_no_subscriber_fails_so_the_outbox_retries()
    {
        await Assert.ThrowsAsync<NoSubscriberException>(() => Bus().PublishAsync(Message("hello"), CancellationToken.None));
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM messaging.Messages"));
    }

    [SqlServerFact]
    public async Task Published_message_is_delivered_once_and_removed()
    {
        var consumer = Consumer("queue-a");
        await consumer.SubscribeAsync(CancellationToken.None);

        await Bus().PublishAsync(Message("delivered-1"), CancellationToken.None);

        Assert.True(await consumer.ProcessNextAsync(CancellationToken.None));
        Assert.False(await consumer.ProcessNextAsync(CancellationToken.None));
        Assert.Contains("delivered-1", RecordingConsumer.Received);
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM messaging.Messages"));
    }

    [SqlServerFact]
    public async Task Every_subscribed_queue_gets_its_own_copy()
    {
        await Consumer("queue-a").SubscribeAsync(CancellationToken.None);
        await Consumer("queue-b").SubscribeAsync(CancellationToken.None);
        await Consumer("queue-b").SubscribeAsync(CancellationToken.None); // subscribing twice is harmless

        await Bus().PublishAsync(Message("fan-out"), CancellationToken.None);

        Assert.Equal(2, await ScalarAsync<int>("SELECT COUNT(*) FROM messaging.Messages"));
        Assert.Equal(2, await ScalarAsync<int>("SELECT COUNT(DISTINCT Queue) FROM messaging.Messages"));
    }

    [SqlServerFact]
    public async Task Failing_message_is_retried_then_dead_lettered()
    {
        var consumer = Consumer("queue-a", maxAttempts: 2);
        await consumer.SubscribeAsync(CancellationToken.None);
        await Bus().PublishAsync(Message("fail"), CancellationToken.None);

        Assert.True(await consumer.ProcessNextAsync(CancellationToken.None));
        Assert.False(await consumer.ProcessNextAsync(CancellationToken.None)); // waiting for its retry delay
        Assert.Equal(1, await ScalarAsync<int>("SELECT DeliveryCount FROM messaging.Messages"));

        await MakeAllVisibleAsync();
        Assert.True(await consumer.ProcessNextAsync(CancellationToken.None));

        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM messaging.Messages WHERE DeadLetteredAtUtc IS NOT NULL"));
        Assert.Equal("handler failure", await ScalarAsync<string>("SELECT LastError FROM messaging.Messages"));
        await MakeAllVisibleAsync();
        Assert.False(await consumer.ProcessNextAsync(CancellationToken.None)); // dead letters are never delivered again
    }

    [SqlServerFact]
    public async Task Invalid_message_is_dead_lettered_immediately()
    {
        var consumer = Consumer("queue-a");
        await consumer.SubscribeAsync(CancellationToken.None);

        await Bus().PublishAsync(new OutgoingMessage(Guid.NewGuid(), "test.ping", "{ not json", null), CancellationToken.None);
        Assert.True(await consumer.ProcessNextAsync(CancellationToken.None));

        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM messaging.Messages WHERE DeadLetteredAtUtc IS NOT NULL"));
    }

    [SqlServerFact]
    public async Task Health_check_is_healthy_when_the_queue_database_is_reachable()
    {
        var result = await new SqlServerMessagingHealthCheck(Options()).CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task Health_check_is_unhealthy_when_the_server_is_unreachable()
    {
        var options = Microsoft.Extensions.Options.Options.Create(new MessagingOptions { ConnectionString = "Server=127.0.0.1,1;Database=x;Connect Timeout=1;TrustServerCertificate=True" });

        var result = await new SqlServerMessagingHealthCheck(options).CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(3, 8)]
    [InlineData(9, 300)]
    [InlineData(20, 300)]
    public void Retry_delay_grows_and_is_capped(int deliveryCount, int expectedSeconds) =>
        Assert.Equal(expectedSeconds, SqlServerQueueConsumerService.RetryDelaySeconds(deliveryCount));

    [Fact]
    public async Task NoOp_bus_accepts_messages_when_messaging_is_disabled() =>
        await new NoOpEventBus(NullLogger<NoOpEventBus>.Instance).PublishAsync(Message("x"), CancellationToken.None);

    [Fact]
    public void Registration_respects_the_enabled_flag()
    {
        var disabled = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Messaging:Enabled"] = "false" }).Build();
        var enabled = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Messaging:Enabled"] = "true", ["Messaging:ConnectionString"] = "Server=.;Database=CFS_Messaging",
        }).Build();

        var off = new ServiceCollection().AddLogging().AddMessaging(disabled)
            .AddIntegrationEventConsumer<PingEvent, RecordingConsumer>("test.ping").AddQueueConsumer(disabled, "q");
        var on = new ServiceCollection().AddLogging().AddMessaging(enabled)
            .AddIntegrationEventConsumer<PingEvent, RecordingConsumer>("test.ping").AddQueueConsumer(enabled, "q");

        Assert.IsType<NoOpEventBus>(off.BuildServiceProvider().GetRequiredService<IEventBus>());
        Assert.DoesNotContain(off, d => d.ServiceType == typeof(IHostedService));
        Assert.IsType<SqlServerEventBus>(on.BuildServiceProvider().GetRequiredService<IEventBus>());
        Assert.Contains(on, d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(MessagingSchemaInitializer));
        Assert.Contains(on, d => d.ServiceType == typeof(IHostedService) && d.ImplementationFactory is not null); // the queue consumer
        Assert.NotNull(on.BuildServiceProvider().GetRequiredService<EventSubscriptionRegistry>().Find("test.ping"));
    }
}
