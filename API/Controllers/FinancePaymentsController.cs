using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SHARED;

namespace API.Controllers;

/// <summary>Payment runs from open bills: prepared, approved, sent and confirmed by people. ORYX never connects to a bank. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinancePaymentsController(FinancePaymentRuns runs, FinancePayments payments) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>Open bills that could be paid, and why some cannot.</summary>
    [HttpGet("companies/{companyId:guid}/payment-choices")]
    [Authorize(PermissionKeys.CanCreateFinancePaymentRun)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinancePayableChoiceDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePaymentChoices(Guid companyId, [FromQuery, BindRequired] DateOnly dueTo, [FromQuery, BindRequired] DateOnly payDate, [FromQuery] FinancePaymentMethod method = FinancePaymentMethod.Transfer, [FromQuery] Guid? currencyId = null, [FromQuery] Guid? partyId = null, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await runs.Choices(companyId, dueTo, method, payDate, currencyId, partyId, searchQuery, page, pageSize, Actor));

    [HttpGet("companies/{companyId:guid}/payment-holds")]
    [Authorize(PermissionKeys.CanViewFinancePaymentHolds)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinancePaymentHoldDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePaymentHolds(Guid companyId, [FromQuery] bool releasedToo = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await runs.Holds(companyId, releasedToo, page, pageSize, Actor));

    /// <summary>Stops the payment of one bill, or of everything owed to a supplier.</summary>
    [HttpPost("companies/{companyId:guid}/payment-holds")]
    [Authorize(PermissionKeys.CanHoldFinancePayment)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> HoldFinancePayment(Guid companyId, [FromBody] CreateFinancePaymentHoldRequest request) =>
        Answer(await runs.Hold(companyId, request, Actor));

    [HttpPost("companies/{companyId:guid}/payment-holds/{id:guid}/release")]
    [Authorize(PermissionKeys.CanReleaseFinancePaymentHold)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReleaseFinancePaymentHold(Guid companyId, Guid id, [FromBody] FinanceReasonRequest request) =>
        Answer(await runs.Release(companyId, id, request, Actor));

    [HttpGet("companies/{companyId:guid}/payment-runs")]
    [Authorize(PermissionKeys.CanViewFinancePaymentRuns)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinancePaymentRunSummaryDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePaymentRuns(Guid companyId, [FromQuery] FinanceDecision? status = null, [FromQuery] bool unfinished = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await runs.List(companyId, status, unfinished, page, pageSize, Actor));

    [HttpGet("companies/{companyId:guid}/payment-runs/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinancePaymentRuns)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinancePaymentRunDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePaymentRun(Guid companyId, Guid id) =>
        Answer(await runs.Run(companyId, id, Actor));

    /// <summary>Prepares payments. Nothing is posted.</summary>
    [HttpPost("companies/{companyId:guid}/payment-runs")]
    [Authorize(PermissionKeys.CanCreateFinancePaymentRun)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinancePaymentRun(Guid companyId, [FromBody] CreateFinancePaymentRunRequest request) =>
        Answer(await runs.Create(companyId, request, Actor));

    [HttpPost("companies/{companyId:guid}/payment-runs/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinancePaymentRun)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinancePaymentRun(Guid companyId, Guid id, [FromBody] ApproveFinancePaymentRunRequest request) =>
        Answer(await runs.Approve(companyId, id, request, Actor));

    [HttpPost("companies/{companyId:guid}/payment-runs/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinancePaymentRun)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinancePaymentRun(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) =>
        Answer(await runs.Reject(companyId, id, request, Actor));

    /// <summary>Makes the file for the bank and marks its payments as sent. Asked again, it gives the same file.</summary>
    [HttpPost("companies/{companyId:guid}/payment-runs/{id:guid}/bank-file")]
    [Authorize(PermissionKeys.CanExportFinancePaymentFile)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinancePaymentFileDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> MakeFinancePaymentFile(Guid companyId, Guid id, [FromBody] MakeFinancePaymentFileRequest request) =>
        Answer(await payments.MakeFile(companyId, id, request, Actor));

    /// <summary>Says whether a file is exactly the one ORYX made.</summary>
    [HttpPost("companies/{companyId:guid}/payment-runs/{id:guid}/bank-file/check")]
    [Authorize(PermissionKeys.CanViewFinancePaymentRuns)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinancePaymentFileCheckDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CheckFinancePaymentFile(Guid companyId, Guid id, [FromBody] CheckFinancePaymentFileRequest request) =>
        Answer(await payments.CheckFile(companyId, id, request, Actor));

    /// <summary>Says that payments were given to the bank by hand, or cheques handed over.</summary>
    [HttpPost("companies/{companyId:guid}/payment-runs/{id:guid}/send")]
    [Authorize(PermissionKeys.CanSendFinancePayment)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(int))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SendFinancePayments(Guid companyId, Guid id, [FromBody] SendFinancePaymentsRequest request) =>
        Answer(await payments.Send(companyId, id, request, Actor));

    /// <summary>Records what the bank paid, and posts it.</summary>
    [HttpPost("companies/{companyId:guid}/payments/confirm")]
    [Authorize(PermissionKeys.CanConfirmFinancePaymentPaid)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(int))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ConfirmFinancePaymentsPaid(Guid companyId, [FromBody] ConfirmFinancePaymentsPaidRequest request) =>
        Answer(await payments.Confirm(companyId, request, Actor));

    /// <summary>Records that a payment was not carried out. Its bills are free again.</summary>
    [HttpPost("companies/{companyId:guid}/payments/{id:guid}/fail")]
    [Authorize(PermissionKeys.CanRecordFinancePaymentFailure)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> FailFinancePayment(Guid companyId, Guid id, [FromBody] FinanceReasonRequest request) =>
        Answer(await payments.Fail(companyId, id, request, Actor));

    /// <summary>Records that the money of a paid payment came back.</summary>
    [HttpPost("companies/{companyId:guid}/payments/{id:guid}/return")]
    [Authorize(PermissionKeys.CanRecordFinancePaymentReturn)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReturnFinancePayment(Guid companyId, Guid id, [FromBody] ReturnFinancePaymentRequest request) =>
        Answer(await payments.Return(companyId, id, request, Actor));
}
