using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SHARED;

namespace API.Controllers;

/// <summary>What stock is worth, what each batch cost, and the rates that charge labour and overhead to batches. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceStockController(FinanceStockValues values, FinanceProductionRates rates) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>The value of stock on a day, place by place, beside the ledger accounts.</summary>
    [HttpGet("companies/{companyId:guid}/stock-value")]
    [Authorize(PermissionKeys.CanViewFinanceStockValue)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceStockValueDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceStockValue(Guid companyId, [FromQuery, BindRequired] DateOnly asOf) => Answer(await values.Value(companyId, asOf, Actor));

    /// <summary>The batches behind that value.</summary>
    [HttpGet("companies/{companyId:guid}/stock-value/batches")]
    [Authorize(PermissionKeys.CanViewFinanceStockValue)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceStockBatchDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceStockBatches(Guid companyId, [FromQuery, BindRequired] DateOnly asOf, [FromQuery] FinanceAccountRole? place = null,
        [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await values.Batches(companyId, asOf, place, searchQuery, page, pageSize, Actor));

    /// <summary>What one batch cost, what it was made from and where it is now.</summary>
    [HttpGet("companies/{companyId:guid}/stock-value/batches/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceStockValue)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceBatchCostDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceBatchCost(Guid companyId, Guid id) => Answer(await values.Batch(companyId, id, Actor));

    [HttpGet("companies/{companyId:guid}/stock-value/batches/{id:guid}/history")]
    [Authorize(PermissionKeys.CanViewFinanceStockValue)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceStockMoveDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceBatchHistory(Guid companyId, Guid id, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await values.History(companyId, id, page, pageSize, Actor));

    [HttpGet("companies/{companyId:guid}/production-rates")]
    [Authorize(PermissionKeys.CanViewFinanceProductionRates)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceProductionRateDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceProductionRates(Guid companyId, [FromQuery] FinanceDecision? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await rates.List(companyId, status, page, pageSize, Actor));

    [HttpPost("companies/{companyId:guid}/production-rates")]
    [Authorize(PermissionKeys.CanCreateFinanceProductionRate)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceProductionRate(Guid companyId, [FromBody] CreateFinanceProductionRateRequest request) => Answer(await rates.Create(companyId, request, Actor));

    [HttpPost("companies/{companyId:guid}/production-rates/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceProductionRate)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceProductionRate(Guid companyId, Guid id) => Answer(await rates.Decide(companyId, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("companies/{companyId:guid}/production-rates/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceProductionRate)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceProductionRate(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await rates.Decide(companyId, id, FinanceDecision.Rejected, request, Actor));
}
