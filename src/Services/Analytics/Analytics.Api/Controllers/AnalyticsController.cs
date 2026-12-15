using Analytics.Application.Contracts;
using Analytics.Application.Services;
using BuildingBlocks.Common.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Analytics.Api.Controllers;

/// <summary>Customer-satisfaction reporting for store managers.</summary>
[ApiController]
[Route("api/analytics")]
[Authorize(Policy = Policies.ManagerOrAdmin)]
[Produces("application/json")]
public sealed class AnalyticsController : ControllerBase
{
    private readonly IAnalyticsQueryService _analytics;

    public AnalyticsController(IAnalyticsQueryService analytics) => _analytics = analytics;

    /// <summary>All data for the manager landing page (KPIs, trend, categories, stores, recent negative feedback).</summary>
    [HttpGet("dashboard")]
    [ProducesResponseType<DashboardDto>(StatusCodes.Status200OK)]
    public Task<DashboardDto> Dashboard([FromQuery] TrendFilter filter, CancellationToken cancellationToken) =>
        _analytics.GetDashboardAsync(filter, cancellationToken);

    /// <summary>KPI summary with comparison to the previous period.</summary>
    [HttpGet("summary")]
    [ProducesResponseType<DashboardSummaryDto>(StatusCodes.Status200OK)]
    public Task<DashboardSummaryDto> Summary([FromQuery] AnalyticsFilter filter, CancellationToken cancellationToken) =>
        _analytics.GetSummaryAsync(filter, cancellationToken);

    /// <summary>Satisfaction trend by day, week or month.</summary>
    [HttpGet("trends")]
    [ProducesResponseType<IReadOnlyList<TrendPointDto>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<TrendPointDto>> Trends([FromQuery] TrendFilter filter, CancellationToken cancellationToken) =>
        _analytics.GetTrendAsync(filter, cancellationToken);

    /// <summary>Feedback volume, rating and negativity per category.</summary>
    [HttpGet("categories")]
    [ProducesResponseType<IReadOnlyList<CategoryBreakdownDto>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<CategoryBreakdownDto>> Categories([FromQuery] AnalyticsFilter filter, CancellationToken cancellationToken) =>
        _analytics.GetCategoryBreakdownAsync(filter, cancellationToken);

    /// <summary>Store comparison ranked by CSAT.</summary>
    [HttpGet("stores")]
    [ProducesResponseType<IReadOnlyList<StorePerformanceDto>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<StorePerformanceDto>> Stores([FromQuery] AnalyticsFilter filter, CancellationToken cancellationToken) =>
        _analytics.GetStorePerformanceAsync(filter, cancellationToken);

    /// <summary>Most recent negative feedback that may need follow-up.</summary>
    [HttpGet("recent-negative")]
    [ProducesResponseType<IReadOnlyList<RecentFeedbackDto>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<RecentFeedbackDto>> RecentNegative([FromQuery] int take = 10, [FromQuery] Guid? storeId = null, CancellationToken cancellationToken = default) =>
        _analytics.GetRecentNegativeAsync(take, storeId, cancellationToken);
}
