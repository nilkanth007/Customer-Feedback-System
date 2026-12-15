using System.Threading.RateLimiting;
using BuildingBlocks.Common.ErrorHandling;
using BuildingBlocks.Common.Exceptions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingBlocks.Common.Hosting;

public static class RateLimitingExtensions
{
    public const string AuthPolicy = "auth";

    /// <summary>
    /// Adds a strict per-IP fixed-window policy for credential endpoints (brute-force protection)
    /// and returns a standardized 429 problem response when the limit is hit.
    /// </summary>
    public static IServiceCollection AddAuthRateLimiting(this IServiceCollection services, int permitsPerMinute = 10)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(AuthPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permitsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            options.OnRejected = async (context, cancellationToken) =>
            {
                var problem = ProblemDetailsFactoryHelper.Create(
                    context.HttpContext, StatusCodes.Status429TooManyRequests, ErrorCodes.TooManyRequests, "Too many requests. Please wait and try again.");
                await context.HttpContext.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", cancellationToken);
            };
        });
        return services;
    }
}
