using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BuildingBlocks.Common.Messaging;

public static class MessagingExtensions
{
    /// <summary>Registers the RabbitMQ connection, publisher and health check (or no-op versions when disabled).</summary>
    public static IServiceCollection AddRabbitMqMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(RabbitMqOptions.SectionName);
        var options = services.AddOptions<RabbitMqOptions>().Bind(section);

        if (section.GetValue(nameof(RabbitMqOptions.Enabled), defaultValue: true))
        {
            // Broker settings (credentials included) are only required when messaging is enabled.
            options.ValidateDataAnnotations().ValidateOnStart();
            services.AddSingleton<IRabbitMqConnection, RabbitMqConnection>();
            services.AddSingleton<IEventBus, RabbitMqEventBus>();
            services.AddHealthChecks().AddCheck<RabbitMqHealthCheck>("rabbitmq", tags: ["ready"]);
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
    /// Starts a background consumer reading <paramref name="queueName"/> (bound to every registered routing key)
    /// when messaging is enabled.
    /// </summary>
    public static IServiceCollection AddRabbitMqConsumer(this IServiceCollection services, IConfiguration configuration, string queueName)
    {
        var registry = GetOrAddRegistry(services);
        if (configuration.GetSection(RabbitMqOptions.SectionName).GetValue(nameof(RabbitMqOptions.Enabled), defaultValue: true))
        {
            services.AddHostedService(sp => new RabbitMqConsumerService(
                sp.GetRequiredService<IRabbitMqConnection>(),
                sp.GetRequiredService<IServiceScopeFactory>(),
                registry,
                sp.GetRequiredService<IOptions<RabbitMqOptions>>(),
                sp.GetRequiredService<ILogger<RabbitMqConsumerService>>(),
                queueName));
        }

        return services;
    }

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
