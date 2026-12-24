using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>Petty cash boxes, what is paid from them, how they are filled, and counts. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinancePettyCashController(FinancePettyCash boxes, FinanceExpenses documents, FinanceExpenseViews views) : ControllerBase
{
    private static readonly FinanceExpenseKind[] Vouchers = [FinanceExpenseKind.PettyCashVoucher];
    private static readonly FinanceExpenseKind[] Transfers = [FinanceExpenseKind.PettyCashTopUp, FinanceExpenseKind.PettyCashBanking];
    private static readonly FinanceExpenseKind[] Counts = [FinanceExpenseKind.PettyCashCount];
    private static readonly FinanceExpenseKind[] All = [.. Vouchers, .. Transfers, .. Counts];

    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    [HttpGet("companies/{companyId:guid}/petty-cash")]
    [Authorize(PermissionKeys.CanViewFinancePettyCash)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinancePettyCashBoxDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePettyCashBoxes(Guid companyId) => Answer(await boxes.List(companyId, Today, Actor));

    [HttpGet("companies/{companyId:guid}/petty-cash/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinancePettyCash)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinancePettyCashBoxDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePettyCashBox(Guid companyId, Guid id) => Answer(await boxes.Box(companyId, id, Today, Actor));

    [HttpGet("companies/{companyId:guid}/petty-cash/{id:guid}/history")]
    [Authorize(PermissionKeys.CanViewFinancePettyCash)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceExpenseMoveDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePettyCashHistory(Guid companyId, Guid id, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await views.History(companyId, FinanceExpenseRegister.PettyCash, id, page, pageSize, Actor));

    [HttpGet("companies/{companyId:guid}/petty-cash-keepers")]
    [Authorize(PermissionKeys.CanViewFinancePettyCash)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceOptionDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePettyCashKeepers(Guid companyId) => Answer(await boxes.Keepers(companyId, Actor));

    [HttpPost("companies/{companyId:guid}/petty-cash")]
    [Authorize(PermissionKeys.CanCreateFinancePettyCashBox)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinancePettyCashBox(Guid companyId, [FromBody] SaveFinancePettyCashBoxRequest request) => Answer(await boxes.Save(companyId, null, request, Actor));

    [HttpPut("companies/{companyId:guid}/petty-cash/{id:guid}")]
    [Authorize(PermissionKeys.CanEditFinancePettyCashBox)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EditFinancePettyCashBox(Guid companyId, Guid id, [FromBody] SaveFinancePettyCashBoxRequest request) => Answer(await boxes.Save(companyId, id, request, Actor));

    /// <summary>Payments, top-ups, cash taken to the bank and counts.</summary>
    [HttpGet("companies/{companyId:guid}/petty-cash-documents")]
    [Authorize(PermissionKeys.CanViewFinancePettyCash)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceExpenseDocumentDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePettyCashDocuments(Guid companyId, [FromQuery] FinanceExpenseStatus? status = null, [FromQuery] Guid? boxId = null, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await views.List(companyId, All, null, status, boxId, searchQuery, page, pageSize, Actor));

    [HttpGet("companies/{companyId:guid}/petty-cash-documents/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinancePettyCash)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceExpenseDetailDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePettyCashDocument(Guid companyId, Guid id) => Answer(await views.Document(companyId, id, All, null, Today, Actor));

    [HttpPost("companies/{companyId:guid}/petty-cash-vouchers")]
    [Authorize(PermissionKeys.CanCreateFinancePettyCashVoucher)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinancePettyCashVoucher(Guid companyId, [FromBody] SaveFinanceExpenseRequest request) => Answer(await documents.Create(companyId, FinanceExpenseKind.PettyCashVoucher, request, Today, Actor));

    [HttpPost("companies/{companyId:guid}/petty-cash-vouchers/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinancePettyCashVoucher)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinancePettyCashVoucher(Guid companyId, Guid id, [FromBody] ApproveFinanceExpenseRequest request) => Answer(await documents.Approve(companyId, id, Vouchers, request, Today, Actor));

    [HttpPost("companies/{companyId:guid}/petty-cash-vouchers/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinancePettyCashVoucher)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinancePettyCashVoucher(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await documents.Reject(companyId, id, Vouchers, request, Actor));

    [HttpPost("companies/{companyId:guid}/petty-cash-top-ups")]
    [Authorize(PermissionKeys.CanCreateFinancePettyCashTransfer)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinancePettyCashTopUp(Guid companyId, [FromBody] SaveFinanceExpenseRequest request) => Answer(await documents.Create(companyId, FinanceExpenseKind.PettyCashTopUp, request, Today, Actor));

    /// <summary>Cash taken from the box to the bank.</summary>
    [HttpPost("companies/{companyId:guid}/petty-cash-bankings")]
    [Authorize(PermissionKeys.CanCreateFinancePettyCashTransfer)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinancePettyCashBanking(Guid companyId, [FromBody] SaveFinanceExpenseRequest request) => Answer(await documents.Create(companyId, FinanceExpenseKind.PettyCashBanking, request, Today, Actor));

    [HttpPost("companies/{companyId:guid}/petty-cash-transfers/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinancePettyCashTransfer)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinancePettyCashTransfer(Guid companyId, Guid id, [FromBody] ApproveFinanceExpenseRequest request) => Answer(await documents.Approve(companyId, id, Transfers, request, Today, Actor));

    [HttpPost("companies/{companyId:guid}/petty-cash-transfers/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinancePettyCashTransfer)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinancePettyCashTransfer(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await documents.Reject(companyId, id, Transfers, request, Actor));

    /// <summary>Records counted cash. A count that agrees needs no approval.</summary>
    [HttpPost("companies/{companyId:guid}/petty-cash-counts")]
    [Authorize(PermissionKeys.CanCreateFinancePettyCashCount)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinancePettyCashCount(Guid companyId, [FromBody] SaveFinanceExpenseRequest request) => Answer(await documents.Create(companyId, FinanceExpenseKind.PettyCashCount, request, Today, Actor));

    [HttpPost("companies/{companyId:guid}/petty-cash-counts/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinancePettyCashCount)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinancePettyCashCount(Guid companyId, Guid id, [FromBody] ApproveFinanceExpenseRequest request) => Answer(await documents.Approve(companyId, id, Counts, request, Today, Actor));

    [HttpPost("companies/{companyId:guid}/petty-cash-counts/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinancePettyCashCount)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinancePettyCashCount(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await documents.Reject(companyId, id, Counts, request, Actor));
}
