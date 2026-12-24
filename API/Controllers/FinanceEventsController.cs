using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>Facts saved for the ledger, the rules that post them, and the sample story of a practice company.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceEventsController(FinanceEvents events, FinancePostingRules rules, FinancePractice practice) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    [HttpGet("companies/{companyId:guid}/events")]
    [Authorize(PermissionKeys.CanViewFinanceWaitingEvents)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceEventDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceEvents(Guid companyId, [FromQuery] FinanceEventStatus? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await events.List(companyId, status, page, pageSize, Actor));

    [HttpPost("companies/{companyId:guid}/events/{id:guid}/retry")]
    [Authorize(PermissionKeys.CanRetryFinanceWaitingEvent)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RetryFinanceEvent(Guid companyId, Guid id) => Answer(await events.Retry(companyId, id, Actor));

    [HttpPost("companies/{companyId:guid}/events/{id:guid}/dismiss")]
    [Authorize(PermissionKeys.CanDismissFinanceWaitingEvent)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DismissFinanceEvent(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await events.Dismiss(companyId, id, request, Actor));

    /// <summary>The kinds of fact and the amounts each can carry, for preparing a rule.</summary>
    [HttpGet("event-types")]
    [Authorize(PermissionKeys.CanViewFinancePostingRules)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceEventTypeDto>))]
    public IResult GetFinanceEventTypes() => TypedResults.Ok(FinanceEventTypes.Amounts.Select(item => new FinanceEventTypeDto { Type = item.Key, Amounts = [.. item.Value] }).ToList());

    [HttpGet("companies/{companyId:guid}/posting-rules")]
    [Authorize(PermissionKeys.CanViewFinancePostingRules)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinancePostingRuleDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePostingRules(Guid companyId) => Answer(await rules.List(companyId, Actor));

    [HttpPost("companies/{companyId:guid}/posting-rules")]
    [Authorize(PermissionKeys.CanCreateFinancePostingRule)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinancePostingRule(Guid companyId, [FromBody] CreateFinancePostingRuleRequest request) => Answer(await rules.Create(companyId, request, Actor));

    [HttpPost("companies/{companyId:guid}/posting-rules/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinancePostingRule)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinancePostingRule(Guid companyId, Guid id) => Answer(await rules.Decide(companyId, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("companies/{companyId:guid}/posting-rules/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinancePostingRule)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinancePostingRule(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) =>
        Answer(await rules.Decide(companyId, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>Saves the facts of the sample story. ORYX posts them in the background, as it posts real ones.</summary>
    [HttpPost("companies/{companyId:guid}/sample")]
    [Authorize(PermissionKeys.CanLoadFinanceSampleData)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(int))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> LoadFinanceSample(Guid companyId, [FromBody] LoadFinanceSampleRequest request) => Answer(await practice.LoadSample(companyId, request, Actor));

    /// <summary>Removes every entry, rate and fact of a practice company. Its accounts, rules, settings and people stay.</summary>
    [HttpPost("companies/{companyId:guid}/reset")]
    [Authorize(PermissionKeys.CanResetFinancePracticeCompany)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ResetFinancePracticeCompany(Guid companyId) => Answer(await practice.Reset(companyId, Actor));
}
