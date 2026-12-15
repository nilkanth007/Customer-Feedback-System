using Analytics.Application.Consumers;
using Analytics.Application.Services;
using Analytics.Application.Validators;
using BuildingBlocks.Common.Messaging;
using BuildingBlocks.Contracts;
using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Analytics.Application;

public static class DependencyInjection
{
    public const string QueueName = "analytics.feedback-events";

    public static IServiceCollection AddAnalyticsApplication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatorsFromAssemblyContaining<AnalyticsFilterValidator>(ServiceLifetime.Singleton);
        services.AddScoped<IAnalyticsQueryService, AnalyticsQueryService>();

        services.AddIntegrationEventConsumer<FeedbackSubmittedEvent, FeedbackSubmittedConsumer>(EventRoutingKeys.FeedbackSubmitted);
        services.AddIntegrationEventConsumer<FeedbackRecategorizedEvent, FeedbackRecategorizedConsumer>(EventRoutingKeys.FeedbackRecategorized);
        services.AddRabbitMqConsumer(configuration, QueueName);
        return services;
    }
}
