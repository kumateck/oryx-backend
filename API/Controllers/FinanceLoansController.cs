using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>Loans and trade loans. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger/companies/{companyId:guid}")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceLoansController(FinanceFundings fundings, FinanceFundingBooks books, FinanceFundingViews views) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    [HttpGet("loans")]
    [Authorize(PermissionKeys.CanViewFinanceLoans)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceFundingRowDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceLoans(Guid companyId, [FromQuery] FinanceFundingStatus? status, [FromQuery] string searchQuery, [FromQuery] int page = 1, [FromQuery] int pageSize = 10) => Answer(await views.List(companyId, FinanceFundingGroup.Loans, status, searchQuery, page, pageSize, Actor));

    [HttpGet("loans/options")]
    [Authorize(PermissionKeys.CanCreateFinanceLoan)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceFundingOptionsDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceLoanOptions(Guid companyId) => Answer(await views.Options(companyId, Actor));

    [HttpGet("loans/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceLoans)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceFundingDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceLoan(Guid companyId, Guid id) => Answer(await views.Read(companyId, FinanceFundingGroup.Loans, id, Today, Actor));

    /// <summary>Prepares a loan. Another person approves it.</summary>
    [HttpPost("loans")]
    [Authorize(PermissionKeys.CanCreateFinanceLoan)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceLoan(Guid companyId, [FromBody] CreateFinanceFundingRequest request) => Answer(await fundings.Create(companyId, FinanceFundingGroup.Loans, request, Actor));

    [HttpPost("loans/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceLoan)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceLoan(Guid companyId, Guid id) => Answer(await fundings.Decide(companyId, FinanceFundingGroup.Loans, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("loans/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceLoan)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceLoan(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await fundings.Decide(companyId, FinanceFundingGroup.Loans, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>Prepares new terms. The old ones count until these are approved.</summary>
    [HttpPost("loans/{id:guid}/terms")]
    [Authorize(PermissionKeys.CanEditFinanceLoanTerms)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ChangeFinanceLoanTerms(Guid companyId, Guid id, [FromBody] FinanceFundingTermsRequest request) => Answer(await fundings.ChangeTerms(companyId, FinanceFundingGroup.Loans, id, request, Actor));

    [HttpPost("loans/{id:guid}/terms/{termsId:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceLoanTerms)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceLoanTerms(Guid companyId, Guid id, Guid termsId) => Answer(await fundings.DecideTerms(companyId, FinanceFundingGroup.Loans, id, termsId, FinanceDecision.Approved, null, Actor));

    [HttpPost("loans/{id:guid}/terms/{termsId:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceLoanTerms)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceLoanTerms(Guid companyId, Guid id, Guid termsId, [FromBody] FinanceDecisionRequest request) => Answer(await fundings.DecideTerms(companyId, FinanceFundingGroup.Loans, id, termsId, FinanceDecision.Rejected, request, Actor));

    [HttpPost("loans/{id:guid}/close")]
    [Authorize(PermissionKeys.CanCloseFinanceLoan)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CloseFinanceLoan(Guid companyId, Guid id, [FromBody] CloseFinanceFundingRequest request) => Answer(await fundings.Close(companyId, FinanceFundingGroup.Loans, id, request, Actor));

    /// <summary>Enters a fee the bank took. It is posted once another person approves it.</summary>
    [HttpPost("loans/{id:guid}/fees")]
    [Authorize(PermissionKeys.CanCreateFinanceBankFee)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ChargeFinanceLoanFee(Guid companyId, Guid id, [FromBody] FinanceBankFeeRequest request) => Answer(await books.AskFee(companyId, id, null, request, Actor));

    /// <summary>What a loan owes on a day, to compare with the bank's advice.</summary>
    [HttpGet("loans/{id:guid}/position")]
    [Authorize(PermissionKeys.CanCreateFinanceLoanRepayment)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceLoanPositionDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceLoanPosition(Guid companyId, Guid id, [FromQuery] DateOnly asOf) => Answer(await views.Position(companyId, id, asOf, Actor));

    /// <summary>Whom a bank can pay directly from a loan.</summary>
    [HttpGet("loans/suppliers")]
    [Authorize(PermissionKeys.CanRecordFinanceLoanDrawing)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceNameDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceLoanSuppliers(Guid companyId) => Answer(await views.Names(companyId, Actor));

    [HttpPost("loans/{id:guid}/drawings")]
    [Authorize(PermissionKeys.CanRecordFinanceLoanDrawing)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DrawFinanceLoan(Guid companyId, Guid id, [FromBody] DrawFinanceLoanRequest request) => Answer(await books.Draw(companyId, id, request, Actor));

    /// <summary>Enters what the bank took. It is posted once another person approves it.</summary>
    [HttpPost("loans/{id:guid}/repayments")]
    [Authorize(PermissionKeys.CanCreateFinanceLoanRepayment)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RepayFinanceLoan(Guid companyId, Guid id, [FromBody] RepayFinanceLoanRequest request) => Answer(await books.AskRepayment(companyId, id, request, Actor));

    [HttpPost("loans/{id:guid}/interest")]
    [Authorize(PermissionKeys.CanPostFinanceLoanInterest)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PostFinanceLoanInterest(Guid companyId, Guid id, [FromBody] AccrueFinanceInterestRequest request) => Answer(await books.Accrue(companyId, id, request, Actor));

    /// <summary>Posts interest and the split by due date for every running loan. Running it again posts nothing twice.</summary>
    [HttpPost("loans/month-end")]
    [Authorize(PermissionKeys.CanPostFinanceLoanInterest)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceMonthEndDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PostFinanceLoansMonthEnd(Guid companyId, [FromBody] AccrueFinanceInterestRequest request) => Answer(await books.MonthEnd(companyId, request, Actor));
}
