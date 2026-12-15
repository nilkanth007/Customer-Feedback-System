using System.Net;
using System.Text.Json;
using BuildingBlocks.Common.Messaging;
using BuildingBlocks.Contracts;
using IntegrationTests.Common;
using Microsoft.Extensions.DependencyInjection;

namespace Analytics.IntegrationTests;

public sealed class AnalyticsApiFactory : ApiFactory<Program>;

public class AnalyticsApiTests : IClassFixture<AnalyticsApiFactory>
{
    private readonly AnalyticsApiFactory _factory;

    public AnalyticsApiTests(AnalyticsApiFactory factory) => _factory = factory;

    private HttpClient Client(string role) => _factory.CreateClient().WithToken(TestTokens.Create(role));

    [Fact]
    public async Task Dashboard_reflects_consumed_feedback_events()
    {
        var storeId = Guid.NewGuid();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var consumer = scope.ServiceProvider.GetRequiredService<IIntegrationEventConsumer<FeedbackSubmittedEvent>>();
            await consumer.HandleAsync(new FeedbackSubmittedEvent
            {
                FeedbackId = Guid.NewGuid(), StoreId = storeId, StoreName = "Integration Store", Rating = 1, Category = "Cleanliness",
                Sentiment = "Negative", SentimentScore = -0.8m, CommentExcerpt = "Dirty floor", SubmittedAtUtc = DateTime.UtcNow,
            }, CancellationToken.None);
        }

        var response = await Client("StoreManager").GetAsync($"/api/analytics/dashboard?storeId={storeId}&granularity=Weekly");
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, body.GetProperty("summary").GetProperty("current").GetProperty("totalFeedback").GetInt32());
        Assert.Equal("Cleanliness", body.GetProperty("categories")[0].GetProperty("category").GetString());
        Assert.Equal("Dirty floor", body.GetProperty("recentNegative")[0].GetProperty("commentExcerpt").GetString());
    }

    [Theory]
    [InlineData("/api/analytics/summary")]
    [InlineData("/api/analytics/trends?granularity=Monthly")]
    [InlineData("/api/analytics/categories")]
    [InlineData("/api/analytics/stores")]
    [InlineData("/api/analytics/recent-negative?take=5")]
    public async Task Report_endpoints_are_available_to_managers(string url) =>
        Assert.Equal(HttpStatusCode.OK, (await Client("Admin").GetAsync(url)).StatusCode);

    [Fact]
    public async Task Customers_and_anonymous_users_are_rejected()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await Client("Customer").GetAsync("/api/analytics/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync("/api/analytics/dashboard")).StatusCode);
    }

    [Theory]
    [InlineData("/api/analytics/summary?from=2026-12-10&to=2026-12-01")]
    [InlineData("/api/analytics/summary?from=2020-01-01&to=2026-01-01")]
    [InlineData("/api/analytics/trends?granularity=Hourly")]
    public async Task Invalid_filters_return_400(string url) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Client("StoreManager").GetAsync(url)).StatusCode);
}
