using System.Globalization;
using ApiGateway.GraphQL;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using IntegrationTests.Common;

namespace Gateway.IntegrationTests;

/// <summary>
/// Boots the real gateway. The three services point at an address where nothing listens, so a request that the
/// gateway lets through comes back as 502 Bad Gateway - which proves it passed authentication and rate limiting.
/// </summary>
public sealed class GatewayFactory : ApiFactory<Program>
{
    private const string Unreachable = "http://127.0.0.1:9/";
    private readonly int _globalPermits;
    private readonly int _authPermits;
    private readonly HttpMessageHandler? _services;

    /// <param name="services">Optional stand-in for the services the GraphQL API reads from.</param>
    public GatewayFactory(int globalPermits = 1000, int authPermits = 1000, HttpMessageHandler? services = null)
    {
        _globalPermits = globalPermits;
        _authPermits = authPermits;
        _services = services;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        if (_services is not null)
        {
            builder.ConfigureTestServices(s => s.AddHttpClient<ServiceClient>().ConfigurePrimaryHttpMessageHandler(() => _services));
        }
    }

    protected override IDictionary<string, string> Settings => new Dictionary<string, string>
    {
        ["Jwt:Issuer"] = Issuer,
        ["Jwt:Audience"] = Audience,
        ["Jwt:SigningKey"] = SigningKey,
        ["RateLimiting:GlobalPermitsPerMinute"] = _globalPermits.ToString(CultureInfo.InvariantCulture),
        ["RateLimiting:AuthPermitsPerMinute"] = _authPermits.ToString(CultureInfo.InvariantCulture),
        ["ReverseProxy:Clusters:identity:Destinations:d1:Address"] = Unreachable,
        ["ReverseProxy:Clusters:feedback:Destinations:d1:Address"] = Unreachable,
        ["ReverseProxy:Clusters:analytics:Destinations:d1:Address"] = Unreachable,
        ["Serilog:MinimumLevel:Default"] = "Warning",
    };
}

public sealed class GatewayTests
{
    private static Task<HttpResponseMessage> Login(HttpClient client) =>
        client.PostAsJsonAsync("/api/auth/login", new { email = "someone@example.com", password = "Secret@123" });

    [Fact]
    public async Task Liveness_answers_with_security_headers()
    {
        await using var factory = new GatewayFactory();
        using var response = await factory.CreateClient().GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
    }

    [Theory]
    [InlineData("/api/feedback/mine")]
    [InlineData("/api/analytics/dashboard")]
    [InlineData("/api/users/me")]
    [InlineData("/api/stores")]
    public async Task Protected_routes_reject_calls_without_a_login(string path)
    {
        await using var factory = new GatewayFactory();
        using var response = await factory.CreateClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_valid_login_token_is_forwarded_to_the_service()
    {
        await using var factory = new GatewayFactory();
        using var response = await factory.CreateClient().WithToken(TestTokens.Create("Customer")).GetAsync("/api/feedback/mine");

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
    }

    [Fact]
    public async Task A_token_signed_with_another_key_is_rejected()
    {
        await using var factory = new GatewayFactory();
        var forged = TestTokens.Create("Admin", signingKey: "some-other-signing-key-0123456789abcdefghij");
        using var response = await factory.CreateClient().WithToken(forged).GetAsync("/api/users/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Sign_in_and_lookups_are_open_without_a_login()
    {
        await using var factory = new GatewayFactory();
        var client = factory.CreateClient();

        using var login = await Login(client);
        using var lookups = await client.GetAsync("/api/lookups");

        Assert.Equal(HttpStatusCode.BadGateway, login.StatusCode);
        Assert.Equal(HttpStatusCode.BadGateway, lookups.StatusCode);
    }

    [Fact]
    public async Task Sign_in_routes_have_a_strict_rate_limit()
    {
        await using var factory = new GatewayFactory(authPermits: 2);
        var client = factory.CreateClient();

        using var first = await Login(client);
        using var second = await Login(client);
        using var third = await Login(client);
        using var otherRoute = await client.GetAsync("/api/lookups");

        Assert.Equal(HttpStatusCode.BadGateway, first.StatusCode);
        Assert.Equal(HttpStatusCode.BadGateway, second.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        Assert.Equal("application/problem+json", third.Content.Headers.ContentType?.MediaType);
        Assert.Contains("TOO_MANY_REQUESTS", await third.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadGateway, otherRoute.StatusCode); // the strict limit applies to sign-in only
    }

    [Fact]
    public async Task Every_route_has_an_overall_rate_limit_per_client()
    {
        await using var factory = new GatewayFactory(globalPermits: 3);
        var client = factory.CreateClient();

        for (var i = 0; i < 3; i++)
        {
            using var allowed = await client.GetAsync("/health/live");
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        using var blocked = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
    }

    [Fact]
    public async Task Readiness_fails_while_the_services_are_unreachable()
    {
        await using var factory = new GatewayFactory();
        using var response = await factory.CreateClient().GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}
