using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IntegrationTests.Common;

namespace Identity.IntegrationTests;

public sealed class IdentityApiFactory : ApiFactory<Program>
{
    protected override IDictionary<string, string> Settings
    {
        get
        {
            var settings = base.Settings;
            settings["Seed:Users:0:FullName"] = "Test Admin";
            settings["Seed:Users:0:Email"] = "admin@test.local";
            settings["Seed:Users:0:Password"] = "Admin@12345";
            settings["Seed:Users:0:Role"] = "Admin";
            return settings;
        }
    }
}

public sealed class RateLimitedIdentityApiFactory : ApiFactory<Program>
{
    protected override IDictionary<string, string> Settings
    {
        get
        {
            var settings = base.Settings;
            settings["RateLimiting:AuthPermitsPerMinute"] = "2";
            return settings;
        }
    }
}

public class AuthApiTests : IClassFixture<IdentityApiFactory>
{
    private readonly IdentityApiFactory _factory;

    public AuthApiTests(IdentityApiFactory factory) => _factory = factory;

    private static string UniqueEmail() => $"user-{Guid.NewGuid():N}@example.com";

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private async Task<JsonElement> RegisterAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync("/api/auth/register", new { fullName = "Jane Doe", email, password = "Secret@123", confirmPassword = "Secret@123" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadJsonAsync(response);
    }

    [Fact]
    public async Task Register_login_and_get_profile()
    {
        var client = _factory.CreateClient();
        var email = UniqueEmail();

        var registered = await RegisterAsync(client, email);
        Assert.Equal("Customer", registered.GetProperty("user").GetProperty("role").GetString());

        var login = await client.PostAsJsonAsync("/api/auth/login", new { email = email.ToUpperInvariant(), password = "Secret@123" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var token = (await ReadJsonAsync(login)).GetProperty("accessToken").GetString()!;

        var me = await client.WithToken(token).GetAsync("/api/users/me");
        var profile = await ReadJsonAsync(me);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal(email, profile.GetProperty("email").GetString());
        Assert.EndsWith("Z", profile.GetProperty("createdAtUtc").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Duplicate_registration_returns_409_with_error_code()
    {
        var client = _factory.CreateClient();
        var email = UniqueEmail();
        await RegisterAsync(client, email);

        var response = await client.PostAsJsonAsync("/api/auth/register", new { fullName = "Jane Doe", email, password = "Secret@123", confirmPassword = "Secret@123" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("EMAIL_ALREADY_REGISTERED", (await ReadJsonAsync(response)).GetProperty("errorCode").GetString());
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Invalid_registration_returns_field_errors()
    {
        var response = await _factory.CreateClient().PostAsJsonAsync("/api/auth/register", new { fullName = "<b>", email = "nope", password = "weak", confirmPassword = "other" });
        var body = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", body.GetProperty("errorCode").GetString());
        var errors = body.GetProperty("errors");
        Assert.True(errors.TryGetProperty("Email", out _));
        Assert.True(errors.TryGetProperty("Password", out _));
        Assert.True(body.TryGetProperty("correlationId", out _));
    }

    [Fact]
    public async Task Malformed_json_returns_400()
    {
        using var content = new StringContent("{ not json", System.Text.Encoding.UTF8, "application/json");
        var response = await _factory.CreateClient().PostAsync("/api/auth/login", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Wrong_password_returns_401_and_account_locks_after_five_failures()
    {
        var client = _factory.CreateClient();
        var email = UniqueEmail();
        await RegisterAsync(client, email);

        for (var i = 0; i < 5; i++)
        {
            var failed = await client.PostAsJsonAsync("/api/auth/login", new { email, password = "Wrong@123" });
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
            Assert.Equal("INVALID_CREDENTIALS", (await ReadJsonAsync(failed)).GetProperty("errorCode").GetString());
        }

        var locked = await client.PostAsJsonAsync("/api/auth/login", new { email, password = "Secret@123" });
        Assert.Equal("ACCOUNT_LOCKED", (await ReadJsonAsync(locked)).GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task Refresh_rotates_tokens_and_old_token_cannot_be_reused()
    {
        var client = _factory.CreateClient();
        var registered = await RegisterAsync(client, UniqueEmail());
        var refreshToken = registered.GetProperty("refreshToken").GetString();

        var refreshed = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken });
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.NotEqual(refreshToken, (await ReadJsonAsync(refreshed)).GetProperty("refreshToken").GetString());

        var reused = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, reused.StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_refresh_token()
    {
        var client = _factory.CreateClient();
        var registered = await RegisterAsync(client, UniqueEmail());
        var refreshToken = registered.GetProperty("refreshToken").GetString();
        client.WithToken(registered.GetProperty("accessToken").GetString()!);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/logout", new { refreshToken })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken })).StatusCode);
    }

    [Fact]
    public async Task Profile_requires_authentication() =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync("/api/users/me")).StatusCode);

    [Fact]
    public async Task Tampered_token_is_rejected()
    {
        var token = TestTokens.Create("Admin", signingKey: "a-different-key-that-the-api-does-not-trust-12345");

        var response = await _factory.CreateClient().WithToken(token).GetAsync("/api/users/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Customers_cannot_use_admin_endpoints()
    {
        var client = _factory.CreateClient();
        var registered = await RegisterAsync(client, UniqueEmail());

        var response = await client.WithToken(registered.GetProperty("accessToken").GetString()!).GetAsync("/api/users");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Admin_can_list_users_and_promote_customer_to_manager()
    {
        var client = _factory.CreateClient();
        var customer = await RegisterAsync(client, UniqueEmail());
        var customerId = customer.GetProperty("user").GetProperty("id").GetString();
        var adminLogin = await client.PostAsJsonAsync("/api/auth/login", new { email = "admin@test.local", password = "Admin@12345" });
        client.WithToken((await ReadJsonAsync(adminLogin)).GetProperty("accessToken").GetString()!);

        var list = await client.GetAsync("/api/users?role=Customer&pageSize=5");
        var promoted = await client.PutAsJsonAsync($"/api/users/{customerId}/role", new { role = "StoreManager" });
        var invalidRole = await client.PutAsJsonAsync($"/api/users/{customerId}/role", new { role = "Root" });
        var missing = await client.GetAsync($"/api/users/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal("StoreManager", (await ReadJsonAsync(promoted)).GetProperty("role").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, invalidRole.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Health_endpoints_respond()
    {
        var client = _factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
    }

    [Fact]
    public async Task Responses_carry_security_and_correlation_headers()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Correlation-ID", "test-correlation-1");

        var response = await client.GetAsync("/health/live");

        Assert.Equal("test-correlation-1", response.Headers.GetValues("X-Correlation-ID").Single());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
    }
}

public class RateLimitTests : IClassFixture<RateLimitedIdentityApiFactory>
{
    private readonly RateLimitedIdentityApiFactory _factory;

    public RateLimitTests(RateLimitedIdentityApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Login_is_rate_limited()
    {
        var client = _factory.CreateClient();
        HttpResponseMessage? last = null;

        for (var i = 0; i < 3; i++)
        {
            last = await client.PostAsJsonAsync("/api/auth/login", new { email = "x@example.com", password = "Wrong@123" });
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, last!.StatusCode);
        Assert.Contains("TOO_MANY_REQUESTS", await last.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
