using Microsoft.Extensions.Logging;

namespace BuildingBlocks.Common.Hosting;

/// <summary>Retries a startup task (e.g. database migration) while dependencies are still starting up.</summary>
public static class StartupRetry
{
    public static async Task ExecuteAsync(Func<CancellationToken, Task> action, ILogger logger, string operation, int maxAttempts = 10, CancellationToken cancellationToken = default)
    {
        var attempt = 1;
        while (true)
        {
            try
            {
                await action(cancellationToken);
                return;
            }
            catch (Exception ex) when (attempt < maxAttempts && ex is not OperationCanceledException)
            {
                var delay = TimeSpan.FromSeconds(Math.Min(30, 2 * attempt));
                logger.LogWarning(ex, "{Operation} failed (attempt {Attempt}/{MaxAttempts}); retrying in {Delay}s", operation, attempt, maxAttempts, delay.TotalSeconds);
                await Task.Delay(delay, cancellationToken);
                attempt++;
            }
        }
    }
}
