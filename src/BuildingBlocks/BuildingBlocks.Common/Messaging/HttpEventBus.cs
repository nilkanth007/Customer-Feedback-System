using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BuildingBlocks.Common.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BuildingBlocks.Common.Messaging;

/// <summary>
/// Settings for delivering integration events over plain HTTP instead of RabbitMQ (section <c>HttpEvents</c>).
/// Used by the "lite" local mode, which runs without Docker, RabbitMQ or Redis.
/// </summary>
public sealed class HttpEventsOptions
{
    public const string SectionName = "HttpEvents";

    public bool Enabled { get; set; }

    /// <summary>Base URLs of the receiving services, e.g. <c>http://localhost:18103/internal/events</c>. Empty for receive-only services.</summary>
    public string[] TargetUrls { get; set; } = [];

    /// <summary>Shared secret sent by the publisher and checked by the receiver.</summary>
    [Required]
    [MinLength(16)]
    public string ApiKey { get; set; } = string.Empty;

    [Range(1, 120)]
    public int TimeoutSeconds { get; set; } = 10;
}

/// <summary>
/// Publishes events by POSTing them to each target service. Any non-success answer (receiver down,
/// handler failure, unknown event) throws, so the transactional outbox keeps the message and retries.
/// </summary>
public sealed class HttpEventBus : IEventBus
{
    public const string ClientName = "http-events";
    public const string ApiKeyHeader = "X-Events-Key";
    public const string MessageIdHeader = "X-Message-Id";

    private readonly IHttpClientFactory _clientFactory;
    private readonly HttpEventsOptions _options;
    private readonly ILogger<HttpEventBus> _logger;

    public HttpEventBus(IHttpClientFactory clientFactory, IOptions<HttpEventsOptions> options, ILogger<HttpEventBus> logger)
    {
        _clientFactory = clientFactory;
        _options = options.Value;
        _logger = logger;
    }

    public async Task PublishAsync(OutgoingMessage message, CancellationToken cancellationToken)
    {
        var client = _clientFactory.CreateClient(ClientName);
        foreach (var target in _options.TargetUrls)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{target.TrimEnd('/')}/{Uri.EscapeDataString(message.RoutingKey)}")
            {
                Content = new StringContent(message.Payload, Encoding.UTF8, "application/json"),
            };
            request.Headers.Add(ApiKeyHeader, _options.ApiKey);
            request.Headers.Add(MessageIdHeader, message.MessageId.ToString());
            if (message.CorrelationId is not null)
            {
                request.Headers.Add(CorrelationIdMiddleware.HeaderName, message.CorrelationId);
            }

            using var response = await client.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"Event delivery to {target} failed with HTTP {(int)response.StatusCode}.", null, response.StatusCode);
            }

            _logger.LogInformation("Delivered {RoutingKey} message {MessageId} over HTTP to {Target}", message.RoutingKey, message.MessageId, target);
        }
    }
}

public static class HttpEventReceiverExtensions
{
    /// <summary>
    /// Maps <c>POST /internal/events/{routingKey}</c>, which hands an event to the same idempotent consumers that
    /// RabbitMQ would call. Only mapped when <c>HttpEvents:Enabled</c> is true; requires the shared API key and is
    /// not routed by the API gateway.
    /// </summary>
    public static WebApplication MapHttpEventReceiver(this WebApplication app)
    {
        var options = app.Services.GetRequiredService<IOptions<HttpEventsOptions>>().Value;
        var registry = app.Services.GetService<EventSubscriptionRegistry>();
        if (!options.Enabled || registry is null)
        {
            return app;
        }

        var expectedKey = Encoding.UTF8.GetBytes(options.ApiKey);
        app.MapPost("/internal/events/{routingKey}", async (string routingKey, HttpContext context, CancellationToken cancellationToken) =>
        {
            var providedKey = Encoding.UTF8.GetBytes(context.Request.Headers[HttpEventBus.ApiKeyHeader].ToString());
            if (!CryptographicOperations.FixedTimeEquals(providedKey, expectedKey))
            {
                return Results.Unauthorized();
            }

            var subscription = registry.Find(routingKey);
            if (subscription is null)
            {
                return Results.NotFound();
            }

            object? message;
            try
            {
                message = await JsonSerializer.DeserializeAsync(context.Request.Body, subscription.EventType, MessagingJson.Options, cancellationToken);
            }
            catch (JsonException)
            {
                return Results.BadRequest();
            }

            if (message is null)
            {
                return Results.BadRequest();
            }

            // Failures surface as 500 through the global exception handler; the publisher's outbox then retries.
            await subscription.Dispatch(context.RequestServices, message, cancellationToken);
            return Results.Ok();
        })
        .AllowAnonymous()
        .ExcludeFromDescription();

        return app;
    }
}
