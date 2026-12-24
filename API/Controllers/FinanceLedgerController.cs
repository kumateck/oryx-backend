using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;
using SHARED;

namespace API.Controllers;

/// <summary>Answers "not found" on every ledger address while the module is switched off.</summary>
public sealed class FinanceLedgerSwitchFilter(IOptions<FinanceLedgerOptions> options) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (options.Value.Enabled) { await next(); return; }
        await Result.Failure(Error.NotFound("FinanceLedger.Off", "The finance ledger is not switched on for this system."))
            .ToProblemDetails().ExecuteAsync(context.HttpContext);
        context.Result = new EmptyResult();
    }
}

/// <summary>The finance ledger: companies, accounts, exchange rates, entries and the trial balance. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceLedgerController(FinanceLedgerSetupService setup, FinanceCompanySetupService start, FinanceLedgerService ledger) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    [HttpGet("companies")]
    [Authorize(PermissionKeys.CanViewFinanceCompanies)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceCompanyDto>))]
    public async Task<IResult> GetFinanceCompanies() => TypedResults.Ok(await setup.Companies(Actor));

    [HttpGet("currencies")]
    [Authorize(PermissionKeys.CanViewFinanceCompanies)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceOptionDto>))]
    public async Task<IResult> GetFinanceCurrencies() => TypedResults.Ok(await setup.Currencies());

    [HttpPost("companies")]
    [Authorize(PermissionKeys.CanCreateFinanceCompany)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceCompany([FromBody] CreateFinanceCompanyRequest request) => Answer(await setup.CreateCompany(request, Actor));

    /// <summary>The setup packs a company can start from: one for its country, one for its industry.</summary>
    [HttpGet("packs")]
    [Authorize(PermissionKeys.CanViewFinanceCompanies)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinancePackDto>))]
    public IResult GetFinancePacks() => TypedResults.Ok(FinancePacks.LatestOfEach);

    [HttpPut("companies/{companyId:guid}/settings")]
    [Authorize(PermissionKeys.CanEditFinanceCompanySettings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EditFinanceCompanySettings(Guid companyId, [FromBody] EditFinanceCompanySettingsRequest request) =>
        Answer(await start.EditSettings(companyId, request, Actor));

    /// <summary>What applying a pack would add, before anything is changed.</summary>
    [HttpGet("companies/{companyId:guid}/packs/{key}")]
    [Authorize(PermissionKeys.CanEditFinanceCompanySettings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinancePackChangeDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePackChange(Guid companyId, string key) => Answer(await start.PackChange(companyId, key, Actor));

    [HttpPost("companies/{companyId:guid}/packs")]
    [Authorize(PermissionKeys.CanEditFinanceCompanySettings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinancePackChangeDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApplyFinancePack(Guid companyId, [FromBody] ApplyFinancePackRequest request) =>
        Answer(await start.ApplyPack(companyId, request, Actor));

    /// <summary>What is still missing before the company can be used.</summary>
    [HttpGet("companies/{companyId:guid}/readiness")]
    [Authorize(PermissionKeys.CanViewFinanceCompanies)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceReadinessDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceReadiness(Guid companyId) =>
        Answer(await start.Readiness(companyId, DateOnly.FromDateTime(DateTime.UtcNow), Actor));

    [HttpGet("companies/{companyId:guid}/members")]
    [Authorize(PermissionKeys.CanAssignFinanceCompanyAccess)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceMemberDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceCompanyMembers(Guid companyId, [FromQuery] string searchQuery = null) =>
        Answer(await setup.Members(companyId, searchQuery, Actor));

    [HttpPut("companies/{companyId:guid}/members")]
    [Authorize(PermissionKeys.CanAssignFinanceCompanyAccess)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(int))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> SetFinanceCompanyMembers(Guid companyId, [FromBody] SetFinanceMembersRequest request) =>
        Answer(await setup.SetMembers(companyId, request, Actor));

    [HttpGet("companies/{companyId:guid}/accounts")]
    [Authorize(PermissionKeys.CanViewFinanceAccounts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceAccountDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceAccounts(Guid companyId) => Answer(await setup.Accounts(companyId, Actor));

    [HttpPost("companies/{companyId:guid}/accounts")]
    [Authorize(PermissionKeys.CanCreateFinanceAccount)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceAccount(Guid companyId, [FromBody] CreateFinanceAccountRequest request) =>
        Answer(await setup.CreateAccount(companyId, request, Actor));

    [HttpPut("companies/{companyId:guid}/accounts/{id:guid}")]
    [Authorize(PermissionKeys.CanEditFinanceAccount)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EditFinanceAccount(Guid companyId, Guid id, [FromBody] EditFinanceAccountRequest request) =>
        Answer(await setup.RenameAccount(companyId, id, request, Actor));

    [HttpPut("companies/{companyId:guid}/accounts/{id:guid}/role")]
    [Authorize(PermissionKeys.CanEditFinanceAccountRoles)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SetFinanceAccountRole(Guid companyId, Guid id, [FromBody] SetFinanceAccountRoleRequest request) =>
        Answer(await setup.SetAccountRole(companyId, id, request, Actor));

    [HttpPut("companies/{companyId:guid}/accounts/{id:guid}/close")]
    [Authorize(PermissionKeys.CanCloseFinanceAccount)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CloseFinanceAccount(Guid companyId, Guid id, [FromBody] CloseFinanceAccountRequest request) =>
        Answer(await setup.CloseAccount(companyId, id, request, Actor));

    [HttpGet("companies/{companyId:guid}/rates")]
    [Authorize(PermissionKeys.CanViewFinanceRates)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceRateDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceRates(Guid companyId, [FromQuery] FinanceDecision? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await setup.Rates(companyId, status, page, pageSize, Actor));

    [HttpPost("companies/{companyId:guid}/rates")]
    [Authorize(PermissionKeys.CanCreateFinanceRate)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceRate(Guid companyId, [FromBody] CreateFinanceRateRequest request) =>
        Answer(await setup.CreateRate(companyId, request, Actor));

    [HttpPost("companies/{companyId:guid}/rates/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceRate)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceRate(Guid companyId, Guid id) =>
        Answer(await setup.DecideRate(companyId, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("companies/{companyId:guid}/rates/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceRate)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceRate(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) =>
        Answer(await setup.DecideRate(companyId, id, FinanceDecision.Rejected, request, Actor));

    [HttpGet("companies/{companyId:guid}/entries")]
    [Authorize(PermissionKeys.CanViewFinanceEntries)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceEntrySummaryDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceEntries(Guid companyId, [FromQuery] FinanceEntryStatus? status = null, [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20, [FromQuery] string searchQuery = null) =>
        Answer(await ledger.Entries(companyId, status, page, pageSize, searchQuery, Actor));

    [HttpGet("companies/{companyId:guid}/entries/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceEntries)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceEntryDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceEntry(Guid companyId, Guid id) => Answer(await ledger.Entry(companyId, id, Actor));

    [HttpPost("companies/{companyId:guid}/entries")]
    [Authorize(PermissionKeys.CanCreateFinanceEntry)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceEntry(Guid companyId, [FromBody] CreateFinanceEntryRequest request) =>
        Answer(await ledger.Create(companyId, request, Actor));

    /// <summary>Posts an entry another person prepared. It can no longer change.</summary>
    [HttpPost("companies/{companyId:guid}/entries/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceEntry)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceEntry(Guid companyId, Guid id) => Answer(await ledger.Approve(companyId, id, Actor));

    [HttpPost("companies/{companyId:guid}/entries/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceEntry)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceEntry(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) =>
        Answer(await ledger.Reject(companyId, id, request, Actor));

    /// <summary>Prepares the opposite entry, which waits for another person's approval.</summary>
    [HttpPost("companies/{companyId:guid}/entries/{id:guid}/reverse")]
    [Authorize(PermissionKeys.CanReverseFinanceEntry)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReverseFinanceEntry(Guid companyId, Guid id, [FromBody] ReverseFinanceEntryRequest request) =>
        Answer(await ledger.Reverse(companyId, id, request, Actor));

    [HttpGet("companies/{companyId:guid}/trial-balance")]
    [Authorize(PermissionKeys.CanViewFinanceStatements)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceTrialBalanceDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceTrialBalance(Guid companyId, [FromQuery] DateOnly asOf) =>
        Answer(await ledger.TrialBalance(companyId, asOf, Actor));
}
