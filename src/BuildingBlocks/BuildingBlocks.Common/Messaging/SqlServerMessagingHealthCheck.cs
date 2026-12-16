using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace BuildingBlocks.Common.Messaging;

/// <summary>Reports unhealthy when the messaging database cannot be reached.</summary>
public sealed class SqlServerMessagingHealthCheck : IHealthCheck
{
    private readonly MessagingOptions _options;

    public SqlServerMessagingHealthCheck(IOptions<MessagingOptions> options) => _options = options.Value;

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = new SqlConnection(_options.ConnectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT_BIG(*) FROM messaging.Messages WHERE DeadLetteredAtUtc IS NULL";
            var waiting = (long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
            return HealthCheckResult.Healthy($"{waiting} message(s) waiting");
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException)
        {
            return HealthCheckResult.Unhealthy("The message queue database is unreachable.", ex);
        }
    }
}
