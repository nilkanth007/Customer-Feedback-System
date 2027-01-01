using System.Globalization;
using HotChocolate;
using Microsoft.AspNetCore.WebUtilities;

namespace ApiGateway.GraphQL;

/// <summary>
/// Read-only GraphQL API for other systems, at <c>/api/graphql</c> on the gateway. Every call needs a login token
/// (<c>Authorization: Bearer ...</c>); feedback and dashboard data need a StoreManager or Admin login.
/// </summary>
public sealed class Query
{
    public const int MaxPageSize = 100;

    [GraphQLDescription("Active stores.")]
    public Task<IReadOnlyList<Store>> GetStores([Service] ServiceClient services, CancellationToken cancellationToken) =>
        services.GetAsync<IReadOnlyList<Store>>("feedback", "api/stores", cancellationToken);

    [GraphQLDescription("Feedback entries, newest first, with optional filters. Needs a StoreManager or Admin login.")]
    public Task<FeedbackPage> GetFeedback(
        [Service] ServiceClient services,
        Guid? storeId,
        FeedbackCategory? category,
        Sentiment? sentiment,
        int? minRating,
        int? maxRating,
        DateTime? fromUtc,
        DateTime? toUtc,
        int page = 1,
        [GraphQLDescription("1 to 100.")] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize < 1 || pageSize > MaxPageSize)
        {
            throw ServiceClient.Error($"page must be 1 or more and pageSize between 1 and {MaxPageSize}.", "BAD_REQUEST");
        }

        var query = new Dictionary<string, string?>
        {
            ["storeId"] = storeId?.ToString(),
            ["category"] = category?.ToString(),
            ["sentiment"] = sentiment?.ToString(),
            ["minRating"] = minRating?.ToString(CultureInfo.InvariantCulture),
            ["maxRating"] = maxRating?.ToString(CultureInfo.InvariantCulture),
            ["fromUtc"] = fromUtc?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            ["toUtc"] = toUtc?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            ["page"] = page.ToString(CultureInfo.InvariantCulture),
            ["pageSize"] = pageSize.ToString(CultureInfo.InvariantCulture),
        };
        return services.GetAsync<FeedbackPage>("feedback", QueryHelpers.AddQueryString("api/feedback", query), cancellationToken);
    }

    [GraphQLDescription("Dashboard figures for a period: KPIs with the change versus the previous period, the trend, categories, stores and recent negative feedback. Defaults to the last 30 days. Needs a StoreManager or Admin login.")]
    public Task<Dashboard> GetDashboard(
        [Service] ServiceClient services,
        DateOnly? from,
        DateOnly? to,
        Guid? storeId,
        TrendGranularity granularity = TrendGranularity.Daily,
        CancellationToken cancellationToken = default)
    {
        var query = new Dictionary<string, string?>
        {
            ["from"] = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["to"] = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["storeId"] = storeId?.ToString(),
            ["granularity"] = granularity.ToString(),
        };
        return services.GetAsync<Dashboard>("analytics", QueryHelpers.AddQueryString("api/analytics/dashboard", query), cancellationToken);
    }
}
