using System.ComponentModel.DataAnnotations;
using BuildingBlocks.Common.Messaging;
using Feedback.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Feedback.Infrastructure.Outbox;

public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    [Range(1, 300)]
    public int PollingIntervalSeconds { get; set; } = 2;

    [Range(1, 500)]
    public int BatchSize { get; set; } = 50;

    [Range(1, 100)]
    public int MaxAttempts { get; set; } = 20;

    [Range(1, 365)]
    public int RetentionDays { get; set; } = 7;
}

/// <summary>Publishes pending outbox messages in order of occurrence.</summary>
public sealed class OutboxDispatcher
{
    private readonly FeedbackDbContext _db;
    private readonly IEventBus _eventBus;
    private readonly TimeProvider _clock;
    private readonly OutboxOptions _options;
    private readonly ILogger<OutboxDispatcher> _logger;

    public OutboxDispatcher(FeedbackDbContext db, IEventBus eventBus, TimeProvider clock, IOptions<OutboxOptions> options, ILogger<OutboxDispatcher> logger)
    {
        _db = db;
        _eventBus = eventBus;
        _clock = clock;
        _options = options.Value;
        _logger = logger;
    }

    /// <returns>The number of messages published.</returns>
    public async Task<int> DispatchPendingAsync(CancellationToken cancellationToken)
    {
        var pending = await _db.OutboxMessages
            .Where(m => m.ProcessedAtUtc == null && m.Attempts < _options.MaxAttempts)
            .OrderBy(m => m.OccurredAtUtc)
            .Take(_options.BatchSize)
            .ToListAsync(cancellationToken);

        var published = 0;
        foreach (var message in pending)
        {
            try
            {
                await _eventBus.PublishAsync(new OutgoingMessage(message.Id, message.RoutingKey, message.Payload, message.CorrelationId), cancellationToken);
                message.ProcessedAtUtc = _clock.GetUtcNow().UtcDateTime;
                message.LastError = null;
                published++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                message.Attempts++;
                message.LastError = ex.Message.Length > 2000 ? ex.Message[..2000] : ex.Message;
                _logger.LogWarning(ex, "Failed to publish outbox message {MessageId} ({RoutingKey}), attempt {Attempt}",
                    message.Id, message.RoutingKey, message.Attempts);

                if (message.Attempts >= _options.MaxAttempts)
                {
                    _logger.LogError("Outbox message {MessageId} exceeded {MaxAttempts} attempts and will no longer be retried", message.Id, _options.MaxAttempts);
                }

                // Stop the batch to preserve ordering while the broker is unavailable.
                break;
            }
        }

        if (pending.Count > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }

        return published;
    }

    /// <summary>Deletes published messages older than the retention period.</summary>
    public async Task<int> PurgeProcessedAsync(CancellationToken cancellationToken)
    {
        if (!_db.Database.IsRelational())
        {
            return 0;
        }

        var cutoff = _clock.GetUtcNow().UtcDateTime.AddDays(-_options.RetentionDays);
        return await _db.OutboxMessages.Where(m => m.ProcessedAtUtc != null && m.ProcessedAtUtc < cutoff).ExecuteDeleteAsync(cancellationToken);
    }
}

/// <summary>Background worker that polls the outbox and publishes messages to RabbitMQ.</summary>
public sealed class OutboxProcessorService : BackgroundService
{
    private static readonly TimeSpan PurgeInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly OutboxOptions _options;
    private readonly ILogger<OutboxProcessorService> _logger;

    public OutboxProcessorService(IServiceScopeFactory scopeFactory, IOptions<OutboxOptions> options, ILogger<OutboxProcessorService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var lastPurge = DateTime.MinValue;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_options.PollingIntervalSeconds));

        do
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var dispatcher = scope.ServiceProvider.GetRequiredService<OutboxDispatcher>();
                var published = await dispatcher.DispatchPendingAsync(stoppingToken);
                if (published > 0)
                {
                    _logger.LogDebug("Outbox published {Count} message(s)", published);
                }

                if (DateTime.UtcNow - lastPurge > PurgeInterval)
                {
                    var purged = await dispatcher.PurgeProcessedAsync(stoppingToken);
                    _logger.LogDebug("Outbox purged {Count} processed message(s)", purged);
                    lastPurge = DateTime.UtcNow;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Outbox processing cycle failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
