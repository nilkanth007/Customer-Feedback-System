using Feedback.Application.Contracts;
using Feedback.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Feedback.Api.Controllers;

/// <summary>Reference data used by the feedback form and dashboard filters.</summary>
[ApiController]
[Route("api")]
[Produces("application/json")]
public sealed class StoresController : ControllerBase
{
    private readonly IStoreService _storeService;

    public StoresController(IStoreService storeService) => _storeService = storeService;

    /// <summary>Active stores (cached in memory).</summary>
    [HttpGet("stores")]
    [Authorize]
    [ProducesResponseType<IReadOnlyList<StoreDto>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<StoreDto>> GetStores(CancellationToken cancellationToken) =>
        _storeService.GetActiveStoresAsync(cancellationToken);

    /// <summary>Feedback categories, channels and sentiments.</summary>
    [HttpGet("lookups")]
    [AllowAnonymous]
    [ResponseCache(Duration = 3600)]
    [ProducesResponseType<LookupsDto>(StatusCodes.Status200OK)]
    public LookupsDto GetLookups() => _storeService.GetLookups();
}
