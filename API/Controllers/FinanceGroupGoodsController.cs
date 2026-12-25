using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>Goods bought from another company of the group, and the batches the store received them as. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceGroupGoodsController(FinanceGroupGoods goods) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>The batches this company bought from its group, with the received batches linked to each.</summary>
    [HttpGet("companies/{companyId:guid}/group-goods")]
    [Authorize(PermissionKeys.CanViewFinanceGroupGoods)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceGroupGoodsDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceGroupGoods(Guid companyId, [FromQuery] bool open = false, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await goods.List(companyId, open, searchQuery, page, pageSize, Actor));

    /// <summary>The received batches that could be these goods.</summary>
    [HttpGet("companies/{companyId:guid}/group-goods/{lotId:guid}/received-batches")]
    [Authorize(PermissionKeys.CanLinkFinanceGroupGoods)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceReceivedBatchDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceReceivedBatches(Guid companyId, Guid lotId, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await goods.Received(companyId, lotId, searchQuery, page, pageSize, Actor));

    /// <summary>Says that a received batch is a batch bought from the group.</summary>
    [HttpPost("companies/{companyId:guid}/group-goods/{lotId:guid}/links")]
    [Authorize(PermissionKeys.CanLinkFinanceGroupGoods)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> LinkFinanceGroupGoods(Guid companyId, Guid lotId, [FromBody] LinkFinanceGroupGoodsRequest request) => Answer(await goods.Link(companyId, lotId, request, Actor));

    /// <summary>Takes a wrong link back with a reason.</summary>
    [HttpPost("companies/{companyId:guid}/group-goods/links/{id:guid}/undo")]
    [Authorize(PermissionKeys.CanUndoFinanceGroupGoodsLink)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UndoFinanceGroupGoodsLink(Guid companyId, Guid id, [FromBody] UndoFinanceGroupGoodsLinkRequest request) => Answer(await goods.Undo(companyId, id, request, Actor));
}
