using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SHARED;

namespace API.Controllers;

/// <summary>Expected losses on customers, write-offs and money that comes back. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceLossesController(FinanceLosses losses, FinanceCreditSetup setup) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    [HttpGet("companies/{companyId:guid}/credit-losses/rates")]
    [Authorize(PermissionKeys.CanViewFinanceExpectedLosses)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceLossRatesDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceLossRates(Guid companyId) =>
        Answer(await setup.LossRates(companyId, Actor));

    [HttpPost("companies/{companyId:guid}/credit-losses/rates")]
    [Authorize(PermissionKeys.CanEditFinanceLossRates)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceLossRates(Guid companyId, AskFinanceLossRatesRequest request) =>
        Answer(await setup.AskRates(companyId, request, Actor));

    /// <summary>Approves rates of expected losses. Another person must do it.</summary>
    [HttpPost("companies/{companyId:guid}/credit-losses/rates/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceLossRates)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceLossRates(Guid companyId, Guid id) =>
        Answer(await setup.DecideRates(companyId, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("companies/{companyId:guid}/credit-losses/rates/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceLossRates)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceLossRates(Guid companyId, Guid id, FinanceDecisionRequest request) =>
        Answer(await setup.DecideRates(companyId, id, FinanceDecision.Rejected, request, Actor));

    [HttpGet("companies/{companyId:guid}/credit-losses")]
    [Authorize(PermissionKeys.CanViewFinanceExpectedLosses)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceLossRunDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceExpectedLosses(Guid companyId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await losses.Runs(companyId, page, pageSize, Actor));

    /// <summary>What the allowance should be, before it is proposed. It saves nothing.</summary>
    [HttpPost("companies/{companyId:guid}/credit-losses/draft")]
    [Authorize(PermissionKeys.CanCreateFinanceExpectedLoss)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceLossDraftDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> GetFinanceExpectedLossDraft(Guid companyId, PrepareFinanceLossRequest request) =>
        Answer(await losses.Draft(companyId, request, Actor));

    [HttpPost("companies/{companyId:guid}/credit-losses")]
    [Authorize(PermissionKeys.CanCreateFinanceExpectedLoss)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceExpectedLoss(Guid companyId, PrepareFinanceLossRequest request) =>
        Answer(await losses.Prepare(companyId, request, Actor));

    /// <summary>Approves the expected losses, which posts the change of the allowance. Another person must do it.</summary>
    [HttpPost("companies/{companyId:guid}/credit-losses/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceExpectedLoss)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceExpectedLoss(Guid companyId, Guid id) =>
        Answer(await losses.Decide(companyId, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("companies/{companyId:guid}/credit-losses/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceExpectedLoss)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceExpectedLoss(Guid companyId, Guid id, FinanceDecisionRequest request) =>
        Answer(await losses.Decide(companyId, id, FinanceDecision.Rejected, request, Actor));

    [HttpGet("companies/{companyId:guid}/write-offs")]
    [Authorize(PermissionKeys.CanViewFinanceWriteOffs)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceWriteOffDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceWriteOffs(Guid companyId, [FromQuery] Guid? partyId = null, [FromQuery] FinanceDecision? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await losses.WriteOffs(companyId, partyId, status, page, pageSize, Actor));

    [HttpPost("companies/{companyId:guid}/write-offs")]
    [Authorize(PermissionKeys.CanCreateFinanceWriteOff)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceWriteOff(Guid companyId, AskFinanceWriteOffRequest request) =>
        Answer(await losses.AskWriteOff(companyId, request, Actor));

    /// <summary>Approves a write-off, which posts it. Another person must do it.</summary>
    [HttpPost("companies/{companyId:guid}/write-offs/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceWriteOff)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceWriteOff(Guid companyId, Guid id) =>
        Answer(await losses.DecideWriteOff(companyId, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("companies/{companyId:guid}/write-offs/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceWriteOff)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceWriteOff(Guid companyId, Guid id, FinanceDecisionRequest request) =>
        Answer(await losses.DecideWriteOff(companyId, id, FinanceDecision.Rejected, request, Actor));

    [HttpGet("companies/{companyId:guid}/write-off-recoveries")]
    [Authorize(PermissionKeys.CanViewFinanceWriteOffs)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceWriteOffRecoveryDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceWriteOffRecoveries(Guid companyId, [FromQuery] FinanceDecision? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await losses.Recoveries(companyId, status, page, pageSize, Actor));

    /// <summary>Records that a customer pays after a write-off.</summary>
    [HttpPost("companies/{companyId:guid}/write-off-recoveries")]
    [Authorize(PermissionKeys.CanCreateFinanceWriteOffRecovery)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceWriteOffRecovery(Guid companyId, AskFinanceWriteOffRecoveryRequest request) =>
        Answer(await losses.AskRecovery(companyId, request, Actor));

    /// <summary>Approves that a written-off debt comes back. Another person must do it.</summary>
    [HttpPost("companies/{companyId:guid}/write-off-recoveries/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceWriteOffRecovery)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceWriteOffRecovery(Guid companyId, Guid id) =>
        Answer(await losses.DecideRecovery(companyId, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("companies/{companyId:guid}/write-off-recoveries/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceWriteOffRecovery)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceWriteOffRecovery(Guid companyId, Guid id, FinanceDecisionRequest request) =>
        Answer(await losses.DecideRecovery(companyId, id, FinanceDecision.Rejected, request, Actor));
}
