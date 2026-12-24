using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>Closing a month: its checks, signatures, revaluation and reopening, and the end of a financial year. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceCloseController(FinanceClosing closing, FinanceRevaluation revaluation, FinanceYears years) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>Every financial year with its months, and the profit still to move.</summary>
    [HttpGet("companies/{companyId:guid}/close")]
    [Authorize(PermissionKeys.CanViewFinanceClose)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceCloseOverviewDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceClose(Guid companyId) => Answer(await closing.Overview(companyId, Actor));

    /// <summary>The checks of one month: as they are now while it is open, as they were once it is closed.</summary>
    [HttpGet("companies/{companyId:guid}/close/{periodId:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceClose)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceCloseMonthDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceCloseMonth(Guid companyId, Guid periodId) => Answer(await closing.Month(companyId, periodId, Today, Actor));

    [HttpPost("companies/{companyId:guid}/close/{periodId:guid}/signatures")]
    [Authorize(PermissionKeys.CanSignFinanceCloseTask)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SignFinanceCloseTask(Guid companyId, Guid periodId, [FromBody] SignFinanceCloseTaskRequest request) => Answer(await closing.Sign(companyId, periodId, request, Today, Actor));

    /// <summary>Closes the month. From then on nothing can be posted in it.</summary>
    [HttpPost("companies/{companyId:guid}/close/{periodId:guid}")]
    [Authorize(PermissionKeys.CanCloseFinancePeriod)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CloseFinancePeriod(Guid companyId, Guid periodId) => Answer(await closing.Close(companyId, periodId, Today, Actor));

    /// <summary>Asks to open the last closed month again. Another person decides.</summary>
    [HttpPost("companies/{companyId:guid}/close/{periodId:guid}/reopenings")]
    [Authorize(PermissionKeys.CanRequestFinancePeriodReopening)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RequestFinancePeriodReopening(Guid companyId, Guid periodId, [FromBody] ReopenFinancePeriodRequest request) => Answer(await closing.AskReopening(companyId, periodId, request, Actor));

    [HttpPost("companies/{companyId:guid}/close/reopenings/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinancePeriodReopening)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinancePeriodReopening(Guid companyId, Guid id) => Answer(await closing.DecideReopening(companyId, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("companies/{companyId:guid}/close/reopenings/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinancePeriodReopening)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinancePeriodReopening(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await closing.DecideReopening(companyId, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>What open balances in other currencies are worth at the rate of the last day of the month.</summary>
    [HttpGet("companies/{companyId:guid}/close/{periodId:guid}/revaluation")]
    [Authorize(PermissionKeys.CanViewFinanceClose)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceRevaluationDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceRevaluation(Guid companyId, Guid periodId) => Answer(await revaluation.Preview(companyId, periodId, Actor));

    [HttpPost("companies/{companyId:guid}/close/{periodId:guid}/revaluation")]
    [Authorize(PermissionKeys.CanPostFinanceRevaluation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PostFinanceRevaluation(Guid companyId, Guid periodId, [FromBody] PostFinanceRevaluationRequest request) => Answer(await revaluation.Post(companyId, periodId, request, Actor));

    /// <summary>Opens the twelve months of the next financial year, named by the year it starts in.</summary>
    [HttpPost("companies/{companyId:guid}/years/{year:int}")]
    [Authorize(PermissionKeys.CanOpenFinanceYear)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(int))]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> OpenFinanceYear(Guid companyId, int year) => Answer(await years.OpenNext(companyId, year, Actor));

    /// <summary>Prepares the entry that moves the profit of a closed year to retained earnings.</summary>
    [HttpPost("companies/{companyId:guid}/years/{year:int}/transfer")]
    [Authorize(PermissionKeys.CanPrepareFinanceYearTransfer)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PrepareFinanceYearTransfer(Guid companyId, int year) => Answer(await years.Transfer(companyId, year, Actor));
}
