using System.Text.Json;
using System.Text.Json.Serialization;
using BuildingBlocks.Common.Caching;
using BuildingBlocks.Common.Configuration;
using BuildingBlocks.Common.ErrorHandling;
using BuildingBlocks.Common.Exceptions;
using BuildingBlocks.Common.Http;
using BuildingBlocks.Common.Logging;
using BuildingBlocks.Common.Messaging;
using BuildingBlocks.Common.Sanitization;
using BuildingBlocks.Common.Security;
using BuildingBlocks.Common.Validation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;

namespace BuildingBlocks.Common.Hosting;

/// <summary>
/// Cross-cutting setup shared by every microservice API so that logging, error handling,
/// security, validation, caching, messaging and health checks behave identically everywhere.
/// </summary>
public static class ServiceDefaults
{
    private const long MaxRequestBodyBytes = 1_048_576;

    public static WebApplicationBuilder AddServiceDefaults(this WebApplicationBuilder builder, string serviceName)
    {
        builder.Configuration.DecryptEncryptedValues();
        builder.AddStructuredLogging(serviceName);
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            kestrel.Limits.MaxRequestBodySize = MaxRequestBodyBytes;
        });

        var services = builder.Services;
        services.AddSingleton(TimeProvider.System);
        services.AddTrustedProxyForwarding();
        services.AddSingleton<IInputSanitizer, HtmlInputSanitizer>();

        services.AddProblemDetails(options =>
            options.CustomizeProblemDetails = context => ProblemDetailsFactoryHelper.Enrich(context.ProblemDetails, context.HttpContext));
        services.AddExceptionHandler<GlobalExceptionHandler>();

        services
            .AddControllers(options => options.Filters.Add<FluentValidationActionFilter>())
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
                options.JsonSerializerOptions.Converters.Add(new UtcDateTimeJsonConverter());
                options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
            })
            .ConfigureApiBehaviorOptions(options =>
                options.InvalidModelStateResponseFactory = context =>
                {
                    var errors = context.ModelState
                        .Where(e => e.Value?.Errors.Count > 0)
                        .ToDictionary(
                            e => e.Key,
                            e => e.Value!.Errors.Select(x => string.IsNullOrEmpty(x.ErrorMessage) ? "The value is invalid." : x.ErrorMessage).ToArray());
                    var problem = ProblemDetailsFactoryHelper.Create(
                        context.HttpContext, StatusCodes.Status400BadRequest, ErrorCodes.ValidationFailed, "One or more validation errors occurred.", errors);
                    return new BadRequestObjectResult(problem) { ContentTypes = { "application/problem+json" } };
                });

        services.AddOpenApi(options => options.AddDocumentTransformer<BearerSecuritySchemeTransformer>());
        services.AddHealthChecks();
        services.AddJwtAuthentication(builder.Configuration);
        services.AddRedisCaching(builder.Configuration);
        services.AddRabbitMqMessaging(builder.Configuration);
        return builder;
    }

    public static WebApplication UseServiceDefaults(this WebApplication app, Action<WebApplication>? configurePipeline = null)
    {
        app.UseForwardedHeaders();
        app.UseMiddleware<CorrelationIdMiddleware>();
        // Request logging sits outside the exception handler so it records the final status code
        // (e.g. 401 for a wrong password) instead of the raw exception as a 500.
        app.UseStructuredRequestLogging();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseMiddleware<SecurityHeadersMiddleware>();

        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi();
            app.UseSwaggerUI(options =>
            {
                options.SwaggerEndpoint("/openapi/v1.json", app.Environment.ApplicationName);
                options.RoutePrefix = "swagger";
            });
        }

        app.UseAuthentication();
        app.UseAuthorization();
        configurePipeline?.Invoke(app);
        app.MapControllers();
        app.MapHttpEventReceiver();
        app.MapHealthEndpoints();
        return app;
    }

    public static WebApplication MapHealthEndpoints(this WebApplication app)
    {
        // Liveness: the process is up. Readiness: dependencies (DB, Redis, RabbitMQ) are reachable.
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false, ResponseWriter = WriteHealthResponseAsync }).AllowAnonymous();
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready"), ResponseWriter = WriteHealthResponseAsync }).AllowAnonymous();
        return app;
    }

    private static Task WriteHealthResponseAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";
        var payload = new
        {
            status = report.Status.ToString(),
            durationMs = report.TotalDuration.TotalMilliseconds,
            checks = report.Entries.Select(e => new { name = e.Key, status = e.Value.Status.ToString(), durationMs = e.Value.Duration.TotalMilliseconds }),
        };
        return context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonSerializerOptions.Web), context.RequestAborted);
    }
}
