using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SHARED;

namespace API.Controllers;

/// <summary>Types of expense, their limits, travel allowances, and the proof that staff money equals the ledger. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceExpenseSetupController(FinanceExpenseSetup setup, FinanceExpenseViews views) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>What the forms for claims, payments and bills offer.</summary>
    [HttpGet("companies/{companyId:guid}/expense-choices")]
    [Authorize(PermissionKeys.CanViewFinanceExpenseSetup)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceExpenseChoicesDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceExpenseChoices(Guid companyId) => Answer(await setup.Choices(companyId, Today, Actor));

    /// <summary>Accounts that a type of expense, a project or a cash difference can use.</summary>
    [HttpGet("companies/{companyId:guid}/expense-accounts")]
    [Authorize(PermissionKeys.CanViewFinanceExpenseSetup)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceExpenseAccountDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceExpenseAccounts(Guid companyId) => Answer(await setup.Accounts(companyId, Actor));

    [HttpGet("companies/{companyId:guid}/expense-categories")]
    [Authorize(PermissionKeys.CanViewFinanceExpenseSetup)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceExpenseCategoryDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceExpenseCategories(Guid companyId) => Answer(await setup.Categories(companyId, Today, Actor));

    [HttpPost("companies/{companyId:guid}/expense-categories")]
    [Authorize(PermissionKeys.CanCreateFinanceExpenseCategory)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceExpenseCategory(Guid companyId, [FromBody] SaveFinanceExpenseCategoryRequest request) => Answer(await setup.SaveCategory(companyId, null, request, Actor));

    /// <summary>Adds common types of expense the company does not have yet, and returns how many.</summary>
    [HttpPost("companies/{companyId:guid}/expense-categories/usual")]
    [Authorize(PermissionKeys.CanCreateFinanceExpenseCategory)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(int))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AddUsualFinanceExpenseCategories(Guid companyId) => Answer(await setup.AddUsual(companyId, Actor));

    [HttpPut("companies/{companyId:guid}/expense-categories/{id:guid}")]
    [Authorize(PermissionKeys.CanEditFinanceExpenseCategory)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EditFinanceExpenseCategory(Guid companyId, Guid id, [FromBody] SaveFinanceExpenseCategoryRequest request) => Answer(await setup.SaveCategory(companyId, id, request, Actor));

    /// <summary>The rules that count today, the ones approved for a later day, and the change that waits.</summary>
    [HttpGet("companies/{companyId:guid}/expense-settings")]
    [Authorize(PermissionKeys.CanViewFinanceExpenseSetup)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceExpenseRulesDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceExpenseSettings(Guid companyId) => Answer(await setup.Settings(companyId, Today, Actor));

    [HttpGet("companies/{companyId:guid}/expense-settings/history")]
    [Authorize(PermissionKeys.CanViewFinanceExpenseSetup)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceExpenseSettingsChangeDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceExpenseSettingsHistory(Guid companyId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await setup.SettingsHistory(companyId, page, pageSize, Actor));

    /// <summary>Asks for other rules from a day on. Another person approves them.</summary>
    [HttpPost("companies/{companyId:guid}/expense-settings")]
    [Authorize(PermissionKeys.CanEditFinanceExpenseSettings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AskForFinanceExpenseSettings(Guid companyId, [FromBody] FinanceExpenseSettingsDto request) => Answer(await setup.AskForSettings(companyId, request, Today, Actor));

    [HttpPost("companies/{companyId:guid}/expense-settings/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceExpenseSettings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceExpenseSettings(Guid companyId, Guid id) => Answer(await setup.DecideSettings(companyId, id, FinanceDecision.Approved, null, Today, Actor));

    [HttpPost("companies/{companyId:guid}/expense-settings/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceExpenseSettings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceExpenseSettings(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await setup.DecideSettings(companyId, id, FinanceDecision.Rejected, request, Today, Actor));

    [HttpGet("companies/{companyId:guid}/travel-allowances")]
    [Authorize(PermissionKeys.CanViewFinanceExpenseSetup)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceTravelAllowanceDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceTravelAllowances(Guid companyId, [FromQuery] FinanceDecision? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await setup.Allowances(companyId, status, page, pageSize, Actor));

    [HttpPost("companies/{companyId:guid}/travel-allowances")]
    [Authorize(PermissionKeys.CanCreateFinanceTravelAllowance)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceTravelAllowance(Guid companyId, [FromBody] CreateFinanceTravelAllowanceRequest request) => Answer(await setup.CreateAllowance(companyId, request, Actor));

    [HttpPost("companies/{companyId:guid}/travel-allowances/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceTravelAllowance)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceTravelAllowance(Guid companyId, Guid id) => Answer(await setup.DecideAllowance(companyId, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("companies/{companyId:guid}/travel-allowances/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceTravelAllowance)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceTravelAllowance(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await setup.DecideAllowance(companyId, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>Claims, advances, petty cash and prepaid costs beside their ledger accounts, on a day.</summary>
    [HttpGet("companies/{companyId:guid}/expense-balances")]
    [Authorize(PermissionKeys.CanViewFinanceExpenseBalances)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceExpenseBalancesDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceExpenseBalances(Guid companyId, [FromQuery, BindRequired] DateOnly asOf) => Answer(await views.Balances(companyId, asOf, Actor));
}
