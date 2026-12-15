using Feedback.Application.Categorization;
using Feedback.Application.Services;
using Feedback.Application.Validators;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Feedback.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddFeedbackApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssemblyContaining<SubmitFeedbackRequestValidator>(ServiceLifetime.Singleton);
        services.AddSingleton<ISentimentAnalyzer, LexiconSentimentAnalyzer>();
        services.AddScoped<ICategoryRuleProvider, CachedCategoryRuleProvider>();
        services.AddScoped<IFeedbackCategorizer, KeywordFeedbackCategorizer>();
        services.AddScoped<IFeedbackService, FeedbackService>();
        services.AddScoped<IStoreService, StoreService>();
        return services;
    }
}
