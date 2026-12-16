using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BuildingBlocks.Common.Messaging;

public static class MessagingExtensions
{
    /// <summary>
    /// Registers the SQL Server queue publisher and health check, or a no-op publisher when
    /// <c>Messaging:Enabled</c> is false (tests).
    /// </summary>
    public static IServiceCollection AddMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(MessagingOptions.SectionName);
        var options = services.AddOptions<MessagingOptions>().Bind(section);

        if (IsEnabled(configuration))
        {
            options.ValidateDataAnnotations().ValidateOnStart();
            services.AddSingleton<IEventBus, SqlServerEventBus>();
            services.AddHostedService<MessagingSchemaInitializer>();
            services.AddHealthChecks().AddCheck<SqlServerMessagingHealthCheck>("message-queue", tags: ["ready"]);
        }
        else
        {
            services.AddSingleton<IEventBus, NoOpEventBus>();
        }

        return services;
    }

    /// <summary>Registers <typeparamref name="THandler"/> as the consumer of <typeparamref name="TEvent"/> messages published with <paramref name="routingKey"/>.</summary>
    public static IServiceCollection AddIntegrationEventConsumer<TEvent, THandler>(this IServiceCollection services, string routingKey)
        where THandler : class, IIntegrationEventConsumer<TEvent>
    {
        services.AddScoped<IIntegrationEventConsumer<TEvent>, THandler>();
        GetOrAddRegistry(services).Add<TEvent>(routingKey);
        return services;
    }

    /// <summary>
    /// Starts a background consumer for <paramref name="queueName"/>, subscribed to every registered routing key,
    /// when messaging is enabled.
    /// </summary>
    public static IServiceCollection AddQueueConsumer(this IServiceCollection services, IConfiguration configuration, string queueName)
    {
        var registry = GetOrAddRegistry(services);
        if (IsEnabled(configuration))
        {
            services.AddHostedService(sp => new SqlServerQueueConsumerService(
                sp.GetRequiredService<IServiceScopeFactory>(),
                registry,
                sp.GetRequiredService<IOptions<MessagingOptions>>(),
                sp.GetRequiredService<ILogger<SqlServerQueueConsumerService>>(),
                queueName));
        }

        return services;
    }

    private static bool IsEnabled(IConfiguration configuration) =>
        configuration.GetSection(MessagingOptions.SectionName).GetValue(nameof(MessagingOptions.Enabled), defaultValue: true);

    private static EventSubscriptionRegistry GetOrAddRegistry(IServiceCollection services)
    {
        if (services.FirstOrDefault(d => d.ServiceType == typeof(EventSubscriptionRegistry))?.ImplementationInstance is EventSubscriptionRegistry existing)
        {
            return existing;
        }

        var registry = new EventSubscriptionRegistry();
        services.AddSingleton(registry);
        return registry;
    }
}

/// <summary>Creates the messaging database and tables at start-up so publishing and health checks work immediately.</summary>
internal sealed class MessagingSchemaInitializer : IHostedService
{
    private readonly MessagingOptions _options;
    private readonly ILogger<MessagingSchemaInitializer> _logger;

    public MessagingSchemaInitializer(IOptions<MessagingOptions> options, ILogger<MessagingSchemaInitializer> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken) =>
        Hosting.StartupRetry.ExecuteAsync(
            ct => SqlServerQueueSchema.EnsureCreatedAsync(_options.ConnectionString, _logger, ct),
            _logger, "Creating the message queue database", cancellationToken: cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
