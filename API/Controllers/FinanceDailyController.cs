using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>What daily work tells the books: the connections, what was kept, the comparison, payments to confirm and batch hours. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceDailyController(FinanceDailyWork work, FinanceDailyChecks checks, FinanceBatchHoursService hours) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    [HttpGet("companies/{companyId:guid}/daily-work")]
    [Authorize(PermissionKeys.CanViewFinanceDailyWork)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceDailyAreaDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceDailyAreas(Guid companyId) => Answer(await work.Areas(companyId, Actor));

    [HttpPut("companies/{companyId:guid}/daily-work/{area}")]
    [Authorize(PermissionKeys.CanSwitchFinanceDailyWork)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SwitchFinanceDailyArea(Guid companyId, FinanceDailyArea area, [FromBody] SwitchFinanceDailyAreaRequest request) => Answer(await work.Switch(companyId, area, request, Actor));

    [HttpGet("companies/{companyId:guid}/daily-facts")]
    [Authorize(PermissionKeys.CanViewFinanceDailyWork)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceDailyFactDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceDailyFacts(Guid companyId, [FromQuery] FinanceDailyArea? area = null, [FromQuery] FinanceDailyStatus? status = null, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await work.List(companyId, area, status, searchQuery, page, pageSize, Actor));

    [HttpPost("companies/{companyId:guid}/daily-facts/{id:guid}/settle")]
    [Authorize(PermissionKeys.CanSettleFinanceDailyFact)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SettleFinanceDailyFact(Guid companyId, Guid id, [FromBody] SettleFinanceDailyFactRequest request) => Answer(await work.Settle(companyId, id, request, Actor));

    [HttpGet("companies/{companyId:guid}/daily-check")]
    [Authorize(PermissionKeys.CanViewFinanceDailyWork)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceDailyCheckDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceDailyCheck(Guid companyId) => Answer(await checks.Latest(companyId, Actor));

    [HttpPost("companies/{companyId:guid}/daily-check")]
    [Authorize(PermissionKeys.CanRunFinanceDailyCheck)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RunFinanceDailyCheck(Guid companyId) => Answer(await checks.Run(companyId, Actor));

    [HttpPost("companies/{companyId:guid}/daily-check/record")]
    [Authorize(PermissionKeys.CanRecordMissingFinanceFact)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RecordMissingFinanceFact(Guid companyId, [FromBody] RecordMissingFinanceFactRequest request) => Answer(await checks.Record(companyId, request, Actor));

    [HttpGet("companies/{companyId:guid}/daily-payments")]
    [Authorize(PermissionKeys.CanViewFinanceDailyWork)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceDailyPaymentDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceDailyPayments(Guid companyId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await work.Payments(companyId, page, pageSize, Actor));

    [HttpGet("companies/{companyId:guid}/daily-payments/bank-accounts")]
    [Authorize(PermissionKeys.CanConfirmFinancePaymentPaid)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceDailyBankAccountDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceDailyBankAccounts(Guid companyId) => Answer(await work.BankAccounts(companyId, Actor));

    [HttpPost("companies/{companyId:guid}/daily-payments/{id:guid}/confirm")]
    [Authorize(PermissionKeys.CanConfirmFinancePaymentPaid)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ConfirmFinanceDailyPayment(Guid companyId, Guid id, [FromBody] ConfirmFinancePaymentRequest request) => Answer(await work.ConfirmPaid(companyId, id, request, Actor));

    [HttpGet("companies/{companyId:guid}/batch-hours")]
    [Authorize(PermissionKeys.CanViewFinanceBatchHours)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceBatchHoursDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceBatchHours(Guid companyId, [FromQuery] FinanceDecision? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await hours.List(companyId, status, page, pageSize, Actor));

    [HttpGet("companies/{companyId:guid}/batch-hours/batches")]
    [Authorize(PermissionKeys.CanCreateFinanceBatchHours)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceProductionBatchDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceProductionBatches(Guid companyId, [FromQuery] string searchQuery = null) => Answer(await hours.Batches(companyId, searchQuery, Actor));

    [HttpGet("companies/{companyId:guid}/batch-hours/work-centres")]
    [Authorize(PermissionKeys.CanCreateFinanceBatchHours)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceWorkCentreDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceWorkCentres(Guid companyId) => Answer(await hours.WorkCentres(companyId, Actor));

    [HttpPost("companies/{companyId:guid}/batch-hours")]
    [Authorize(PermissionKeys.CanCreateFinanceBatchHours)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceBatchHours(Guid companyId, [FromBody] CreateFinanceBatchHoursRequest request) => Answer(await hours.Create(companyId, request, Actor));

    [HttpPost("companies/{companyId:guid}/batch-hours/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceBatchHours)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceBatchHours(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await hours.Decide(companyId, id, FinanceDecision.Approved, request, Actor));

    [HttpPost("companies/{companyId:guid}/batch-hours/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceBatchHours)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceBatchHours(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await hours.Decide(companyId, id, FinanceDecision.Rejected, request, Actor));
}
