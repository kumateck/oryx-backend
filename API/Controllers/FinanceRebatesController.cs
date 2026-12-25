using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SHARED;

namespace API.Controllers;

/// <summary>Supplier rebates: agreements, what purchases earn, claims and credits. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger/companies/{companyId:guid}")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceRebatesController(FinanceRebates rebates) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    [HttpGet("rebates")]
    [Authorize(PermissionKeys.CanViewFinanceRebates)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceRebateRowDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceRebates(Guid companyId, [FromQuery, BindRequired] DateOnly asOf, [FromQuery] FinanceDecision? status = null, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await rebates.List(companyId, asOf, status, searchQuery, page, pageSize, Actor));

    /// <summary>One agreement on a day: progress, forecast, recorded changes and claims.</summary>
    [HttpGet("rebates/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceRebates)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceRebateDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceRebate(Guid companyId, Guid id, [FromQuery, BindRequired] DateOnly asOf) => Answer(await rebates.Get(companyId, id, asOf, Actor));

    /// <summary>The received batches that count, each once.</summary>
    [HttpGet("rebates/{id:guid}/purchases")]
    [Authorize(PermissionKeys.CanViewFinanceRebates)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceRebatePurchaseDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceRebatePurchases(Guid companyId, Guid id, [FromQuery, BindRequired] DateOnly asOf, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await rebates.PurchaseList(companyId, id, asOf, page, pageSize, Actor));

    /// <summary>Rebates not claimed in time and claims not credited in time.</summary>
    [HttpGet("rebates/late")]
    [Authorize(PermissionKeys.CanViewFinanceRebates)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceRebateLateDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceRebatesLate(Guid companyId, [FromQuery, BindRequired] DateOnly asOf, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await rebates.Late(companyId, asOf, page, pageSize, Actor));

    /// <summary>Recorded rebates and claims beside their ledger accounts.</summary>
    [HttpGet("rebates/proof")]
    [Authorize(PermissionKeys.CanViewFinanceRebates)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceRebateProofDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceRebateProof(Guid companyId, [FromQuery, BindRequired] DateOnly asOf) => Answer(await rebates.Proof(companyId, asOf, Actor));

    /// <summary>Suppliers that delivered goods, for the agreement form.</summary>
    [HttpGet("rebates/suppliers")]
    [Authorize(PermissionKeys.CanCreateFinanceRebateAgreement)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceOptionDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceRebateSuppliers(Guid companyId, [FromQuery] string searchQuery = null) => Answer(await rebates.Suppliers(companyId, searchQuery, Actor));

    /// <summary>What a supplier delivered before, for the agreement form.</summary>
    [HttpGet("rebates/items")]
    [Authorize(PermissionKeys.CanCreateFinanceRebateAgreement)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceRebateItemOptionDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceRebateItems(Guid companyId, [FromQuery, BindRequired] Guid partyId) => Answer(await rebates.ItemsOf(companyId, partyId, Actor));

    /// <summary>What was bought in the same days one year earlier, to count growth from. It saves nothing.</summary>
    [HttpPost("rebates/earlier-purchases")]
    [Authorize(PermissionKeys.CanCreateFinanceRebateAgreement)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceRebateBaseDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> CalculateFinanceRebateBase(Guid companyId, [FromBody] FinanceRebateBaseRequest request) => Answer(await rebates.Earlier(companyId, request, Actor));

    [HttpPost("rebates")]
    [Authorize(PermissionKeys.CanCreateFinanceRebateAgreement)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceRebateAgreement(Guid companyId, [FromBody] CreateFinanceRebateAgreementRequest request) => Answer(await rebates.Create(companyId, request, Actor));

    [HttpPost("rebates/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceRebateAgreement)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceRebateAgreement(Guid companyId, Guid id) => Answer(await rebates.Decide(companyId, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("rebates/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceRebateAgreement)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceRebateAgreement(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await rebates.Decide(companyId, id, FinanceDecision.Rejected, request, Actor));

    [HttpPost("rebates/{id:guid}/end")]
    [Authorize(PermissionKeys.CanEndFinanceRebateAgreement)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EndFinanceRebateAgreement(Guid companyId, Guid id, [FromBody] EndFinanceRebateAgreementRequest request) => Answer(await rebates.End(companyId, id, request, Actor));

    /// <summary>What recording the rebate on a day would change. It saves nothing.</summary>
    [HttpGet("rebates/{id:guid}/accrual-preview")]
    [Authorize(PermissionKeys.CanCreateFinanceRebateAccrual)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceRebateAccrualPreviewDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PreviewFinanceRebateAccrual(Guid companyId, Guid id, [FromQuery, BindRequired] DateOnly date, [FromQuery] decimal? expectedTotal = null) => Answer(await rebates.Preview(companyId, id, date, expectedTotal, Actor));

    [HttpPost("rebates/{id:guid}/accruals")]
    [Authorize(PermissionKeys.CanCreateFinanceRebateAccrual)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceRebateAccrual(Guid companyId, Guid id, [FromBody] CreateFinanceRebateAccrualRequest request) => Answer(await rebates.Record(companyId, id, request, Actor));

    [HttpPost("rebate-accruals/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceRebateAccrual)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceRebateAccrual(Guid companyId, Guid id) => Answer(await rebates.DecideChange(companyId, id, FinanceRebateChangeKind.Expected, FinanceDecision.Approved, null, Actor));

    [HttpPost("rebate-accruals/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceRebateAccrual)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceRebateAccrual(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await rebates.DecideChange(companyId, id, FinanceRebateChangeKind.Expected, FinanceDecision.Rejected, request, Actor));

    [HttpPost("rebates/{id:guid}/claims")]
    [Authorize(PermissionKeys.CanCreateFinanceRebateClaim)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceRebateClaim(Guid companyId, Guid id, [FromBody] CreateFinanceRebateClaimRequest request) => Answer(await rebates.Claim(companyId, id, request, Actor));

    [HttpPost("rebate-claims/{id:guid}/credits")]
    [Authorize(PermissionKeys.CanCreateFinanceRebateCredit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceRebateCredit(Guid companyId, Guid id, [FromBody] RecordFinanceRebateCreditRequest request) => Answer(await rebates.Credit(companyId, id, request, Actor));

    [HttpPost("rebate-claims/{id:guid}/differences")]
    [Authorize(PermissionKeys.CanCreateFinanceRebateDifference)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceRebateDifference(Guid companyId, Guid id, [FromBody] CreateFinanceRebateDifferenceRequest request) => Answer(await rebates.Differ(companyId, id, request, Actor));

    [HttpPost("rebate-differences/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceRebateDifference)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceRebateDifference(Guid companyId, Guid id) => Answer(await rebates.DecideChange(companyId, id, FinanceRebateChangeKind.Difference, FinanceDecision.Approved, null, Actor));

    [HttpPost("rebate-differences/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceRebateDifference)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceRebateDifference(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await rebates.DecideChange(companyId, id, FinanceRebateChangeKind.Difference, FinanceDecision.Rejected, request, Actor));
}
