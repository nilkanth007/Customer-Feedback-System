using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IntegrationTests.Common;

namespace Feedback.IntegrationTests;

public sealed class FeedbackApiFactory : ApiFactory<Program>;

public class FeedbackApiTests : IClassFixture<FeedbackApiFactory>
{
    private const string StoreId = "11111111-0000-0000-0000-000000000001";
    private readonly FeedbackApiFactory _factory;

    public FeedbackApiTests(FeedbackApiFactory factory) => _factory = factory;

    private HttpClient Client(string role, Guid? userId = null) => _factory.CreateClient().WithToken(TestTokens.Create(role, userId));

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    [Fact]
    public async Task Customer_submits_feedback_and_sees_it_in_history()
    {
        var customer = Client("Customer");

        var created = await customer.PostAsJsonAsync("/api/feedback", new
        {
            storeId = StoreId, rating = 2, comment = "The queue at checkout was very long <script>alert(1)</script>", channel = "InStore",
        });
        var body = await JsonAsync(created);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.NotNull(created.Headers.Location);
        Assert.Equal("CheckoutWaitTime", body.GetProperty("category").GetString());
        Assert.Equal("Negative", body.GetProperty("sentiment").GetString());
        Assert.DoesNotContain("script", body.GetProperty("comment").GetString(), StringComparison.OrdinalIgnoreCase);

        var mine = await JsonAsync(await customer.GetAsync("/api/feedback/mine"));
        Assert.Equal(1, mine.GetProperty("totalCount").GetInt32());

        var byId = await customer.GetAsync(created.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, byId.StatusCode);
    }

    [Fact]
    public async Task Customers_cannot_read_other_customers_feedback()
    {
        var created = await Client("Customer").PostAsJsonAsync("/api/feedback", new { storeId = StoreId, rating = 5, channel = "Online" });
        var id = (await JsonAsync(created)).GetProperty("id").GetString();

        var response = await Client("Customer").GetAsync($"/api/feedback/{id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("{\"storeId\":\"11111111-0000-0000-0000-000000000001\",\"rating\":7,\"channel\":\"InStore\"}", "Rating")]
    [InlineData("{\"storeId\":\"11111111-0000-0000-0000-000000000001\",\"rating\":1,\"channel\":\"InStore\"}", "Comment")]
    [InlineData("{\"storeId\":\"00000000-0000-0000-0000-000000000099\",\"rating\":4,\"channel\":\"InStore\"}", "StoreId")]
    [InlineData("{\"rating\":4,\"channel\":\"InStore\"}", "$")]
    public async Task Invalid_submissions_are_rejected(string json, string field)
    {
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await Client("Customer").PostAsync("/api/feedback", content);
        var body = await JsonAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", body.GetProperty("errorCode").GetString());
        Assert.Contains(body.GetProperty("errors").EnumerateObject(), p => p.Name.StartsWith(field, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Managers_cannot_submit_and_customers_cannot_search()
    {
        var managerSubmit = await Client("StoreManager").PostAsJsonAsync("/api/feedback", new { storeId = StoreId, rating = 5, channel = "Online" });
        var customerSearch = await Client("Customer").GetAsync("/api/feedback");
        var anonymous = await _factory.CreateClient().GetAsync("/api/stores");

        Assert.Equal(HttpStatusCode.Forbidden, managerSubmit.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, customerSearch.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    [Fact]
    public async Task Manager_searches_and_recategorizes_feedback()
    {
        var created = await Client("Customer").PostAsJsonAsync("/api/feedback", new { storeId = StoreId, rating = 3, comment = "Average visit", channel = "InStore" });
        var id = (await JsonAsync(created)).GetProperty("id").GetString();
        var manager = Client("StoreManager");

        var search = await manager.GetAsync($"/api/feedback?storeId={StoreId}&minRating=1&maxRating=5&sortBy=rating&pageSize=50");
        var patched = await manager.PatchAsJsonAsync($"/api/feedback/{id}/category", new { category = "Pricing" });
        var invalidQuery = await manager.GetAsync("/api/feedback?pageSize=1000&sortBy=name");

        Assert.Equal(HttpStatusCode.OK, search.StatusCode);
        Assert.True((await JsonAsync(search)).GetProperty("totalCount").GetInt32() >= 1);
        var updated = await JsonAsync(patched);
        Assert.Equal("Pricing", updated.GetProperty("category").GetString());
        Assert.Equal("Manual", updated.GetProperty("categorySource").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, invalidQuery.StatusCode);
    }

    [Fact]
    public async Task Reference_data_is_available()
    {
        var stores = await JsonAsync(await Client("Customer").GetAsync("/api/stores"));
        var lookups = await JsonAsync(await _factory.CreateClient().GetAsync("/api/lookups"));

        Assert.Equal(5, stores.GetArrayLength());
        Assert.Equal(7, lookups.GetProperty("categories").GetArrayLength());
    }

    [Fact]
    public async Task Unknown_feedback_returns_problem_details_404()
    {
        var response = await Client("Admin").GetAsync($"/api/feedback/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("NOT_FOUND", (await JsonAsync(response)).GetProperty("errorCode").GetString());
    }
}
