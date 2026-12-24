using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>What a company chooses about its payments, and the receipts and transfers that wait for a second person because of it. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinancePaymentSetupController(FinancePaymentSetup setup, FinanceReceipts receipts) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>What counts now, and the versions before it.</summary>
    [HttpGet("companies/{companyId:guid}/payment-settings")]
    [Authorize(PermissionKeys.CanViewFinancePaymentSettings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinancePaymentSettingsDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePaymentSettings(Guid companyId) =>
        Answer(await setup.Read(companyId, Actor));

    /// <summary>Asks for other settings. The ones in use count until another person approves.</summary>
    [HttpPost("companies/{companyId:guid}/payment-settings")]
    [Authorize(PermissionKeys.CanEditFinancePaymentSettings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AskFinancePaymentSettings(Guid companyId, [FromBody] AskFinancePaymentSettingsRequest request) =>
        Answer(await setup.Ask(companyId, request, Actor));

    [HttpPost("companies/{companyId:guid}/payment-settings/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinancePaymentSettings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinancePaymentSettings(Guid companyId, Guid id) =>
        Answer(await setup.Decide(companyId, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("companies/{companyId:guid}/payment-settings/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinancePaymentSettings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinancePaymentSettings(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) =>
        Answer(await setup.Decide(companyId, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>The payment file set-ups of a bank account, newest first. None means the standard files.</summary>
    [HttpGet("companies/{companyId:guid}/bank-accounts/{id:guid}/file-setups")]
    [Authorize(PermissionKeys.CanViewFinancePaymentFileSetups)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinancePaymentFileSetupDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePaymentFileSetups(Guid companyId, Guid id) =>
        Answer(await setup.Files(companyId, id, Actor));

    /// <summary>Asks for another payment file. The one in use counts until another person approves.</summary>
    [HttpPost("companies/{companyId:guid}/bank-accounts/{id:guid}/file-setups")]
    [Authorize(PermissionKeys.CanEditFinancePaymentFileSetup)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AskFinancePaymentFileSetup(Guid companyId, Guid id, [FromBody] AskFinancePaymentFileSetupRequest request) =>
        Answer(await setup.AskFile(companyId, id, request, Actor));

    [HttpPost("companies/{companyId:guid}/bank-file-setups/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinancePaymentFileSetup)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinancePaymentFileSetup(Guid companyId, Guid id) =>
        Answer(await setup.DecideFile(companyId, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("companies/{companyId:guid}/bank-file-setups/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinancePaymentFileSetup)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinancePaymentFileSetup(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) =>
        Answer(await setup.DecideFile(companyId, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>Receipts that wait for a second person, or were decided.</summary>
    [HttpGet("companies/{companyId:guid}/waiting-receipts")]
    [Authorize(PermissionKeys.CanViewWaitingFinanceReceipts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceMoneyRequestDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetWaitingFinanceReceipts(Guid companyId, [FromQuery] FinanceDecision? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await receipts.Requests(companyId, FinanceMoneyRequestKind.Receipt, status, page, pageSize, Actor));

    /// <summary>Approves it, which posts it.</summary>
    [HttpPost("companies/{companyId:guid}/waiting-receipts/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceReceipt)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceReceipt(Guid companyId, Guid id) =>
        Answer(await receipts.Decide(companyId, FinanceMoneyRequestKind.Receipt, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("companies/{companyId:guid}/waiting-receipts/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceReceipt)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceReceipt(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) =>
        Answer(await receipts.Decide(companyId, FinanceMoneyRequestKind.Receipt, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>Bank transfers that wait for a second person, or were decided.</summary>
    [HttpGet("companies/{companyId:guid}/waiting-bank-transfers")]
    [Authorize(PermissionKeys.CanViewWaitingFinanceBankTransfers)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceMoneyRequestDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetWaitingFinanceBankTransfers(Guid companyId, [FromQuery] FinanceDecision? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await receipts.Requests(companyId, FinanceMoneyRequestKind.Transfer, status, page, pageSize, Actor));

    /// <summary>Approves it, which posts it.</summary>
    [HttpPost("companies/{companyId:guid}/waiting-bank-transfers/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceBankTransfer)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceBankTransfer(Guid companyId, Guid id) =>
        Answer(await receipts.Decide(companyId, FinanceMoneyRequestKind.Transfer, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("companies/{companyId:guid}/waiting-bank-transfers/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceBankTransfer)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceBankTransfer(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) =>
        Answer(await receipts.Decide(companyId, FinanceMoneyRequestKind.Transfer, id, FinanceDecision.Rejected, request, Actor));
}
