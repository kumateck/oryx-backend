using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SHARED;

namespace API.Controllers;

/// <summary>Yearly budgets, forecasts, moves of budget, the comparison with the ledger, and the rules of the budget check. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceBudgetsController(FinanceBudgets budgets, FinanceBudgetFigures figures, FinanceBudgetControl control) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>The versions of the yearly budgets, and the forecasts.</summary>
    [HttpGet("companies/{companyId:guid}/budgets")]
    [Authorize(PermissionKeys.CanViewFinanceBudgets)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceBudgetSummaryDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceBudgets(Guid companyId, [FromQuery] int? year = null, [FromQuery] FinanceBudgetKind? kind = null, [FromQuery] FinanceBudgetStatus? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await budgets.List(companyId, year, kind, status, page, pageSize, Actor));

    [HttpGet("companies/{companyId:guid}/budgets/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceBudgets)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceBudgetDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceBudget(Guid companyId, Guid id) =>
        Answer(await budgets.Budget(companyId, id, Actor));

    [HttpGet("companies/{companyId:guid}/budgets/{id:guid}/export")]
    [Authorize(PermissionKeys.CanExportFinanceBudget)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceBudgetExportDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> ExportFinanceBudget(Guid companyId, Guid id) =>
        Answer(await budgets.Export(companyId, id, Actor));

    /// <summary>Budget beside what was posted, for the company or one cost centre.</summary>
    [HttpGet("companies/{companyId:guid}/budget-comparison")]
    [Authorize(PermissionKeys.CanViewFinanceBudgets)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceBudgetComparisonDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceBudgetComparison(Guid companyId, [FromQuery, BindRequired] int year, [FromQuery] int fromMonth = 1, [FromQuery] int toMonth = 12, [FromQuery] Guid? costCentreId = null) =>
        Answer(await figures.Compare(companyId, year, fromMonth, toMonth, costCentreId, false, Actor));

    /// <summary>The same, for the cost centres the person manages.</summary>
    [HttpGet("companies/{companyId:guid}/budget-comparison/own")]
    [Authorize(PermissionKeys.CanViewFinanceOwnBudget)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceBudgetComparisonDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceOwnBudgetComparison(Guid companyId, [FromQuery, BindRequired] int year, [FromQuery] int fromMonth = 1, [FromQuery] int toMonth = 12, [FromQuery] Guid? costCentreId = null) =>
        Answer(await figures.Compare(companyId, year, fromMonth, toMonth, costCentreId, true, Actor));

    /// <summary>One account month by month.</summary>
    [HttpGet("companies/{companyId:guid}/budget-comparison/months")]
    [Authorize(PermissionKeys.CanViewFinanceBudgets)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceBudgetMonthsDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceBudgetMonths(Guid companyId, [FromQuery, BindRequired] int year, [FromQuery, BindRequired] Guid accountId, [FromQuery] Guid? costCentreId = null, [FromQuery] bool withoutCostCentre = false) =>
        Answer(await figures.Months(companyId, year, accountId, costCentreId, withoutCostCentre, false, Actor));

    [HttpGet("companies/{companyId:guid}/budget-comparison/own/months")]
    [Authorize(PermissionKeys.CanViewFinanceOwnBudget)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceBudgetMonthsDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceOwnBudgetMonths(Guid companyId, [FromQuery, BindRequired] int year, [FromQuery, BindRequired] Guid accountId, [FromQuery] Guid? costCentreId = null) =>
        Answer(await figures.Months(companyId, year, accountId, costCentreId, false, true, Actor));

    [HttpPost("companies/{companyId:guid}/budgets")]
    [Authorize(PermissionKeys.CanCreateFinanceBudget)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceBudget(Guid companyId, [FromBody] CreateFinanceBudgetRequest request) =>
        Answer(await budgets.Create(companyId, request, Actor));

    [HttpPost("companies/{companyId:guid}/budget-forecasts")]
    [Authorize(PermissionKeys.CanCreateFinanceForecast)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceForecast(Guid companyId, [FromBody] CreateFinanceForecastRequest request) =>
        Answer(await budgets.CreateForecast(companyId, request, Actor));

    [HttpPost("companies/{companyId:guid}/budget-transfers")]
    [Authorize(PermissionKeys.CanCreateFinanceBudgetTransfer)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceBudgetTransfer(Guid companyId, [FromBody] CreateFinanceBudgetTransferRequest request) =>
        Answer(await budgets.CreateTransfer(companyId, request, Actor));

    /// <summary>Replaces the lines of a draft with the rows of a file. One bad row loads nothing.</summary>
    [HttpPost("companies/{companyId:guid}/budgets/{id:guid}/import")]
    [Authorize(PermissionKeys.CanImportFinanceBudget)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceBudgetImportDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ImportFinanceBudget(Guid companyId, Guid id, [FromBody] ImportFinanceBudgetRequest request) =>
        Answer(await budgets.Import(companyId, id, request, Actor));

    [HttpPut("companies/{companyId:guid}/budgets/{id:guid}/lines")]
    [Authorize(PermissionKeys.CanEditFinanceBudget)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SetFinanceBudgetLine(Guid companyId, Guid id, [FromBody] SetFinanceBudgetLineRequest request) =>
        Answer(await budgets.SetLine(companyId, id, false, request, Actor));

    [HttpDelete("companies/{companyId:guid}/budgets/{id:guid}/lines/{lineId:guid}")]
    [Authorize(PermissionKeys.CanEditFinanceBudget)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RemoveFinanceBudgetLine(Guid companyId, Guid id, Guid lineId, [FromQuery, BindRequired] int version) =>
        Answer(await budgets.RemoveLine(companyId, id, false, lineId, version, Actor));

    [HttpPost("companies/{companyId:guid}/budgets/{id:guid}/discard")]
    [Authorize(PermissionKeys.CanEditFinanceBudget)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DiscardFinanceBudget(Guid companyId, Guid id, [FromBody] FinanceBudgetVersionRequest request) =>
        Answer(await budgets.Discard(companyId, id, false, request, Actor));

    [HttpPost("companies/{companyId:guid}/budgets/{id:guid}/submit")]
    [Authorize(PermissionKeys.CanSubmitFinanceBudget)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SubmitFinanceBudget(Guid companyId, Guid id, [FromBody] FinanceBudgetVersionRequest request) =>
        Answer(await budgets.Submit(companyId, id, false, request, Actor));

    [HttpPut("companies/{companyId:guid}/budget-forecasts/{id:guid}/lines")]
    [Authorize(PermissionKeys.CanEditFinanceForecast)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SetFinanceForecastLine(Guid companyId, Guid id, [FromBody] SetFinanceBudgetLineRequest request) =>
        Answer(await budgets.SetLine(companyId, id, true, request, Actor));

    [HttpDelete("companies/{companyId:guid}/budget-forecasts/{id:guid}/lines/{lineId:guid}")]
    [Authorize(PermissionKeys.CanEditFinanceForecast)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RemoveFinanceForecastLine(Guid companyId, Guid id, Guid lineId, [FromQuery, BindRequired] int version) =>
        Answer(await budgets.RemoveLine(companyId, id, true, lineId, version, Actor));

    [HttpPost("companies/{companyId:guid}/budget-forecasts/{id:guid}/discard")]
    [Authorize(PermissionKeys.CanEditFinanceForecast)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DiscardFinanceForecast(Guid companyId, Guid id, [FromBody] FinanceBudgetVersionRequest request) =>
        Answer(await budgets.Discard(companyId, id, true, request, Actor));

    [HttpPost("companies/{companyId:guid}/budget-forecasts/{id:guid}/submit")]
    [Authorize(PermissionKeys.CanSubmitFinanceForecast)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SubmitFinanceForecast(Guid companyId, Guid id, [FromBody] FinanceBudgetVersionRequest request) =>
        Answer(await budgets.Submit(companyId, id, true, request, Actor));

    [HttpPost("companies/{companyId:guid}/budgets/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceBudget)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceBudget(Guid companyId, Guid id) =>
        Answer(await budgets.Approve(companyId, id, FinanceBudgetTask.Budget, Actor));

    [HttpPost("companies/{companyId:guid}/budgets/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceBudget)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceBudget(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) =>
        Answer(await budgets.Reject(companyId, id, FinanceBudgetTask.Budget, request, Actor));

    [HttpPost("companies/{companyId:guid}/budget-forecasts/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceForecast)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceForecast(Guid companyId, Guid id) =>
        Answer(await budgets.Approve(companyId, id, FinanceBudgetTask.Forecast, Actor));

    [HttpPost("companies/{companyId:guid}/budget-forecasts/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceForecast)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceForecast(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) =>
        Answer(await budgets.Reject(companyId, id, FinanceBudgetTask.Forecast, request, Actor));

    [HttpPost("companies/{companyId:guid}/budget-transfers/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceBudgetTransfer)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceBudgetTransfer(Guid companyId, Guid id) =>
        Answer(await budgets.Approve(companyId, id, FinanceBudgetTask.Transfer, Actor));

    [HttpPost("companies/{companyId:guid}/budget-transfers/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceBudgetTransfer)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceBudgetTransfer(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) =>
        Answer(await budgets.Reject(companyId, id, FinanceBudgetTask.Transfer, request, Actor));

    /// <summary>What happens when a request or an order is over budget.</summary>
    [HttpGet("companies/{companyId:guid}/budget-rules")]
    [Authorize(PermissionKeys.CanViewFinanceBudgets)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceBudgetRuleDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceBudgetRules(Guid companyId) =>
        Answer(await control.Rules(companyId, Actor));

    /// <summary>Asks for a rule. Another person approves it.</summary>
    [HttpPost("companies/{companyId:guid}/budget-rules")]
    [Authorize(PermissionKeys.CanEditFinanceBudgetRules)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SetFinanceBudgetRule(Guid companyId, [FromBody] SetFinanceBudgetRuleRequest request) =>
        Answer(await control.SetRule(companyId, request, Actor));

    [HttpPost("companies/{companyId:guid}/budget-rules/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceBudgetRules)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceBudgetRule(Guid companyId, Guid id) =>
        Answer(await control.DecideRule(companyId, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("companies/{companyId:guid}/budget-rules/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceBudgetRules)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceBudgetRule(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) =>
        Answer(await control.DecideRule(companyId, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>Money held for requests and orders, and those that could not be checked.</summary>
    [HttpGet("companies/{companyId:guid}/budget-commitments")]
    [Authorize(PermissionKeys.CanViewFinanceBudgets)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceCommitmentDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceCommitments(Guid companyId, [FromQuery] FinanceBudgetOutcome? outcome = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await control.Commitments(companyId, outcome, page, pageSize, Actor));
}
