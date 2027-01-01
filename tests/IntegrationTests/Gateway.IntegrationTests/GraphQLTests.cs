using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using IntegrationTests.Common;

namespace Gateway.IntegrationTests;

/// <summary>Plays the Feedback and Analytics services: answers by path and records what the gateway asked.</summary>
public sealed class FakeServices : HttpMessageHandler
{
    public List<HttpRequestMessage> Requests { get; } = [];

    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        var path = request.RequestUri!.AbsolutePath;
        var body = path switch
        {
            "/api/stores" => """[{"id":"11111111-0000-0000-0000-000000000001","code":"DTM","name":"Downtown Market","city":"Pune"}]""",
            "/api/feedback" => """
                {"items":[{"id":"22222222-0000-0000-0000-000000000001","customerId":"33333333-0000-0000-0000-000000000001",
                  "storeId":"11111111-0000-0000-0000-000000000001","storeName":"Downtown Market","rating":2,
                  "comment":"The washroom was dirty.","channel":"InStore","visitDate":"2026-12-20","category":"Cleanliness",
                  "categorySource":"Automatic","sentiment":"Negative","sentimentScore":-0.62,"createdAtUtc":"2026-12-20T10:15:00Z","updatedAtUtc":null}],
                 "page":1,"pageSize":5,"totalCount":1,"totalPages":1,"hasNextPage":false,"hasPreviousPage":false}
                """,
            "/api/analytics/dashboard" => """
                {"summary":{"period":{"from":"2026-12-01","to":"2026-12-30","days":30},
                  "current":{"totalFeedback":120,"averageRating":3.9,"csatPercent":71.5,"positivePercent":60,"neutralPercent":20,"negativePercent":20,
                    "ratingDistribution":[{"rating":5,"count":50}]},
                  "previous":{"totalFeedback":100,"averageRating":3.7,"csatPercent":65,"positivePercent":55,"neutralPercent":20,"negativePercent":25,"ratingDistribution":[]},
                  "change":{"totalFeedbackChangePercent":20,"averageRatingChange":0.2,"csatChange":6.5,"negativePercentChange":-5}},
                 "trend":[{"periodStart":"2026-12-01","count":4,"averageRating":4,"csatPercent":75,"positive":3,"neutral":1,"negative":0}],
                 "categories":[{"category":"Cleanliness","count":10,"percent":8.3,"averageRating":2.1,"negativePercent":70,"changePercent":null}],
                 "stores":[{"storeId":"11111111-0000-0000-0000-000000000001","storeName":"Downtown Market","count":40,"averageRating":3.8,"csatPercent":70,"negativePercent":22}],
                 "recentNegative":[],"generatedAtUtc":"2026-12-30T12:00:00Z"}
                """,
            _ => "{}",
        };
        var response = new HttpResponseMessage(Status)
        {
            Content = new StringContent(Status == HttpStatusCode.OK ? body : """{"detail":"Not allowed"}""", Encoding.UTF8, "application/json"),
        };
        return Task.FromResult(response);
    }
}

public sealed class GraphQLTests
{
    private static async Task<JsonElement> Query(HttpClient client, string query)
    {
        using var response = await client.PostAsJsonAsync("/api/graphql", new { query });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).Clone();
    }

    private static HttpClient ManagerClient(GatewayFactory factory) => factory.CreateClient().WithToken(TestTokens.Create("StoreManager"));

    [Fact]
    public async Task The_graphql_api_requires_a_login()
    {
        await using var factory = new GatewayFactory(services: new FakeServices());
        using var response = await factory.CreateClient().PostAsJsonAsync("/api/graphql", new { query = "{ stores { name } }" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Stores_are_read_from_the_feedback_service_with_the_callers_token()
    {
        var services = new FakeServices();
        await using var factory = new GatewayFactory(services: services);
        var token = TestTokens.Create("StoreManager");

        var result = await Query(factory.CreateClient().WithToken(token), "{ stores { id code name city } }");

        var store = result.GetProperty("data").GetProperty("stores")[0];
        Assert.Equal("Downtown Market", store.GetProperty("name").GetString());
        Assert.Equal("Pune", store.GetProperty("city").GetString());
        var request = Assert.Single(services.Requests);
        Assert.Equal("http://127.0.0.1:9/api/stores", request.RequestUri!.ToString());
        Assert.Equal($"Bearer {token}", request.Headers.Authorization!.ToString());
    }

    [Fact]
    public async Task Feedback_filters_are_passed_on_and_the_customer_is_not_exposed()
    {
        var services = new FakeServices();
        await using var factory = new GatewayFactory(services: services);

        var result = await Query(ManagerClient(factory),
            "{ feedback(category: CLEANLINESS, sentiment: NEGATIVE, minRating: 1, pageSize: 5) { totalCount page pageSize items { storeName rating comment category sentiment channel visitDate } } }");

        var page = result.GetProperty("data").GetProperty("feedback");
        Assert.Equal(1, page.GetProperty("totalCount").GetInt32());
        var item = page.GetProperty("items")[0];
        Assert.Equal("CLEANLINESS", item.GetProperty("category").GetString());
        Assert.Equal("NEGATIVE", item.GetProperty("sentiment").GetString());
        Assert.Equal("IN_STORE", item.GetProperty("channel").GetString());
        Assert.Equal("2026-12-20", item.GetProperty("visitDate").GetString());
        var query = Assert.Single(services.Requests).RequestUri!.Query;
        Assert.Contains("category=Cleanliness", query, StringComparison.Ordinal);
        Assert.Contains("sentiment=Negative", query, StringComparison.Ordinal);
        Assert.Contains("minRating=1", query, StringComparison.Ordinal);
        Assert.Contains("pageSize=5", query, StringComparison.Ordinal);

        // Asking for the customer's id is an invalid query (400): it is not part of the schema.
        using var invalid = await ManagerClient(factory).PostAsJsonAsync("/api/graphql", new { query = "{ feedback { items { customerId } } }" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Contains("customerId", await invalid.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_dashboard_is_read_from_the_analytics_service()
    {
        var services = new FakeServices();
        await using var factory = new GatewayFactory(services: services);

        var result = await Query(ManagerClient(factory),
            "{ dashboard(from: \"2026-12-01\", to: \"2026-12-30\", granularity: WEEKLY) { summary { current { totalFeedback csatPercent } change { csatChange } } trend { periodStart count } categories { category negativePercent } stores { storeName csatPercent } } }");

        var dashboard = result.GetProperty("data").GetProperty("dashboard");
        Assert.Equal(120, dashboard.GetProperty("summary").GetProperty("current").GetProperty("totalFeedback").GetInt32());
        Assert.Equal(71.5m, dashboard.GetProperty("summary").GetProperty("current").GetProperty("csatPercent").GetDecimal());
        Assert.Equal(6.5m, dashboard.GetProperty("summary").GetProperty("change").GetProperty("csatChange").GetDecimal());
        Assert.Equal("Downtown Market", dashboard.GetProperty("stores")[0].GetProperty("storeName").GetString());
        var uri = Assert.Single(services.Requests).RequestUri!;
        Assert.Equal("/api/analytics/dashboard", uri.AbsolutePath);
        Assert.Contains("from=2026-12-01", uri.Query, StringComparison.Ordinal);
        Assert.Contains("granularity=Weekly", uri.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_role_the_service_refuses_becomes_a_forbidden_error()
    {
        var services = new FakeServices { Status = HttpStatusCode.Forbidden };
        await using var factory = new GatewayFactory(services: services);

        var result = await Query(factory.CreateClient().WithToken(TestTokens.Create("Customer")), "{ dashboard { summary { current { totalFeedback } } } }");

        var error = result.GetProperty("errors")[0];
        Assert.Equal("FORBIDDEN", error.GetProperty("extensions").GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_page_size_above_the_limit_is_refused_without_calling_the_service()
    {
        var services = new FakeServices();
        await using var factory = new GatewayFactory(services: services);

        var result = await Query(ManagerClient(factory), "{ feedback(pageSize: 500) { totalCount } }");

        Assert.Equal("BAD_REQUEST", result.GetProperty("errors")[0].GetProperty("extensions").GetProperty("code").GetString());
        Assert.Empty(services.Requests);
    }

    [Fact]
    public async Task An_unreachable_service_becomes_a_service_unavailable_error()
    {
        await using var factory = new GatewayFactory();

        var result = await Query(ManagerClient(factory), "{ stores { name } }");

        Assert.Equal("SERVICE_UNAVAILABLE", result.GetProperty("errors")[0].GetProperty("extensions").GetProperty("code").GetString());
    }
}
