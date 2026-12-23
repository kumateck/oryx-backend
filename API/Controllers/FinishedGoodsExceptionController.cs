using APP.Extensions;
using APP.Services.FinishedGoods;
using APP.Utils;
using DOMAIN.Entities.FinishedGoods;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>Returns, recalls, rework and other finished goods exceptions, held in restricted stock until they are decided.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finished-goods-exceptions")]
[Tags("FinishedGoods")]
public class FinishedGoodsExceptionController(FinishedGoodsExceptions exceptions) : ControllerBase
{
    /// <summary>The records, newest first. `open` keeps those with packs still on site (true) or finished ones (false).</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewFinishedGoodsExceptions)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<FinishedGoodsExceptionDto>>))]
    public async Task<IResult> GetFinishedGoodsExceptions([FromQuery] FinishedGoodsExceptionType? type = null, [FromQuery] bool? open = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        [FromQuery] string searchQuery = null) => TypedResults.Ok(await exceptions.List(type, open, page, pageSize, searchQuery));

    [HttpGet("{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinishedGoodsExceptions)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinishedGoodsExceptionDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinishedGoodsException(Guid id) => Found(await exceptions.Get(id));

    /// <summary>Batches the store has received, by batch number.</summary>
    [HttpGet("batches")]
    [Authorize(PermissionKeys.CanViewFinishedGoodsExceptions)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<ExceptionBatchDto>))]
    public async Task<IResult> GetExceptionBatches([FromQuery] string searchQuery = null) => TypedResults.Ok(await exceptions.Batches(searchQuery));

    /// <summary>Everything about one batch: stock, waybills, the customers who have it, exceptions and customer transfers.</summary>
    [HttpGet("batches/{batchId:guid}")]
    [Authorize(PermissionKeys.CanViewFinishedGoodsExceptions)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ExceptionBatchHistoryDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetExceptionBatch(Guid batchId) => Found(await exceptions.History(batchId));

    [HttpPost]
    [Authorize(PermissionKeys.CanLogFinishedGoodsException)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> LogFinishedGoodsException([FromBody] LogFinishedGoodsExceptionRequest request) => Found(await exceptions.Log(request));

    [HttpPut("{id:guid}/cancel")]
    [Authorize(PermissionKeys.CanCancelFinishedGoodsException)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IResult> CancelFinishedGoodsException(Guid id, [FromBody] CancelExceptionRequest request) => Done(await exceptions.Cancel(id, request));

    [HttpPut("{id:guid}/repackage")]
    [Authorize(PermissionKeys.CanSendExceptionForRepackaging)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IResult> RepackageFinishedGoodsException(Guid id, [FromBody] SendExceptionToDepartmentRequest request) => Done(await exceptions.Repackage(id, request));

    [HttpPut("{id:guid}/rework")]
    [Authorize(PermissionKeys.CanAuthorizeExceptionRework)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IResult> ReworkFinishedGoodsException(Guid id, [FromBody] SendExceptionToDepartmentRequest request) => Done(await exceptions.Rework(id, request));

    [HttpPut("{id:guid}/destroy")]
    [Authorize(PermissionKeys.CanDestroyExceptionGoods)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IResult> DestroyFinishedGoodsException(Guid id, [FromBody] DestroyExceptionRequest request) => Done(await exceptions.Destroy(id, request));

    /// <summary>A customer's repackaged or reworked packs, ready to load together.</summary>
    [HttpGet("ready")]
    [Authorize(PermissionKeys.CanLoadFinishedGoods)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinishedGoodsExceptionDto>))]
    public async Task<IResult> GetReadyExceptions([FromQuery] Guid customerId) => TypedResults.Ok(await exceptions.Ready(customerId));

    [HttpGet("shipments")]
    [Authorize(PermissionKeys.CanViewFinishedGoodsExceptions)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<ReturnedGoodsShipmentDto>>))]
    public async Task<IResult> GetReturnedGoodsShipments([FromQuery] ReturnedGoodsShipmentStatus? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string searchQuery = null) =>
        TypedResults.Ok(await exceptions.Shipments(status, page, pageSize, searchQuery));

    [HttpPost("shipments")]
    [Authorize(PermissionKeys.CanLoadFinishedGoods)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> LoadReturnedGoods([FromBody] LoadReturnedGoodsRequest request) => Found(await exceptions.Load(request));

    [HttpPut("shipments/{id:guid}/unload")]
    [Authorize(PermissionKeys.CanUnloadFinishedGoods)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IResult> UnloadReturnedGoods(Guid id, [FromBody] UnloadReturnedGoodsRequest request) => Done(await exceptions.Unload(id, request));

    [HttpPut("shipments/{id:guid}/dispatch")]
    [Authorize(PermissionKeys.CanDispatchFinishedGoods)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IResult> DispatchReturnedGoods(Guid id) => Done(await exceptions.Dispatch(id));

    [HttpPut("shipments/{id:guid}/deliver")]
    [Authorize(PermissionKeys.CanDeliverFinishedGoods)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IResult> DeliverReturnedGoods(Guid id, [FromBody] DeliverReturnedGoodsRequest request) => Done(await exceptions.Deliver(id, request));

    private static IResult Found<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    private static IResult Done(Result result) => result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
}
