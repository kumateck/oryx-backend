using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>Letters of credit and import collections, with their papers. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger/companies/{companyId:guid}")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceTradeCreditsController(FinanceFundings fundings, FinanceFundingBooks books, FinanceFundingViews views) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    [HttpGet("trade-credits")]
    [Authorize(PermissionKeys.CanViewFinanceTradeCredits)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceFundingRowDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceTradeCredits(Guid companyId, [FromQuery] FinanceFundingStatus? status, [FromQuery] string searchQuery, [FromQuery] int page = 1, [FromQuery] int pageSize = 10) => Answer(await views.List(companyId, FinanceFundingGroup.Credits, status, searchQuery, page, pageSize, Actor));

    [HttpGet("trade-credits/options")]
    [Authorize(PermissionKeys.CanCreateFinanceTradeCredit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceFundingOptionsDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceTradeCreditOptions(Guid companyId) => Answer(await views.Options(companyId, Actor));

    [HttpGet("trade-credits/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceTradeCredits)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceFundingDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceTradeCredit(Guid companyId, Guid id) => Answer(await views.Read(companyId, FinanceFundingGroup.Credits, id, Today, Actor));

    /// <summary>Prepares a letter of credit or import collection. Another person approves it.</summary>
    [HttpPost("trade-credits")]
    [Authorize(PermissionKeys.CanCreateFinanceTradeCredit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceTradeCredit(Guid companyId, [FromBody] CreateFinanceFundingRequest request) => Answer(await fundings.Create(companyId, FinanceFundingGroup.Credits, request, Actor));

    [HttpPost("trade-credits/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceTradeCredit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceTradeCredit(Guid companyId, Guid id) => Answer(await fundings.Decide(companyId, FinanceFundingGroup.Credits, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("trade-credits/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceTradeCredit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceTradeCredit(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await fundings.Decide(companyId, FinanceFundingGroup.Credits, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>Prepares new terms. The old ones count until these are approved and the bank confirmed them.</summary>
    [HttpPost("trade-credits/{id:guid}/terms")]
    [Authorize(PermissionKeys.CanEditFinanceTradeCreditTerms)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ChangeFinanceTradeCreditTerms(Guid companyId, Guid id, [FromBody] FinanceFundingTermsRequest request) => Answer(await fundings.ChangeTerms(companyId, FinanceFundingGroup.Credits, id, request, Actor));

    [HttpPost("trade-credits/{id:guid}/terms/{termsId:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceTradeCreditTerms)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceTradeCreditTerms(Guid companyId, Guid id, Guid termsId) => Answer(await fundings.DecideTerms(companyId, FinanceFundingGroup.Credits, id, termsId, FinanceDecision.Approved, null, Actor));

    [HttpPost("trade-credits/{id:guid}/terms/{termsId:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceTradeCreditTerms)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceTradeCreditTerms(Guid companyId, Guid id, Guid termsId, [FromBody] FinanceDecisionRequest request) => Answer(await fundings.DecideTerms(companyId, FinanceFundingGroup.Credits, id, termsId, FinanceDecision.Rejected, request, Actor));

    /// <summary>The bank confirmed an amendment. Its terms count from now on.</summary>
    [HttpPost("trade-credits/{id:guid}/terms/{termsId:guid}/confirm")]
    [Authorize(PermissionKeys.CanRecordFinanceTradeCreditBankStep)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ConfirmFinanceTradeCreditTerms(Guid companyId, Guid id, Guid termsId, [FromBody] FinanceFundingProgressRequest request) => Answer(await fundings.ConfirmTerms(companyId, FinanceFundingGroup.Credits, id, termsId, request, Actor));

    /// <summary>Records that the application went to the bank. ORYX does not send it.</summary>
    [HttpPost("trade-credits/{id:guid}/apply")]
    [Authorize(PermissionKeys.CanRecordFinanceTradeCreditBankStep)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApplyFinanceTradeCredit(Guid companyId, Guid id, [FromBody] FinanceFundingProgressRequest request) => Answer(await fundings.Advance(companyId, FinanceFundingGroup.Credits, id, FinanceFundingStatus.Applied, request, Actor));

    [HttpPost("trade-credits/{id:guid}/issue")]
    [Authorize(PermissionKeys.CanRecordFinanceTradeCreditBankStep)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> IssueFinanceTradeCredit(Guid companyId, Guid id, [FromBody] FinanceFundingProgressRequest request) => Answer(await fundings.Advance(companyId, FinanceFundingGroup.Credits, id, FinanceFundingStatus.Issued, request, Actor));

    [HttpPost("trade-credits/{id:guid}/close")]
    [Authorize(PermissionKeys.CanCloseFinanceTradeCredit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CloseFinanceTradeCredit(Guid companyId, Guid id, [FromBody] CloseFinanceFundingRequest request) => Answer(await fundings.Close(companyId, FinanceFundingGroup.Credits, id, request, Actor));

    /// <summary>Enters a fee the bank took. It is posted once another person approves it.</summary>
    [HttpPost("trade-credits/{id:guid}/fees")]
    [Authorize(PermissionKeys.CanCreateFinanceBankFee)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ChargeFinanceTradeCreditFee(Guid companyId, Guid id, [FromBody] FinanceBankFeeRequest request) => Answer(await books.AskFee(companyId, id, null, request, Actor));

    /// <summary>Enters a deposit the bank took. It is posted once another person approves it.</summary>
    [HttpPost("trade-credits/{id:guid}/margin")]
    [Authorize(PermissionKeys.CanCreateFinanceMarginPayment)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PayFinanceTradeCreditMargin(Guid companyId, Guid id, [FromBody] FinanceMarginRequest request) => Answer(await books.AskMargin(companyId, id, request, Actor));

    [HttpPost("trade-credits/{id:guid}/margin-returns")]
    [Authorize(PermissionKeys.CanRecordFinanceMarginReturn)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReturnFinanceTradeCreditMargin(Guid companyId, Guid id, [FromBody] FinanceMarginRequest request) => Answer(await books.ReturnMargin(companyId, id, request, Actor));

    /// <summary>Purchase orders a credit can pay. They are only read.</summary>
    [HttpGet("trade-credits/orders")]
    [Authorize(PermissionKeys.CanCreateFinanceTradeCredit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceFundingSourceDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceTradeCreditOrders(Guid companyId, [FromQuery] string searchQuery) => Answer(await views.Orders(companyId, searchQuery, Actor));

    [HttpGet("trade-credits/{id:guid}/shipments")]
    [Authorize(PermissionKeys.CanReceiveFinanceTradeDocuments)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceFundingSourceDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceTradeCreditShipments(Guid companyId, Guid id, [FromQuery] string searchQuery) => Answer(await views.Shipments(companyId, id, searchQuery, Actor));

    [HttpPost("trade-credits/{id:guid}/documents")]
    [Authorize(PermissionKeys.CanReceiveFinanceTradeDocuments)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReceiveFinanceTradeDocuments(Guid companyId, Guid id, [FromBody] ReceiveFinanceDocumentsRequest request) => Answer(await fundings.ReceiveDocuments(companyId, id, request, Actor));

    /// <summary>Accepts papers that agree with the credit. It says nothing about the quality of the goods.</summary>
    [HttpPost("trade-credits/{id:guid}/documents/{documentsId:guid}/accept")]
    [Authorize(PermissionKeys.CanAcceptFinanceTradeDocuments)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AcceptFinanceTradeDocuments(Guid companyId, Guid id, Guid documentsId, [FromBody] AnswerFinanceDocumentsRequest request) => Answer(await books.AcceptDocuments(companyId, id, documentsId, request, false, Actor));

    /// <summary>Accepts papers although they differ from the credit. That gives up a protection.</summary>
    [HttpPost("trade-credits/{id:guid}/documents/{documentsId:guid}/accept-differences")]
    [Authorize(PermissionKeys.CanAcceptFinanceTradeDocumentDifferences)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AcceptFinanceTradeDocumentDifferences(Guid companyId, Guid id, Guid documentsId, [FromBody] AnswerFinanceDocumentsRequest request) => Answer(await books.AcceptDocuments(companyId, id, documentsId, request, true, Actor));

    [HttpPost("trade-credits/{id:guid}/documents/{documentsId:guid}/refuse")]
    [Authorize(PermissionKeys.CanRefuseFinanceTradeDocuments)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RefuseFinanceTradeDocuments(Guid companyId, Guid id, Guid documentsId, [FromBody] AnswerFinanceDocumentsRequest request) => Answer(await fundings.RefuseDocuments(companyId, id, documentsId, request, Actor));

    /// <summary>Enters what the bank took for accepted papers. It is posted once another person approves it.</summary>
    [HttpPost("trade-credits/{id:guid}/documents/{documentsId:guid}/payments")]
    [Authorize(PermissionKeys.CanCreateFinanceTradeDocumentPayment)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PayFinanceTradeDocuments(Guid companyId, Guid id, Guid documentsId, [FromBody] PayFinanceDocumentsRequest request) => Answer(await books.AskPapers(companyId, id, documentsId, request, Actor));
}
