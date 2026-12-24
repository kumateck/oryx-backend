using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>The company's own rules for its asset classes and for leases off the balance sheet. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger/companies/{companyId:guid}")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceAssetRulesController(FinanceAssetRules rules) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>Every change of the rules of a class.</summary>
    [HttpGet("asset-classes/{id:guid}/rules")]
    [Authorize(PermissionKeys.CanViewFinanceAssetClasses)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceAssetRuleDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceAssetClassRules(Guid companyId, Guid id, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await rules.History(companyId, id, page, pageSize, Actor));

    /// <summary>Asks for other rules of a class from a day on.</summary>
    [HttpPost("asset-classes/{id:guid}/rules")]
    [Authorize(PermissionKeys.CanChangeFinanceAssetClassRules)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ChangeFinanceAssetClassRules(Guid companyId, Guid id, [FromBody] AskFinanceAssetRulesRequest request) => Answer(await rules.Ask(companyId, id, request, Today, Actor));

    /// <summary>Approves rules of a class that another person asked for.</summary>
    [HttpPost("asset-class-rules/{ruleId:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceAssetClassRules)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceAssetClassRules(Guid companyId, Guid ruleId) => Answer(await rules.Decide(companyId, false, ruleId, FinanceDecision.Approved, null, Today, Actor));

    /// <summary>Rejects or withdraws rules of a class.</summary>
    [HttpPost("asset-class-rules/{ruleId:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceAssetClassRules)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceAssetClassRules(Guid companyId, Guid ruleId, [FromBody] FinanceDecisionRequest request) => Answer(await rules.Decide(companyId, false, ruleId, FinanceDecision.Rejected, request, Today, Actor));

    /// <summary>Which leases may stay off the balance sheet: the rules now, those that start later and those that wait.</summary>
    [HttpGet("lease-rules")]
    [Authorize(PermissionKeys.CanViewFinanceLeaseRules)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceLeaseRulesDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceLeaseRules(Guid companyId) => Answer(await rules.Leases(companyId, Today, Actor));

    /// <summary>Every change of the rules for leases.</summary>
    [HttpGet("lease-rules/history")]
    [Authorize(PermissionKeys.CanViewFinanceLeaseRules)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceAssetRuleDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceLeaseRulesHistory(Guid companyId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await rules.History(companyId, null, page, pageSize, Actor));

    /// <summary>Asks for other rules for leases from a day on.</summary>
    [HttpPost("lease-rules")]
    [Authorize(PermissionKeys.CanChangeFinanceLeaseRules)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ChangeFinanceLeaseRules(Guid companyId, [FromBody] AskFinanceAssetRulesRequest request) => Answer(await rules.Ask(companyId, null, request, Today, Actor));

    /// <summary>Approves rules for leases that another person asked for.</summary>
    [HttpPost("lease-rules/{ruleId:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceLeaseRules)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceLeaseRules(Guid companyId, Guid ruleId) => Answer(await rules.Decide(companyId, true, ruleId, FinanceDecision.Approved, null, Today, Actor));

    /// <summary>Rejects or withdraws rules for leases.</summary>
    [HttpPost("lease-rules/{ruleId:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceLeaseRules)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceLeaseRules(Guid companyId, Guid ruleId, [FromBody] FinanceDecisionRequest request) => Answer(await rules.Decide(companyId, true, ruleId, FinanceDecision.Rejected, request, Today, Actor));
}
