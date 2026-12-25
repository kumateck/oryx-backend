using APP.Extensions;
using APP.Services.Shipping;
using APP.Utils;
using DOMAIN.Entities.Shipping;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>Finished goods Loading, Waybills &amp; Delivery, and Batch Substitution.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/shipping")]
[Tags("Shipping")]
public class ShippingController(ShippingService shipping) : ControllerBase
{
    /// <summary>Commercial transactions with packs still to load, before or after approval.</summary>
    [HttpGet("ready-for-loading")]
    [Authorize(PermissionKeys.CanViewFinishedGoodsShipping)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<ReadyForLoadingDto>))]
    public async Task<IResult> GetReadyForLoading([FromQuery] Guid? customerId = null) => TypedResults.Ok(await shipping.ReadyForLoading(customerId));

    [HttpGet("loading-records")]
    [Authorize(PermissionKeys.CanViewFinishedGoodsShipping)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<LoadingRecordDto>>))]
    public async Task<IResult> GetLoadingRecords([FromQuery] Guid? customerId = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        [FromQuery] string searchQuery = null) => TypedResults.Ok(await shipping.LoadingRecords(customerId, page, pageSize, searchQuery));

    /// <summary>Active users to name as loading supervisor, searched by name.</summary>
    [HttpGet("loading-supervisors")]
    [Authorize(PermissionKeys.CanLoadFinishedGoods)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<LoadingSupervisorDto>))]
    public async Task<IResult> GetLoadingSupervisors([FromQuery] string searchQuery = null) => TypedResults.Ok(await shipping.LoadingSupervisors(searchQuery));

    /// <summary>Complete Loading: records the loaded packs per line and generates the loading ref.</summary>
    [HttpPost("loading-records")]
    [Authorize(PermissionKeys.CanLoadFinishedGoods)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ShippingCreatedDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateLoadingRecord([FromBody] CreateLoadingRecordRequest request)
    {
        var result = await shipping.CreateLoadingRecord(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Unloads a vehicle that has not been dispatched, with the reason.</summary>
    [HttpPut("loading-records/{id:guid}/unload")]
    [Authorize(PermissionKeys.CanUnloadFinishedGoods)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UnloadLoadingRecord(Guid id, [FromBody] UnloadRequest request)
    {
        var result = await shipping.Unload(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    [HttpGet("waybills")]
    [Authorize(PermissionKeys.CanViewFinishedGoodsShipping)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<ShipmentWaybillDto>>))]
    public async Task<IResult> GetShipmentWaybills([FromQuery] Guid? customerId = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        [FromQuery] string searchQuery = null) => TypedResults.Ok(await shipping.Waybills(customerId, page, pageSize, searchQuery));

    /// <summary>Generate Waybill for a loading record.</summary>
    [HttpPost("waybills")]
    [Authorize(PermissionKeys.CanCreateWaybillForFgw)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ShippingCreatedDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> IssueShipmentWaybill([FromBody] IssueWaybillRequest request)
    {
        var result = await shipping.IssueWaybill(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Dispatch: issues the loaded packs from stock.</summary>
    [HttpPut("waybills/{id:guid}/dispatch")]
    [Authorize(PermissionKeys.CanDispatchFinishedGoods)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> DispatchShipmentWaybill(Guid id)
    {
        var result = await shipping.Dispatch(id);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Record POD.</summary>
    [HttpPut("waybills/{id:guid}/pod")]
    [Authorize(PermissionKeys.CanDeliverFinishedGoods)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> RecordShipmentPod(Guid id, [FromBody] RecordPodRequest request)
    {
        var result = await shipping.RecordPod(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    [HttpGet("batch-substitutions")]
    [Authorize(PermissionKeys.CanViewBatchSubstitutions)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<BatchSubstitutionDto>>))]
    public async Task<IResult> GetBatchSubstitutions([FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string searchQuery = null) =>
        TypedResults.Ok(await shipping.Substitutions(page, pageSize, searchQuery));

    /// <summary>Packing lists with batches that can still be swapped, and the eligible replacements.</summary>
    [HttpGet("batch-substitutions/candidates")]
    [Authorize(PermissionKeys.CanRequestBatchSubstitution)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<SubstitutablePackingListDto>))]
    public async Task<IResult> GetBatchSubstitutionCandidates([FromQuery] Guid? customerId = null) => TypedResults.Ok(await shipping.Substitutable(customerId));

    [HttpPost("batch-substitutions")]
    [Authorize(PermissionKeys.CanRequestBatchSubstitution)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ShippingCreatedDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> RequestBatchSubstitution([FromBody] RequestBatchSubstitution request)
    {
        var result = await shipping.RequestSubstitution(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpPut("batch-substitutions/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveBatchSubstitution)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> ApproveBatchSubstitution(Guid id, [FromBody] DecideBatchSubstitutionRequest request)
    {
        var result = await shipping.ApproveSubstitution(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    [HttpPut("batch-substitutions/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectBatchSubstitution)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> RejectBatchSubstitution(Guid id, [FromBody] DecideBatchSubstitutionRequest request)
    {
        var result = await shipping.RejectSubstitution(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
