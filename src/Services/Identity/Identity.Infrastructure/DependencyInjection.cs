using BuildingBlocks.Common.Configuration;
using BuildingBlocks.Common.Hosting;
using Identity.Application.Abstractions;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Repositories;
using Identity.Infrastructure.Security;
using Identity.Infrastructure.Seeding;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Identity.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "IdentityDb";

    public static IServiceCollection AddIdentityInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<DatabaseOptions>(configuration.GetSection(DatabaseOptions.SectionName));
        services.AddOptions<EncryptionOptions>()
            .Bind(configuration.GetSection(EncryptionOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        var database = configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
        services.AddDbContext<IdentityDbContext>(options =>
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
                    sql.MigrationsHistoryTable("__EFMigrationsHistory", "identity");
                });
            }
        });

        // Personal-data encryption keys are stored in the Identity database.
        var applicationName = configuration[$"{EncryptionOptions.SectionName}:{nameof(EncryptionOptions.ApplicationName)}"] ?? "CFS.Identity";
        services.AddDataProtection()
            .SetApplicationName(applicationName)
            .PersistKeysToDbContext<IdentityDbContext>();

        services.AddSingleton<IFieldEncryptor, DataProtectionFieldEncryptor>();
        services.AddSingleton<IEmailHasher, HmacEmailHasher>();
        services.AddSingleton<IPasswordHasher, AspNetPasswordHasher>();
        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IdentityDataSeeder>();

        services.AddHealthChecks().AddDbContextCheck<IdentityDbContext>("identity-db", tags: ["ready"]);
        return services;
    }

    /// <summary>Applies migrations and seeds bootstrap users according to <see cref="DatabaseOptions"/>.</summary>
    public static async Task InitializeIdentityDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var options = provider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("Identity.DatabaseInitializer");
        var db = provider.GetRequiredService<IdentityDbContext>();

        await StartupRetry.ExecuteAsync(async ct =>
        {
            if (options.IsInMemory)
            {
                await db.Database.EnsureCreatedAsync(ct);
            }
            else if (options.ApplyMigrationsOnStartup)
            {
                logger.LogInformation("Applying Identity database migrations");
                await db.Database.MigrateAsync(ct);
            }
        }, logger, "Identity database migration", cancellationToken: cancellationToken);

        if (options.SeedData)
        {
            await provider.GetRequiredService<IdentityDataSeeder>().SeedAsync(cancellationToken);
        }
    }
}
