using System.Threading.RateLimiting;
using BuildingBlocks.Common.ErrorHandling;
using BuildingBlocks.Common.Exceptions;
using ErrorCodes = BuildingBlocks.Common.Exceptions.ErrorCodes;
using BuildingBlocks.Common.Hosting;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ApiGateway;

public static class GatewayExtensions
{
    public const string SpaCorsPolicy = "spa";

    /// <summary>Global per-client-IP limit plus the strict <c>auth</c> policy used by credential routes.</summary>
    public static IServiceCollection AddGatewayRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var globalPermits = configuration.GetValue("RateLimiting:GlobalPermitsPerMinute", 300);
        var authPermits = configuration.GetValue("RateLimiting:AuthPermitsPerMinute", 20);

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                RateLimitPartition.GetFixedWindowLimiter(ClientKey(context), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = globalPermits,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
            options.AddPolicy(RateLimitingExtensions.AuthPolicy, context =>
                RateLimitPartition.GetFixedWindowLimiter(ClientKey(context), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = authPermits,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
            options.OnRejected = async (context, cancellationToken) =>
            {
                var problem = ProblemDetailsFactoryHelper.Create(
                    context.HttpContext, StatusCodes.Status429TooManyRequests, ErrorCodes.TooManyRequests, "Too many requests. Please wait and try again.");
                await context.HttpContext.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", cancellationToken);
            };
        });

        return services;
    }

    public static IServiceCollection AddSpaCors(this IServiceCollection services, IConfiguration configuration)
    {
        var origins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? ["http://localhost:4200"];
        services.AddCors(options => options.AddPolicy(SpaCorsPolicy, policy => policy
            .WithOrigins(origins)
            .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")
            .WithHeaders("Authorization", "Content-Type", "X-Correlation-ID")
            .WithExposedHeaders("X-Correlation-ID")
            .SetPreflightMaxAge(TimeSpan.FromMinutes(10))));
        return services;
    }

    /// <summary>Readiness depends on every downstream service answering its liveness probe.</summary>
    public static IServiceCollection AddDownstreamHealthChecks(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpClient(DownstreamHealthCheck.ClientName, client => client.Timeout = TimeSpan.FromSeconds(5));
        var checks = services.AddHealthChecks();
        foreach (var cluster in configuration.GetSection("ReverseProxy:Clusters").GetChildren())
        {
            var address = cluster.GetSection("Destinations").GetChildren().Select(d => d["Address"]).FirstOrDefault(a => !string.IsNullOrWhiteSpace(a));
            if (address is not null)
            {
                checks.Add(new HealthCheckRegistration(
                    $"downstream-{cluster.Key}",
                    sp => new DownstreamHealthCheck(sp.GetRequiredService<IHttpClientFactory>(), new Uri(new Uri(address), "health/live")),
                    HealthStatus.Unhealthy,
                    ["ready"]));
            }
        }

        return services;
    }

    private static string ClientKey(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}

internal sealed class DownstreamHealthCheck : IHealthCheck
{
    public const string ClientName = "downstream-health";
    private readonly IHttpClientFactory _clientFactory;
    private readonly Uri _uri;

    public DownstreamHealthCheck(IHttpClientFactory clientFactory, Uri uri)
    {
        _clientFactory = clientFactory;
        _uri = uri;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _clientFactory.CreateClient(ClientName).GetAsync(_uri, cancellationToken);
            return response.IsSuccessStatusCode
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy($"{_uri} returned {(int)response.StatusCode}.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return HealthCheckResult.Unhealthy($"{_uri} is unreachable.", ex);
        }
    }
}
