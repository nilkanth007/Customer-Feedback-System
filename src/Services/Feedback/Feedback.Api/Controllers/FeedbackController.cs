using BuildingBlocks.Common.Pagination;
using BuildingBlocks.Common.Security;
using Feedback.Application.Contracts;
using Feedback.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Feedback.Api.Controllers;

/// <summary>Customer feedback submission and management.</summary>
[ApiController]
[Route("api/feedback")]
[Authorize]
[Produces("application/json")]
public sealed class FeedbackController : ControllerBase
{
    private readonly IFeedbackService _feedbackService;

    public FeedbackController(IFeedbackService feedbackService) => _feedbackService = feedbackService;

    /// <summary>Submits feedback for a store visit. Category and sentiment are assigned automatically.</summary>
    [HttpPost]
    [Authorize(Policy = Policies.CustomerOnly)]
    [ProducesResponseType<FeedbackDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<FeedbackDto>> Submit(SubmitFeedbackRequest request, CancellationToken cancellationToken)
    {
        var feedback = await _feedbackService.SubmitAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = feedback.Id }, feedback);
    }

    /// <summary>Searches all feedback (store managers and admins).</summary>
    [HttpGet]
    [Authorize(Policy = Policies.ManagerOrAdmin)]
    [ProducesResponseType<PagedResult<FeedbackDto>>(StatusCodes.Status200OK)]
    public Task<PagedResult<FeedbackDto>> Search([FromQuery] FeedbackListQuery query, CancellationToken cancellationToken) =>
        _feedbackService.SearchAsync(query, cancellationToken);

    /// <summary>Lists the signed-in customer's own feedback.</summary>
    [HttpGet("mine")]
    [ProducesResponseType<PagedResult<FeedbackDto>>(StatusCodes.Status200OK)]
    public Task<PagedResult<FeedbackDto>> Mine([FromQuery] int page = 1, [FromQuery] int pageSize = 10, CancellationToken cancellationToken = default) =>
        _feedbackService.GetMineAsync(page, pageSize, cancellationToken);

    /// <summary>Gets a single feedback entry (customers can only read their own).</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<FeedbackDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<FeedbackDto> GetById(Guid id, CancellationToken cancellationToken) =>
        _feedbackService.GetByIdAsync(id, cancellationToken);

    /// <summary>Overrides the automatically assigned category.</summary>
    [HttpPatch("{id:guid}/category")]
    [Authorize(Policy = Policies.ManagerOrAdmin)]
    [ProducesResponseType<FeedbackDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<FeedbackDto> Recategorize(Guid id, RecategorizeFeedbackRequest request, CancellationToken cancellationToken) =>
        _feedbackService.RecategorizeAsync(id, request, cancellationToken);
}
