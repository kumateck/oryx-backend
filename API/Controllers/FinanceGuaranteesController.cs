using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>Guarantees a bank gave for the company. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger/companies/{companyId:guid}")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceGuaranteesController(FinanceFundings fundings, FinanceFundingBooks books, FinanceFundingViews views) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    [HttpGet("guarantees")]
    [Authorize(PermissionKeys.CanViewFinanceGuarantees)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceFundingRowDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceGuarantees(Guid companyId, [FromQuery] FinanceFundingStatus? status, [FromQuery] string searchQuery, [FromQuery] int page = 1, [FromQuery] int pageSize = 10) => Answer(await views.List(companyId, FinanceFundingGroup.Guarantees, status, searchQuery, page, pageSize, Actor));

    [HttpGet("guarantees/options")]
    [Authorize(PermissionKeys.CanCreateFinanceGuarantee)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceFundingOptionsDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceGuaranteeOptions(Guid companyId) => Answer(await views.Options(companyId, Actor));

    [HttpGet("guarantees/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceGuarantees)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceFundingDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceGuarantee(Guid companyId, Guid id) => Answer(await views.Read(companyId, FinanceFundingGroup.Guarantees, id, Today, Actor));

    /// <summary>Prepares a guarantee. Another person approves it.</summary>
    [HttpPost("guarantees")]
    [Authorize(PermissionKeys.CanCreateFinanceGuarantee)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceGuarantee(Guid companyId, [FromBody] CreateFinanceFundingRequest request) => Answer(await fundings.Create(companyId, FinanceFundingGroup.Guarantees, request, Actor));

    [HttpPost("guarantees/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceGuarantee)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceGuarantee(Guid companyId, Guid id) => Answer(await fundings.Decide(companyId, FinanceFundingGroup.Guarantees, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("guarantees/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceGuarantee)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceGuarantee(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await fundings.Decide(companyId, FinanceFundingGroup.Guarantees, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>Prepares new terms. The old ones count until these are approved and the bank confirmed them.</summary>
    [HttpPost("guarantees/{id:guid}/terms")]
    [Authorize(PermissionKeys.CanEditFinanceGuaranteeTerms)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ChangeFinanceGuaranteeTerms(Guid companyId, Guid id, [FromBody] FinanceFundingTermsRequest request) => Answer(await fundings.ChangeTerms(companyId, FinanceFundingGroup.Guarantees, id, request, Actor));

    [HttpPost("guarantees/{id:guid}/terms/{termsId:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceGuaranteeTerms)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceGuaranteeTerms(Guid companyId, Guid id, Guid termsId) => Answer(await fundings.DecideTerms(companyId, FinanceFundingGroup.Guarantees, id, termsId, FinanceDecision.Approved, null, Actor));

    [HttpPost("guarantees/{id:guid}/terms/{termsId:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceGuaranteeTerms)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceGuaranteeTerms(Guid companyId, Guid id, Guid termsId, [FromBody] FinanceDecisionRequest request) => Answer(await fundings.DecideTerms(companyId, FinanceFundingGroup.Guarantees, id, termsId, FinanceDecision.Rejected, request, Actor));

    /// <summary>The bank confirmed an amendment. Its terms count from now on.</summary>
    [HttpPost("guarantees/{id:guid}/terms/{termsId:guid}/confirm")]
    [Authorize(PermissionKeys.CanRecordFinanceGuaranteeBankStep)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ConfirmFinanceGuaranteeTerms(Guid companyId, Guid id, Guid termsId, [FromBody] FinanceFundingProgressRequest request) => Answer(await fundings.ConfirmTerms(companyId, FinanceFundingGroup.Guarantees, id, termsId, request, Actor));

    /// <summary>Records that the application went to the bank. ORYX does not send it.</summary>
    [HttpPost("guarantees/{id:guid}/apply")]
    [Authorize(PermissionKeys.CanRecordFinanceGuaranteeBankStep)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApplyFinanceGuarantee(Guid companyId, Guid id, [FromBody] FinanceFundingProgressRequest request) => Answer(await fundings.Advance(companyId, FinanceFundingGroup.Guarantees, id, FinanceFundingStatus.Applied, request, Actor));

    [HttpPost("guarantees/{id:guid}/issue")]
    [Authorize(PermissionKeys.CanRecordFinanceGuaranteeBankStep)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> IssueFinanceGuarantee(Guid companyId, Guid id, [FromBody] FinanceFundingProgressRequest request) => Answer(await fundings.Advance(companyId, FinanceFundingGroup.Guarantees, id, FinanceFundingStatus.Issued, request, Actor));

    [HttpPost("guarantees/{id:guid}/close")]
    [Authorize(PermissionKeys.CanCloseFinanceGuarantee)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CloseFinanceGuarantee(Guid companyId, Guid id, [FromBody] CloseFinanceFundingRequest request) => Answer(await fundings.Close(companyId, FinanceFundingGroup.Guarantees, id, request, Actor));

    /// <summary>Enters a fee the bank took. It is posted once another person approves it.</summary>
    [HttpPost("guarantees/{id:guid}/fees")]
    [Authorize(PermissionKeys.CanCreateFinanceBankFee)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ChargeFinanceGuaranteeFee(Guid companyId, Guid id, [FromBody] FinanceBankFeeRequest request) => Answer(await books.AskFee(companyId, id, null, request, Actor));

    /// <summary>Enters a deposit the bank took. It is posted once another person approves it.</summary>
    [HttpPost("guarantees/{id:guid}/margin")]
    [Authorize(PermissionKeys.CanCreateFinanceMarginPayment)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PayFinanceGuaranteeMargin(Guid companyId, Guid id, [FromBody] FinanceMarginRequest request) => Answer(await books.AskMargin(companyId, id, request, Actor));

    [HttpPost("guarantees/{id:guid}/margin-returns")]
    [Authorize(PermissionKeys.CanRecordFinanceMarginReturn)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReturnFinanceGuaranteeMargin(Guid companyId, Guid id, [FromBody] FinanceMarginRequest request) => Answer(await books.ReturnMargin(companyId, id, request, Actor));

    /// <summary>Enters what the bank paid out under a guarantee. It is posted once another person approves it.</summary>
    [HttpPost("guarantees/{id:guid}/calls")]
    [Authorize(PermissionKeys.CanCreateFinanceGuaranteeCall)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CallFinanceGuarantee(Guid companyId, Guid id, [FromBody] FinanceGuaranteeCallRequest request) => Answer(await books.AskGuaranteeCall(companyId, id, request, Actor));
}
