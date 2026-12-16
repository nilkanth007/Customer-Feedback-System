using System.ComponentModel.DataAnnotations;

namespace BuildingBlocks.Common.Messaging;

/// <summary>
/// Settings for the SQL Server message queue (section <c>Messaging</c>). The queue lives in its own
/// database (CFS_Messaging by default) that plays the role of a message broker: services never read
/// each other's business databases, they only exchange messages through this "post office".
/// </summary>
public sealed class MessagingOptions
{
    public const string SectionName = "Messaging";

    /// <summary>When false, publishing is a no-op and consumers are not started (unit/integration tests).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Connection string of the messaging database; the database and tables are created on first start.</summary>
    [Required]
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>How often an idle consumer checks its queue for new messages.</summary>
    [Range(100, 60_000)]
    public int PollIntervalMilliseconds { get; set; } = 1000;

    /// <summary>How long a received message stays invisible to other consumers while it is being processed.</summary>
    [Range(5, 3600)]
    public int LeaseSeconds { get; set; } = 60;

    /// <summary>Deliveries before a failing message is moved to the dead-letter state.</summary>
    [Range(1, 50)]
    public int MaxDeliveryAttempts { get; set; } = 5;
}
