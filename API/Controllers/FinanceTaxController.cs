using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SHARED;

namespace API.Controllers;

/// <summary>Tax codes, tax reports, returns and income tax. Preview, not official books and not checked by a tax adviser. Nothing is sent to a tax office.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceTaxController(FinanceTaxCodes codes, FinanceTaxes taxes, FinanceTaxReports reports, FinanceTaxReturns returns, FinanceIncomeTax income) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>Every tax code with its versions and rates.</summary>
    [HttpGet("companies/{companyId:guid}/tax/codes")]
    [Authorize(PermissionKeys.CanViewFinanceTaxCodes)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceTaxCodeDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceTaxCodes(Guid companyId) => Answer(await codes.List(companyId, Actor));

    /// <summary>Prepares a tax code or its next version.</summary>
    [HttpPost("companies/{companyId:guid}/tax/codes")]
    [Authorize(PermissionKeys.CanCreateFinanceTaxCode)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceTaxCode(Guid companyId, [FromBody] CreateFinanceTaxCodeRequest request) => Answer(await codes.Create(companyId, request, Actor));

    /// <summary>Approves a tax code another person entered.</summary>
    [HttpPost("companies/{companyId:guid}/tax/codes/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceTaxCode)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceTaxCode(Guid companyId, Guid id) => Answer(await codes.Decide(companyId, id, FinanceDecision.Approved, null, Actor));

    /// <summary>Rejects a tax code with a reason.</summary>
    [HttpPost("companies/{companyId:guid}/tax/codes/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceTaxCode)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceTaxCode(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await codes.Decide(companyId, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>What tax a line has on a day. It saves nothing.</summary>
    [HttpPost("companies/{companyId:guid}/tax/quote")]
    [Authorize(PermissionKeys.CanViewFinanceTaxCodes)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceTaxQuoteDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> QuoteFinanceTax(Guid companyId, [FromBody] FinanceTaxQuoteRequest request) => Answer(await taxes.Quote(companyId, request, Actor));

    /// <summary>Enters a purchase, sale or import with tax. Its entry waits for another person.</summary>
    [HttpPost("companies/{companyId:guid}/tax/documents")]
    [Authorize(PermissionKeys.CanCreateFinanceTaxDocument)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceTaxDocument(Guid companyId, [FromBody] CreateFinanceTaxDocumentRequest request) => Answer(await taxes.Enter(companyId, request, Actor));

    /// <summary>Tax by code beside the ledger accounts, on any day.</summary>
    [HttpGet("companies/{companyId:guid}/tax/report")]
    [Authorize(PermissionKeys.CanViewFinanceTaxReports)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceTaxReportDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceTaxReport(Guid companyId, [FromQuery, BindRequired] DateOnly asOf, [FromQuery] DateOnly? from = null) => Answer(await reports.Report(companyId, from, asOf, Actor));

    /// <summary>The tax lines behind the report.</summary>
    [HttpGet("companies/{companyId:guid}/tax/lines")]
    [Authorize(PermissionKeys.CanViewFinanceTaxReports)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceTaxLineDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceTaxLines(Guid companyId, [FromQuery, BindRequired] DateOnly asOf, [FromQuery] FinanceTaxLineView view = FinanceTaxLineView.All, [FromQuery] DateOnly? from = null, [FromQuery] string code = null, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await reports.Lines(companyId, view, from, asOf, code, searchQuery, page, pageSize, Actor));

    /// <summary>Adds the number that proves a tax line. It can be given once.</summary>
    [HttpPost("companies/{companyId:guid}/tax/lines/{id:guid}/evidence")]
    [Authorize(PermissionKeys.CanEditFinanceTaxEvidence)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SetFinanceTaxEvidence(Guid companyId, Guid id, [FromBody] SetFinanceTaxEvidenceRequest request) => Answer(await reports.SetEvidence(companyId, id, request, Actor));

    /// <summary>Gives a supplier a certificate for tax kept back.</summary>
    [HttpPost("companies/{companyId:guid}/tax/lines/{id:guid}/certificate")]
    [Authorize(PermissionKeys.CanIssueFinanceTaxCertificate)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(string))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> IssueFinanceTaxCertificate(Guid companyId, Guid id, [FromBody] IssueFinanceTaxCertificateRequest request) => Answer(await reports.IssueCertificate(companyId, id, request, Actor));

    /// <summary>Tax numbers and exemptions of customers and suppliers.</summary>
    [HttpGet("companies/{companyId:guid}/tax/parties")]
    [Authorize(PermissionKeys.CanViewFinanceTaxParties)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceTaxPartyDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceTaxParties(Guid companyId, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await reports.Parties(companyId, searchQuery, page, pageSize, Actor));

    /// <summary>Changes the tax details of a customer or supplier.</summary>
    [HttpPut("companies/{companyId:guid}/tax/parties/{partyId:guid}")]
    [Authorize(PermissionKeys.CanEditFinanceTaxParty)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EditFinanceTaxParty(Guid companyId, Guid partyId, [FromBody] EditFinanceTaxPartyRequest request) => Answer(await reports.EditParty(companyId, partyId, request, Actor));

    /// <summary>The returns the country pack knows.</summary>
    [HttpGet("companies/{companyId:guid}/tax/return-kinds")]
    [Authorize(PermissionKeys.CanViewFinanceTaxReturns)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceTaxReturnChoiceDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceTaxReturnKinds(Guid companyId) => Answer(await returns.Kinds(companyId, Actor));

    /// <summary>Every return with its state.</summary>
    [HttpGet("companies/{companyId:guid}/tax/returns")]
    [Authorize(PermissionKeys.CanViewFinanceTaxReturns)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceTaxReturnDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceTaxReturns(Guid companyId) => Answer(await returns.List(companyId, Actor));

    /// <summary>What a return would hold now.</summary>
    [HttpGet("companies/{companyId:guid}/tax/returns/preview")]
    [Authorize(PermissionKeys.CanViewFinanceTaxReturns)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceTaxReturnPreviewDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> PreviewFinanceTaxReturn(Guid companyId, [FromQuery, BindRequired] string kind, [FromQuery, BindRequired] DateOnly month) => Answer(await returns.Preview(companyId, kind, month, Actor));

    /// <summary>Prepares a return and the entry that settles it.</summary>
    [HttpPost("companies/{companyId:guid}/tax/returns")]
    [Authorize(PermissionKeys.CanCreateFinanceTaxReturn)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PrepareFinanceTaxReturn(Guid companyId, [FromBody] PrepareFinanceTaxReturnRequest request) => Answer(await returns.Prepare(companyId, request, Today, Actor));

    /// <summary>Approves a return, posts its entry and locks its month.</summary>
    [HttpPost("companies/{companyId:guid}/tax/returns/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceTaxReturn)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceTaxReturn(Guid companyId, Guid id) => Answer(await returns.Decide(companyId, id, FinanceDecision.Approved, null, Actor));

    /// <summary>Rejects a return with a reason.</summary>
    [HttpPost("companies/{companyId:guid}/tax/returns/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceTaxReturn)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceTaxReturn(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await returns.Decide(companyId, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>Notes the receipt of the tax office. ORYX itself files nothing.</summary>
    [HttpPost("companies/{companyId:guid}/tax/returns/{id:guid}/filing")]
    [Authorize(PermissionKeys.CanRecordFinanceTaxFiling)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RecordFinanceTaxFiling(Guid companyId, Guid id, [FromBody] RecordFinanceTaxFilingRequest request) => Answer(await returns.RecordFiling(companyId, id, request, Actor));

    /// <summary>Money paid to the tax office.</summary>
    [HttpGet("companies/{companyId:guid}/tax/payments")]
    [Authorize(PermissionKeys.CanViewFinanceTaxReturns)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceTaxPaymentDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceTaxPayments(Guid companyId) => Answer(await returns.PaymentList(companyId, Actor));

    /// <summary>Records money a person paid to the tax office. Its entry waits for another person.</summary>
    [HttpPost("companies/{companyId:guid}/tax/payments")]
    [Authorize(PermissionKeys.CanCreateFinanceTaxPayment)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceTaxPayment(Guid companyId, [FromBody] CreateFinanceTaxPaymentRequest request) => Answer(await returns.Pay(companyId, request, Actor));

    /// <summary>The days something is due at the tax office.</summary>
    [HttpGet("companies/{companyId:guid}/tax/calendar")]
    [Authorize(PermissionKeys.CanViewFinanceTaxReturns)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceTaxDueDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceTaxCalendar(Guid companyId) => Answer(await returns.Calendar(companyId, Today, Actor));

    /// <summary>Every income tax estimate and calculation.</summary>
    [HttpGet("companies/{companyId:guid}/tax/income-tax")]
    [Authorize(PermissionKeys.CanViewFinanceIncomeTax)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceIncomeTaxPaperDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceIncomeTax(Guid companyId) => Answer(await income.List(companyId, Actor));

    /// <summary>Prepares an income tax estimate or calculation.</summary>
    [HttpPost("companies/{companyId:guid}/tax/income-tax")]
    [Authorize(PermissionKeys.CanCreateFinanceIncomeTax)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PrepareFinanceIncomeTax(Guid companyId, [FromBody] PrepareFinanceIncomeTaxRequest request) => Answer(await income.Prepare(companyId, request, Actor));

    /// <summary>Approves an income tax calculation and posts its entry.</summary>
    [HttpPost("companies/{companyId:guid}/tax/income-tax/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceIncomeTax)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceIncomeTax(Guid companyId, Guid id) => Answer(await income.Decide(companyId, id, FinanceDecision.Approved, null, Actor));

    /// <summary>Rejects an income tax calculation with a reason.</summary>
    [HttpPost("companies/{companyId:guid}/tax/income-tax/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceIncomeTax)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceIncomeTax(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await income.Decide(companyId, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>How the income tax calculation treats each income and expense account.</summary>
    [HttpGet("companies/{companyId:guid}/tax/account-labels")]
    [Authorize(PermissionKeys.CanViewFinanceIncomeTax)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceTaxAccountLabelDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceTaxAccountLabels(Guid companyId) => Answer(await income.Labels(companyId, Actor));

    /// <summary>Decides how the income tax calculation treats an account.</summary>
    [HttpPut("companies/{companyId:guid}/tax/account-labels/{accountId:guid}")]
    [Authorize(PermissionKeys.CanEditFinanceTaxAccountLabels)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SetFinanceTaxAccountLabel(Guid companyId, Guid accountId, [FromBody] SetFinanceTaxAccountLabelRequest request) => Answer(await income.SetLabel(companyId, accountId, request, Actor));
}
