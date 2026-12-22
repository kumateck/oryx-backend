using APP.Extensions;
using APP.Services.Costing;
using APP.Utils;
using DOMAIN.Entities.Costing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

/// <summary>The landed cost of supplier invoices and of the material batches received on them, in US dollars.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/costing")]
[Tags("Costing")]
public class LandedCostController(LandedCostService costs) : ControllerBase
{
    private Guid? Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : null;

    /// <summary>Supplier invoices ready to be costed.</summary>
    [HttpGet("landed-costs/pending")]
    [Authorize(PermissionKeys.CanViewLandedCosts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<LandedCostPendingDto>>))]
    public async Task<IResult> GetPendingLandedCosts([FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string searchQuery = null) =>
        TypedResults.Ok(await costs.Pending(page, pageSize, searchQuery));

    [HttpGet("landed-costs")]
    [Authorize(PermissionKeys.CanViewLandedCosts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<LandedCostSummaryDto>>))]
    public async Task<IResult> GetLandedCosts([FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string searchQuery = null) =>
        TypedResults.Ok(await costs.List(page, pageSize, searchQuery));

    [HttpGet("landed-costs/{id:guid}")]
    [Authorize(PermissionKeys.CanViewLandedCosts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(LandedCostDetailDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetLandedCost(Guid id)
    {
        var result = await costs.Get(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Works a landed cost out without saving it.</summary>
    [HttpPost("landed-costs/preview")]
    [Authorize(PermissionKeys.CanPostLandedCost)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(LandedCostDetailDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> PreviewLandedCost([FromBody] LandedCostRequest request)
    {
        var result = await costs.Preview(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpPost("landed-costs")]
    [Authorize(PermissionKeys.CanPostLandedCost)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PostLandedCost([FromBody] LandedCostRequest request)
    {
        if (Actor is not { } actor) return TypedResults.Unauthorized();
        var result = await costs.Post(request, actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Shares out the charges added to the billing sheet since the invoice was costed.</summary>
    [HttpPost("landed-costs/{id:guid}/top-ups")]
    [Authorize(PermissionKeys.CanPostLandedCostTopUp)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PostLandedCostTopUp(Guid id, [FromBody] PostLandedCostTopUpRequest request)
    {
        if (Actor is not { } actor) return TypedResults.Unauthorized();
        var result = await costs.PostTopUp(id, request, actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpPost("landed-costs/{id:guid}/cancel")]
    [Authorize(PermissionKeys.CanCancelLandedCost)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CancelLandedCost(Guid id, [FromBody] CancelLandedCostRequest request)
    {
        if (Actor is not { } actor) return TypedResults.Unauthorized();
        var result = await costs.Cancel(id, request, actor);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>What one unit of a material batch cost, searched by batch number or material.</summary>
    [HttpGet("material-batch-costs")]
    [Authorize(PermissionKeys.CanViewMaterialBatchCosts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<MaterialBatchCostDto>>))]
    public async Task<IResult> GetMaterialBatchCosts([FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string searchQuery = null) =>
        TypedResults.Ok(await costs.BatchCosts(page, pageSize, searchQuery));

    /// <summary>The raw and packaging materials costed in a month, by batch, and the top-ups posted in it.</summary>
    [HttpGet("material-cost-schedule")]
    [Authorize(PermissionKeys.CanViewMaterialCostSchedule)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(MaterialCostScheduleDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetMaterialCostSchedule([FromQuery] int year, [FromQuery] int month)
    {
        var result = await costs.MaterialSchedule(year, month);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>What the materials used in production in a month cost, by product.</summary>
    [HttpGet("product-costing-schedule")]
    [Authorize(PermissionKeys.CanViewProductCostingSchedule)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ProductCostingScheduleDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetProductCostingSchedule([FromQuery] int year, [FromQuery] int month)
    {
        var result = await costs.ProductSchedule(year, month);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>The free zones fee per sea container, latest start date first.</summary>
    [HttpGet("free-zones-rates")]
    [Authorize(PermissionKeys.CanViewLandedCosts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FreeZonesRateDto>))]
    public async Task<IResult> GetFreeZonesRates() => TypedResults.Ok(await costs.FreeZonesRates());

    [HttpPost("free-zones-rates")]
    [Authorize(PermissionKeys.CanSetFreeZonesRate)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SetFreeZonesRate([FromBody] SetFreeZonesRateRequest request)
    {
        if (Actor is not { } actor) return TypedResults.Unauthorized();
        var result = await costs.SetFreeZonesRate(request, actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }
}
