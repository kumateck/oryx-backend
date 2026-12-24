using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SHARED;

namespace API.Controllers;

/// <summary>Money received, transfers between bank accounts, bank statements, reconciliation and the cash position. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceBankController(FinanceReceipts receipts, FinanceBankStatements statements, FinanceBankMatching matching, FinanceBankReconciliations reconciliations, FinanceCashPosition cash) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    [HttpGet("companies/{companyId:guid}/receipts")]
    [Authorize(PermissionKeys.CanViewFinanceReceipts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceReceiptDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceReceipts(Guid companyId, [FromQuery] Guid? bankAccountId = null, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await receipts.List(companyId, bankAccountId, searchQuery, page, pageSize, Actor));

    /// <summary>Records money from a customer, and posts it unless the company asks for a second person.</summary>
    [HttpPost("companies/{companyId:guid}/receipts")]
    [Authorize(PermissionKeys.CanRecordFinanceReceipt)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceMoneyRecordedDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RecordFinanceReceipt(Guid companyId, [FromBody] CreateFinanceReceiptRequest request) =>
        Answer(await receipts.Record(companyId, request, Actor));

    /// <summary>Records that a cheque bounced or a transfer was taken back.</summary>
    [HttpPost("companies/{companyId:guid}/receipts/{id:guid}/return")]
    [Authorize(PermissionKeys.CanRecordFinanceReceiptReturn)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReturnFinanceReceipt(Guid companyId, Guid id, [FromBody] ReturnFinancePaymentRequest request) =>
        Answer(await receipts.Return(companyId, id, request, Actor));

    [HttpGet("companies/{companyId:guid}/bank-transfers")]
    [Authorize(PermissionKeys.CanViewFinanceBankTransfers)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceBankTransferDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceBankTransfers(Guid companyId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await receipts.Transfers(companyId, page, pageSize, Actor));

    /// <summary>Records money moved between two bank accounts, and posts it unless the company asks for a second person.</summary>
    [HttpPost("companies/{companyId:guid}/bank-transfers")]
    [Authorize(PermissionKeys.CanRecordFinanceBankTransfer)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceMoneyRecordedDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RecordFinanceBankTransfer(Guid companyId, [FromBody] RecordFinanceBankTransferRequest request) =>
        Answer(await receipts.Transfer(companyId, request, Actor));

    [HttpGet("companies/{companyId:guid}/bank-accounts/{id:guid}/statements")]
    [Authorize(PermissionKeys.CanViewFinanceBankReconciliation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceBankStatementDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceBankStatements(Guid companyId, Guid id, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await statements.List(companyId, id, page, pageSize, Actor));

    /// <summary>Reads a statement file and says what it holds. Nothing is saved.</summary>
    [HttpPost("companies/{companyId:guid}/bank-accounts/{id:guid}/statements/preview")]
    [Authorize(PermissionKeys.CanImportFinanceBankStatement)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceStatementPreviewDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PreviewFinanceBankStatement(Guid companyId, Guid id, [FromBody] ImportFinanceBankStatementRequest request) =>
        Answer(await statements.Preview(companyId, id, request, Actor));

    [HttpPost("companies/{companyId:guid}/bank-accounts/{id:guid}/statements")]
    [Authorize(PermissionKeys.CanImportFinanceBankStatement)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ImportFinanceBankStatement(Guid companyId, Guid id, [FromBody] ImportFinanceBankStatementRequest request) =>
        Answer(await statements.Import(companyId, id, request, Actor));

    /// <summary>Lines of the bank without a match, with what they could be.</summary>
    [HttpGet("companies/{companyId:guid}/bank-accounts/{id:guid}/lines")]
    [Authorize(PermissionKeys.CanViewFinanceBankReconciliation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceBankLineSuggestionDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceBankLines(Guid companyId, Guid id, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await matching.Lines(companyId, id, page, pageSize, Actor));

    /// <summary>Lines of the ledger the bank has not shown yet.</summary>
    [HttpGet("companies/{companyId:guid}/bank-accounts/{id:guid}/ledger-lines")]
    [Authorize(PermissionKeys.CanViewFinanceBankReconciliation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceBankLedgerLineDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceBankLedgerLines(Guid companyId, Guid id, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await matching.LedgerLines(companyId, id, searchQuery, page, pageSize, Actor));

    [HttpGet("companies/{companyId:guid}/bank-accounts/{id:guid}/matches")]
    [Authorize(PermissionKeys.CanViewFinanceBankReconciliation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceBankMatchDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceBankMatches(Guid companyId, Guid id, [FromQuery] bool undoneToo = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await matching.Matches(companyId, id, undoneToo, page, pageSize, Actor));

    [HttpPost("companies/{companyId:guid}/bank-accounts/{id:guid}/matches")]
    [Authorize(PermissionKeys.CanMatchFinanceBankLine)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> MatchFinanceBankLines(Guid companyId, Guid id, [FromBody] MatchFinanceBankLinesRequest request) =>
        Answer(await matching.Match(companyId, id, request, Actor));

    /// <summary>Accepts the suggestions ORYX is sure about.</summary>
    [HttpPost("companies/{companyId:guid}/bank-accounts/{id:guid}/matches/accept")]
    [Authorize(PermissionKeys.CanMatchFinanceBankLine)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(int))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AcceptFinanceBankSuggestions(Guid companyId, Guid id, [FromBody] AcceptFinanceBankSuggestionsRequest request) =>
        Answer(await matching.Accept(companyId, id, request, Actor));

    [HttpPost("companies/{companyId:guid}/bank-matches/{id:guid}/undo")]
    [Authorize(PermissionKeys.CanUndoFinanceBankMatch)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UndoFinanceBankMatch(Guid companyId, Guid id, [FromBody] FinanceReasonRequest request) =>
        Answer(await matching.Undo(companyId, id, request, Actor));

    /// <summary>Posts a charge or interest from the line of the bank that shows it.</summary>
    [HttpPost("companies/{companyId:guid}/bank-lines/{id:guid}/cost")]
    [Authorize(PermissionKeys.CanPostFinanceBankCharge)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PostFinanceBankCost(Guid companyId, Guid id, [FromBody] PostFinanceBankCostRequest request) =>
        Answer(await matching.PostCost(companyId, id, request, Actor));

    /// <summary>Says why a line of the bank is not in the books yet.</summary>
    [HttpPost("companies/{companyId:guid}/bank-lines/{id:guid}/explain")]
    [Authorize(PermissionKeys.CanExplainFinanceBankLine)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ExplainFinanceBankLine(Guid companyId, Guid id, [FromBody] FinanceReasonRequest request) =>
        Answer(await matching.Explain(companyId, id, request, Actor));

    /// <summary>Why the bank and the ledger differ, on any day.</summary>
    [HttpGet("companies/{companyId:guid}/bank-accounts/{id:guid}/report")]
    [Authorize(PermissionKeys.CanViewFinanceBankReconciliation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceBankReportDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceBankReport(Guid companyId, Guid id, [FromQuery, BindRequired] DateOnly asOf) =>
        Answer(await reconciliations.Report(companyId, id, asOf, Actor));

    [HttpGet("companies/{companyId:guid}/bank-accounts/{id:guid}/reconciliations")]
    [Authorize(PermissionKeys.CanViewFinanceBankReconciliation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceBankReconciliationDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceBankReconciliations(Guid companyId, Guid id, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await reconciliations.List(companyId, id, page, pageSize, Actor));

    [HttpPost("companies/{companyId:guid}/bank-accounts/{id:guid}/reconciliations")]
    [Authorize(PermissionKeys.CanPrepareFinanceBankReconciliation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PrepareFinanceBankReconciliation(Guid companyId, Guid id, [FromBody] PrepareFinanceBankReconciliationRequest request) =>
        Answer(await reconciliations.Prepare(companyId, id, request, Actor));

    /// <summary>The statement of differences exactly as it was signed.</summary>
    [HttpGet("companies/{companyId:guid}/bank-reconciliations/{id:guid}/report")]
    [Authorize(PermissionKeys.CanViewFinanceBankReconciliation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceBankReportDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceBankReconciliationReport(Guid companyId, Guid id) =>
        Answer(await reconciliations.Kept(companyId, id, Actor));

    [HttpPost("companies/{companyId:guid}/bank-reconciliations/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceBankReconciliation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceBankReconciliation(Guid companyId, Guid id) =>
        Answer(await reconciliations.Approve(companyId, id, Actor));

    [HttpPost("companies/{companyId:guid}/bank-reconciliations/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceBankReconciliation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceBankReconciliation(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) =>
        Answer(await reconciliations.Reject(companyId, id, request, Actor));

    [HttpPost("companies/{companyId:guid}/bank-reconciliations/{id:guid}/reopen")]
    [Authorize(PermissionKeys.CanReopenFinanceBankReconciliation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReopenFinanceBankReconciliation(Guid companyId, Guid id, [FromBody] FinanceReasonRequest request) =>
        Answer(await reconciliations.Reopen(companyId, id, request, Actor));

    /// <summary>What is in the bank accounts, and what open bills and invoices will take and bring in 13 weeks.</summary>
    [HttpGet("companies/{companyId:guid}/cash-position")]
    [Authorize(PermissionKeys.CanViewFinanceCashPosition)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceCashPositionDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceCashPosition(Guid companyId) =>
        Answer(await cash.Get(companyId, Actor));
}
