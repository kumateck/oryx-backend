using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SHARED;

namespace API.Controllers;

/// <summary>Credit limits, customers on hold, and releases. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceCreditController(FinanceCredit credit, FinanceCreditSetup setup, FinanceCreditChecks checks) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>Customers with what they owe in total against their limit.</summary>
    [HttpGet("companies/{companyId:guid}/credit/customers")]
    [Authorize(PermissionKeys.CanViewFinanceCredit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceCreditCustomerDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceCreditCustomers(Guid companyId, [FromQuery] string searchQuery = null, [FromQuery] bool onHold = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await credit.Customers(companyId, searchQuery, onHold, page, pageSize, Actor));

    /// <summary>Every limit that was asked for, those that wait first.</summary>
    [HttpGet("companies/{companyId:guid}/credit/limits")]
    [Authorize(PermissionKeys.CanViewFinanceCredit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceCreditLimitDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceCreditLimits(Guid companyId, [FromQuery] Guid? partyId = null, [FromQuery] FinanceDecision? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await credit.Limits(companyId, partyId, status, page, pageSize, Actor));

    [HttpPost("companies/{companyId:guid}/credit/limits")]
    [Authorize(PermissionKeys.CanCreateFinanceCreditLimit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceCreditLimit(Guid companyId, AskFinanceCreditLimitRequest request) =>
        Answer(await credit.AskLimit(companyId, request, Actor));

    /// <summary>Approves a limit. Another person must do it.</summary>
    [HttpPost("companies/{companyId:guid}/credit/limits/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceCreditLimit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceCreditLimit(Guid companyId, Guid id) =>
        Answer(await credit.DecideLimit(companyId, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("companies/{companyId:guid}/credit/limits/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceCreditLimit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceCreditLimit(Guid companyId, Guid id, FinanceDecisionRequest request) =>
        Answer(await credit.DecideLimit(companyId, id, FinanceDecision.Rejected, request, Actor));

    [HttpGet("companies/{companyId:guid}/credit/releases")]
    [Authorize(PermissionKeys.CanViewFinanceCredit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceCreditReleaseDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceCreditReleases(Guid companyId, [FromQuery] Guid? partyId = null, [FromQuery] FinanceDecision? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await credit.Releases(companyId, partyId, status, page, pageSize, Actor));

    [HttpPost("companies/{companyId:guid}/credit/releases")]
    [Authorize(PermissionKeys.CanCreateFinanceCreditRelease)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceCreditRelease(Guid companyId, AskFinanceCreditReleaseRequest request) =>
        Answer(await credit.AskRelease(companyId, request, Actor));

    [HttpPost("companies/{companyId:guid}/credit/releases/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceCreditRelease)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceCreditRelease(Guid companyId, Guid id) =>
        Answer(await credit.DecideRelease(companyId, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("companies/{companyId:guid}/credit/releases/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceCreditRelease)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceCreditRelease(Guid companyId, Guid id, FinanceDecisionRequest request) =>
        Answer(await credit.DecideRelease(companyId, id, FinanceDecision.Rejected, request, Actor));

    [HttpPost("companies/{companyId:guid}/credit/releases/{id:guid}/end")]
    [Authorize(PermissionKeys.CanEndFinanceCreditRelease)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EndFinanceCreditRelease(Guid companyId, Guid id, FinanceDecisionRequest request) =>
        Answer(await credit.EndRelease(companyId, id, request, Actor));

    /// <summary>Deliveries that met a hold, and what happened.</summary>
    [HttpGet("companies/{companyId:guid}/credit/checks")]
    [Authorize(PermissionKeys.CanViewFinanceCredit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceCreditCheckDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceCreditChecks(Guid companyId, [FromQuery] FinanceCreditOutcome? outcome = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await credit.Checks(companyId, outcome, page, pageSize, Actor));

    /// <summary>When customers are on hold and what that does, now and before.</summary>
    [HttpGet("companies/{companyId:guid}/credit/rule")]
    [Authorize(PermissionKeys.CanViewFinanceCreditRule)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceCreditRulesDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceCreditRules(Guid companyId) =>
        Answer(await setup.Rules(companyId, Actor));

    [HttpPost("companies/{companyId:guid}/credit/rule")]
    [Authorize(PermissionKeys.CanEditFinanceCreditRule)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceCreditRule(Guid companyId, AskFinanceCreditRuleRequest request) =>
        Answer(await setup.AskRule(companyId, request, Actor));

    /// <summary>Approves a change of the rule. Another person must do it.</summary>
    [HttpPost("companies/{companyId:guid}/credit/rule/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceCreditRule)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceCreditRule(Guid companyId, Guid id) =>
        Answer(await setup.DecideRule(companyId, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("companies/{companyId:guid}/credit/rule/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceCreditRule)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceCreditRule(Guid companyId, Guid id, FinanceDecisionRequest request) =>
        Answer(await setup.DecideRule(companyId, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>What dispatching these goods would meet. It names no amount and no company.</summary>
    [HttpGet("deliveries/{kind}/{id:guid}/credit")]
    [Authorize(PermissionKeys.CanViewFinanceDeliveryCredit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceDeliveryCreditDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceDeliveryCredit(FinanceDeliveryKind kind, Guid id) =>
        Answer(await checks.Preview(kind, id));
}
