using Analytics.Application.Abstractions;
using Analytics.Infrastructure.Persistence;
using Analytics.Infrastructure.Repositories;
using BuildingBlocks.Common.Configuration;
using BuildingBlocks.Common.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Analytics.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "AnalyticsDb";

    public static IServiceCollection AddAnalyticsInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<DatabaseOptions>(configuration.GetSection(DatabaseOptions.SectionName));
        var database = configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();

        services.AddDbContext<AnalyticsDbContext>(options =>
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
                    sql.MigrationsHistoryTable("__EFMigrationsHistory", "analytics");
                });
            }
        });

        services.AddScoped<IAnalyticsRepository, AnalyticsRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddHealthChecks().AddDbContextCheck<AnalyticsDbContext>("analytics-db", tags: ["ready"]);
        return services;
    }

    public static async Task InitializeAnalyticsDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Analytics.DatabaseInitializer");
        var db = scope.ServiceProvider.GetRequiredService<AnalyticsDbContext>();

        await StartupRetry.ExecuteAsync(async ct =>
        {
            if (options.IsInMemory)
            {
                await db.Database.EnsureCreatedAsync(ct);
            }
            else if (options.ApplyMigrationsOnStartup)
            {
                logger.LogInformation("Applying Analytics database migrations");
                await db.Database.MigrateAsync(ct);
            }
        }, logger, "Analytics database migration", cancellationToken: cancellationToken);
    }
}
