using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace IntegrationTests.Common;

/// <summary>
/// Boots the real API in-memory with the EF Core in-memory provider and the message queue disabled,
/// so the HTTP pipeline (auth, validation, error handling, controllers, services, repositories) is exercised end to end.
/// </summary>
public class ApiFactory<TProgram> : WebApplicationFactory<TProgram>
    where TProgram : class
{
    public const string SigningKey = "integration-test-signing-key-0123456789abcdef";
    public const string Issuer = "cfs-identity";
    public const string Audience = "cfs-clients";

    protected virtual IDictionary<string, string> Settings => new Dictionary<string, string>
    {
        ["Database:Provider"] = "InMemory",
        ["Database:SeedData"] = "true",
        ["Messaging:Enabled"] = "false",
        ["Redis:Enabled"] = "false",
        ["Jwt:Issuer"] = Issuer,
        ["Jwt:Audience"] = Audience,
        ["Jwt:SigningKey"] = SigningKey,
        ["Encryption:EmailHashKey"] = "integration-test-email-hash-key-0123456789",
        ["RateLimiting:AuthPermitsPerMinute"] = "1000",
        ["Seed:SampleFeedbackCount"] = "0",
        ["Serilog:MinimumLevel:Default"] = "Warning",
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }
    }
}
