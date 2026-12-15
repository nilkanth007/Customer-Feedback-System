using System.ComponentModel.DataAnnotations;

namespace BuildingBlocks.Common.Messaging;

/// <summary>RabbitMQ settings bound from the <c>RabbitMq</c> configuration section.</summary>
public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    /// <summary>When false, publishing is a no-op and consumers are not started (unit/integration tests).</summary>
    public bool Enabled { get; set; } = true;

    [Required]
    public string HostName { get; set; } = "localhost";

    [Range(1, 65535)]
    public int Port { get; set; } = 5672;

    [Required]
    public string UserName { get; set; } = "guest";

    [Required]
    public string Password { get; set; } = "guest";

    public string VirtualHost { get; set; } = "/";

    [Required]
    public string Exchange { get; set; } = "cfs.events";

    [Required]
    public string DeadLetterExchange { get; set; } = "cfs.events.dlx";

    [Range(1, 1000)]
    public ushort PrefetchCount { get; set; } = 10;

    [Range(1, 10)]
    public int MaxDeliveryAttempts { get; set; } = 3;

    public string ClientName { get; set; } = "cfs-service";
}
