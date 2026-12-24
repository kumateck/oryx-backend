using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>Bank facilities, payments banks took, due dates, the proof against the ledger and promises to banks. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger/companies/{companyId:guid}")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceFundingController(FinanceFacilities facilities, FinanceFundingBooks books, FinanceFundingViews views, FinanceFundingSettingsService settings, FinanceCovenants covenants) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    [HttpGet("facilities")]
    [Authorize(PermissionKeys.CanViewFinanceFacilities)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceFacilityDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceFacilities(Guid companyId, [FromQuery] DateOnly? asOf) => Answer(await facilities.List(companyId, asOf ?? Today, Actor));

    [HttpGet("facilities/options")]
    [Authorize(PermissionKeys.CanCreateFinanceFacility)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceFundingOptionsDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceFacilityOptions(Guid companyId) => Answer(await views.Options(companyId, Actor));

    /// <summary>Prepares a facility with its first limit. Another person approves the limit.</summary>
    [HttpPost("facilities")]
    [Authorize(PermissionKeys.CanCreateFinanceFacility)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceFacility(Guid companyId, [FromBody] CreateFinanceFacilityRequest request) => Answer(await facilities.Create(companyId, request, Actor));

    [HttpPost("facilities/{id:guid}/limits")]
    [Authorize(PermissionKeys.CanEditFinanceFacilityLimit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ChangeFinanceFacilityLimit(Guid companyId, Guid id, [FromBody] ChangeFinanceFacilityLimitRequest request) => Answer(await facilities.ChangeLimit(companyId, id, request, Actor));

    [HttpPost("facilities/limits/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceFacilityLimit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceFacilityLimit(Guid companyId, Guid id) => Answer(await facilities.Decide(companyId, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("facilities/limits/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceFacilityLimit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceFacilityLimit(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await facilities.Decide(companyId, id, FinanceDecision.Rejected, request, Actor));

    [HttpPost("facilities/{id:guid}/close")]
    [Authorize(PermissionKeys.CanCloseFinanceFacility)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CloseFinanceFacility(Guid companyId, Guid id, [FromBody] CloseFinanceFacilityRequest request) => Answer(await facilities.Close(companyId, id, request, Actor));

    /// <summary>Enters a fee the bank took. It is posted once another person approves it.</summary>
    [HttpPost("facilities/{id:guid}/fees")]
    [Authorize(PermissionKeys.CanCreateFinanceBankFee)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ChargeFinanceFacilityFee(Guid companyId, Guid id, [FromBody] FinanceBankFeeRequest request) => Answer(await books.AskFee(companyId, null, id, request, Actor));

    [HttpGet("funding-payments")]
    [Authorize(PermissionKeys.CanViewFinanceFundingPayments)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceFundingPaymentDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceFundingPayments(Guid companyId, [FromQuery] FinanceDecision? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 10) => Answer(await views.PaymentList(companyId, status, page, pageSize, Actor));

    /// <summary>Approves what another person entered, and posts it. ORYX never sends money.</summary>
    [HttpPost("funding-payments/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceFundingPayment)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceFundingPayment(Guid companyId, Guid id) => Answer(await books.Decide(companyId, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("funding-payments/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceFundingPayment)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceFundingPayment(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await books.Decide(companyId, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>What is late or falls due: repayments, interest, papers, expiry days and tests of promises.</summary>
    [HttpGet("funding-due")]
    [Authorize(PermissionKeys.CanViewFinanceFundingDue)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceDueDto>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceFundingDue(Guid companyId, [FromQuery] int? days) => Answer(await views.DueSoon(companyId, Today, days, Actor));

    /// <summary>Compares loans and credits with their accounts.</summary>
    [HttpGet("funding-proof")]
    [Authorize(PermissionKeys.CanViewFinanceFundingProof)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceFundingProofDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceFundingProof(Guid companyId, [FromQuery] DateOnly? asOf) => Answer(await views.Proof(companyId, asOf ?? Today, Actor));

    [HttpGet("funding-settings")]
    [Authorize(PermissionKeys.CanViewFinanceFundingSettings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceFundingSettingsDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceFundingSettings(Guid companyId) => Answer(await settings.Read(companyId, Actor));

    [HttpPost("funding-settings")]
    [Authorize(PermissionKeys.CanEditFinanceFundingSettings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ChangeFinanceFundingSettings(Guid companyId, [FromBody] FinanceFundingSettingRequest request) => Answer(await settings.Prepare(companyId, request, Actor));

    [HttpPost("funding-settings/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceFundingSettings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceFundingSettings(Guid companyId, Guid id) => Answer(await settings.Decide(companyId, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("funding-settings/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceFundingSettings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceFundingSettings(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await settings.Decide(companyId, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>Promises to banks, with the figure of today and the confirmed tests.</summary>
    [HttpGet("covenants")]
    [Authorize(PermissionKeys.CanViewFinanceCovenants)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceCovenantDto>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceCovenants(Guid companyId, [FromQuery] DateOnly? asOf) => Answer(await covenants.List(companyId, asOf ?? Today, Actor));

    [HttpGet("covenants/options")]
    [Authorize(PermissionKeys.CanCreateFinanceCovenant)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceCovenantOptionsDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceCovenantOptions(Guid companyId) => Answer(await covenants.Options(companyId, Actor));

    [HttpPost("covenants")]
    [Authorize(PermissionKeys.CanCreateFinanceCovenant)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceCovenant(Guid companyId, [FromBody] CreateFinanceCovenantRequest request) => Answer(await covenants.Create(companyId, request, Actor));

    [HttpPost("covenants/{id:guid}/tests")]
    [Authorize(PermissionKeys.CanConfirmFinanceCovenantTest)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ConfirmFinanceCovenantTest(Guid companyId, Guid id, [FromBody] ConfirmFinanceCovenantRequest request) => Answer(await covenants.Confirm(companyId, id, request, Today, Actor));

    [HttpPost("covenants/{id:guid}/end")]
    [Authorize(PermissionKeys.CanEndFinanceCovenant)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EndFinanceCovenant(Guid companyId, Guid id, [FromBody] CloseFinanceFacilityRequest request) => Answer(await covenants.End(companyId, id, request, Actor));
}
