using BuildingBlocks.Common.Configuration;
using BuildingBlocks.Common.Hosting;
using Feedback.Application.Abstractions;
using Feedback.Infrastructure.Outbox;
using Feedback.Infrastructure.Persistence;
using Feedback.Infrastructure.Repositories;
using Feedback.Infrastructure.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Feedback.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "FeedbackDb";

    public static IServiceCollection AddFeedbackInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<DatabaseOptions>(configuration.GetSection(DatabaseOptions.SectionName));
        services.AddOptions<OutboxOptions>()
            .Bind(configuration.GetSection(OutboxOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        var database = configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
        services.AddDbContext<FeedbackDbContext>(options =>
        {
            if (database.IsInMemory)
            {
                options.UseInMemoryDatabase(ConnectionStringName);
            }
            else
            {
                var connectionString = configuration.GetConnectionString(ConnectionStringName)
                    ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is not configured.");
                options.UseSqlServer(connectionString, sql =>
                {
                    sql.EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(10), errorNumbersToAdd: null);
                    sql.CommandTimeout(database.CommandTimeoutSeconds);
                    sql.MigrationsHistoryTable("__EFMigrationsHistory", "feedback");
                });
            }
        });

        services.AddScoped<IFeedbackRepository, FeedbackRepository>();
        services.AddScoped<IStoreRepository, StoreRepository>();
        services.AddScoped<ICategoryRuleRepository, CategoryRuleRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IIntegrationEventOutbox, EfIntegrationEventOutbox>();
        services.AddScoped<OutboxDispatcher>();
        services.AddScoped<FeedbackDataSeeder>();
        services.AddHostedService<OutboxProcessorService>();

        services.AddHealthChecks().AddDbContextCheck<FeedbackDbContext>("feedback-db", tags: ["ready"]);
        return services;
    }

    public static async Task InitializeFeedbackDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var options = provider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("Feedback.DatabaseInitializer");
        var db = provider.GetRequiredService<FeedbackDbContext>();

        await StartupRetry.ExecuteAsync(async ct =>
        {
            if (options.IsInMemory)
            {
                await db.Database.EnsureCreatedAsync(ct);
            }
            else if (options.ApplyMigrationsOnStartup)
            {
                logger.LogInformation("Applying Feedback database migrations");
                await db.Database.MigrateAsync(ct);
            }
        }, logger, "Feedback database migration", cancellationToken: cancellationToken);

        if (options.SeedData)
        {
            await provider.GetRequiredService<FeedbackDataSeeder>().SeedAsync(cancellationToken);
        }
    }
}
