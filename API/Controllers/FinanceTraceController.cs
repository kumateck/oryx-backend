using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SHARED;

namespace API.Controllers;

/// <summary>Follows goods from customer to supplier and back, shows what a recall reaches, and what batches earn. It only reads. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceTraceController(FinanceTrace trace, FinanceBatchProfit profit) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>The invoices or batches a trace can start from.</summary>
    [HttpGet("companies/{companyId:guid}/trace")]
    [Authorize(PermissionKeys.CanViewFinanceTrace)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceTraceStartDto>>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceTraceStarts(Guid companyId, [FromQuery] FinanceTraceKind kind = FinanceTraceKind.Sale, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await trace.Starts(companyId, kind, searchQuery, page, pageSize, Actor));

    /// <summary>One invoice, batch or other entry about goods, with everything it came from and went to.</summary>
    [HttpGet("companies/{companyId:guid}/trace/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceTrace)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceTraceDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceTrace(Guid companyId, Guid id) => Answer(await trace.Of(companyId, id, Actor));

    /// <summary>The batches a recall can start from.</summary>
    [HttpGet("companies/{companyId:guid}/recall-value")]
    [Authorize(PermissionKeys.CanViewFinanceRecallValue)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceTraceStartDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceRecallBatches(Guid companyId, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await trace.Starts(companyId, FinanceTraceKind.Batch, searchQuery, page, pageSize, Actor));

    /// <summary>What a recall of a batch reaches on a day: in stock, in production, sold and owed, by customer.</summary>
    [HttpGet("companies/{companyId:guid}/recall-value/{batchId:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceRecallValue)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceRecallDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceRecallValue(Guid companyId, Guid batchId, [FromQuery, BindRequired] DateOnly asOf) => Answer(await trace.Recall(companyId, batchId, asOf, Actor));

    /// <summary>What all batches earned between two days, beside the ledger accounts.</summary>
    [HttpGet("companies/{companyId:guid}/batch-profit")]
    [Authorize(PermissionKeys.CanViewFinanceBatchProfit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceProfitDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceBatchProfit(Guid companyId, [FromQuery, BindRequired] DateOnly from, [FromQuery, BindRequired] DateOnly to) => Answer(await profit.Total(companyId, from, to, Actor));

    /// <summary>The batches or products behind that total.</summary>
    [HttpGet("companies/{companyId:guid}/batch-profit/rows")]
    [Authorize(PermissionKeys.CanViewFinanceBatchProfit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceProfitRowDto>>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceBatchProfitRows(Guid companyId, [FromQuery, BindRequired] DateOnly from, [FromQuery, BindRequired] DateOnly to, [FromQuery] FinanceProfitBy by = FinanceProfitBy.Batch,
        [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await profit.Rows(companyId, from, to, by, searchQuery, page, pageSize, Actor));
}
