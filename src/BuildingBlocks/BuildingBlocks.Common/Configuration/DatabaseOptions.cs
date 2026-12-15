namespace BuildingBlocks.Common.Configuration;

/// <summary>Database settings bound from the <c>Database</c> configuration section.</summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    /// <summary><c>SqlServer</c> (default) or <c>InMemory</c> (tests and quick demos only).</summary>
    public string Provider { get; set; } = "SqlServer";

    /// <summary>Applies pending EF Core migrations at startup (development/docker). Use a deployment step in production.</summary>
    public bool ApplyMigrationsOnStartup { get; set; } = true;

    /// <summary>Seeds reference/demo data at startup.</summary>
    public bool SeedData { get; set; } = true;

    public int CommandTimeoutSeconds { get; set; } = 30;

    public bool IsInMemory => string.Equals(Provider, "InMemory", StringComparison.OrdinalIgnoreCase);
}
