using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace BuildingBlocks.Common.Messaging;

/// <summary>
/// Creates the messaging database and its tables when they do not exist yet (idempotent, safe to run
/// from several services at the same time).
/// <list type="bullet">
/// <item><c>messaging.Subscriptions</c> - which queue wants which routing key (like RabbitMQ bindings).</item>
/// <item><c>messaging.Messages</c> - one row per message per subscribed queue. A row with
/// <c>DeadLetteredAtUtc</c> set is a dead letter kept for inspection.</item>
/// </list>
/// </summary>
public static class SqlServerQueueSchema
{
    private const int DatabaseAlreadyExists = 1801;
    private const int ObjectAlreadyExists = 2714;
    private const int SchemaAlreadyExists = 2759;

    private const string SchemaSql = """
        IF SCHEMA_ID('messaging') IS NULL EXEC('CREATE SCHEMA messaging');

        IF OBJECT_ID('messaging.Subscriptions') IS NULL
        CREATE TABLE messaging.Subscriptions (
            RoutingKey nvarchar(200) NOT NULL,
            Queue      nvarchar(200) NOT NULL,
            CONSTRAINT PK_Subscriptions PRIMARY KEY (RoutingKey, Queue));

        IF OBJECT_ID('messaging.Messages') IS NULL
        CREATE TABLE messaging.Messages (
            Id                bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_Messages PRIMARY KEY,
            Queue             nvarchar(200)    NOT NULL,
            MessageId         uniqueidentifier NOT NULL,
            RoutingKey        nvarchar(200)    NOT NULL,
            Payload           nvarchar(max)    NOT NULL,
            CorrelationId     nvarchar(64)     NULL,
            EnqueuedAtUtc     datetime2        NOT NULL,
            VisibleAfterUtc   datetime2        NOT NULL,
            DeliveryCount     int              NOT NULL CONSTRAINT DF_Messages_DeliveryCount DEFAULT 0,
            LastError         nvarchar(2000)   NULL,
            DeadLetteredAtUtc datetime2        NULL);

        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Messages_Receive' AND object_id = OBJECT_ID('messaging.Messages'))
        CREATE INDEX IX_Messages_Receive ON messaging.Messages (Queue, DeadLetteredAtUtc, VisibleAfterUtc, Id);
        """;

    public static async Task EnsureCreatedAsync(string connectionString, ILogger logger, CancellationToken cancellationToken)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        var database = builder.InitialCatalog;
        if (string.IsNullOrWhiteSpace(database))
        {
            throw new InvalidOperationException("The Messaging:ConnectionString must name a database (Database=...).");
        }

        builder.InitialCatalog = "master";
        await using (var master = new SqlConnection(builder.ConnectionString))
        {
            await master.OpenAsync(cancellationToken);
            await using var create = master.CreateCommand();
            create.CommandText = "IF DB_ID(@name) IS NULL EXEC('CREATE DATABASE ' + @quoted)";
            create.Parameters.AddWithValue("@name", database);
            create.Parameters.AddWithValue("@quoted", QuoteName(database));
            await IgnoreAlreadyExistsAsync(() => create.ExecuteNonQueryAsync(cancellationToken), DatabaseAlreadyExists);
        }

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = SchemaSql;
        await IgnoreAlreadyExistsAsync(() => command.ExecuteNonQueryAsync(cancellationToken), ObjectAlreadyExists, SchemaAlreadyExists);
        logger.LogInformation("Message queue database {Database} is ready", database);
    }

    private static string QuoteName(string name) => "[" + name.Replace("]", "]]", StringComparison.Ordinal) + "]";

    // Two services starting at the same moment can race to create the same object; that is fine.
    private static async Task IgnoreAlreadyExistsAsync(Func<Task<int>> action, params int[] errorNumbers)
    {
        try
        {
            await action();
        }
        catch (SqlException ex) when (errorNumbers.Contains(ex.Number))
        {
            // Created concurrently by another service.
        }
    }
}
