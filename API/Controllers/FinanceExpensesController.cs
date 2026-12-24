using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>Expense claims with their receipts, and advances to staff. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceExpensesController(FinanceExpenses documents, FinanceExpenseViews views, FinanceExpenseReceipts receipts, FinanceExpenseSetup setup) : ControllerBase
{
    private static readonly FinanceExpenseKind[] Own = [FinanceExpenseKind.Claim, FinanceExpenseKind.Advance];
    private static readonly FinanceExpenseKind[] Claims = [FinanceExpenseKind.Claim];
    private static readonly FinanceExpenseKind[] Advances = [FinanceExpenseKind.Advance];
    private static readonly FinanceExpenseKind[] Returns = [FinanceExpenseKind.AdvanceReturn];

    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>The claims and advances of the person signed in, and those they entered for others.</summary>
    [HttpGet("companies/{companyId:guid}/my-expenses")]
    [Authorize(PermissionKeys.CanViewOwnFinanceExpenses)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceExpenseDocumentDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetMyFinanceExpenses(Guid companyId, [FromQuery] FinanceExpenseStatus? status = null, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await views.List(companyId, Own, Actor, status, null, searchQuery, page, pageSize, Actor));

    [HttpGet("companies/{companyId:guid}/my-expenses/{id:guid}")]
    [Authorize(PermissionKeys.CanViewOwnFinanceExpenses)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceExpenseDetailDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetMyFinanceExpense(Guid companyId, Guid id) => Answer(await views.Document(companyId, id, Own, Actor, Today, Actor));

    [HttpGet("companies/{companyId:guid}/expense-claims")]
    [Authorize(PermissionKeys.CanViewFinanceExpenseClaims)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceExpenseDocumentDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceExpenseClaims(Guid companyId, [FromQuery] FinanceExpenseStatus? status = null, [FromQuery] Guid? employeeId = null, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await views.List(companyId, Claims, null, status, employeeId, searchQuery, page, pageSize, Actor));

    [HttpGet("companies/{companyId:guid}/expense-claims/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceExpenseClaims)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceExpenseDetailDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceExpenseClaim(Guid companyId, Guid id) => Answer(await views.Document(companyId, id, Claims, null, Today, Actor));

    /// <summary>Starts a claim as a draft.</summary>
    [HttpPost("companies/{companyId:guid}/expense-claims")]
    [Authorize(PermissionKeys.CanCreateFinanceExpenseClaim)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceExpenseClaim(Guid companyId, [FromBody] SaveFinanceExpenseRequest request) => Answer(await documents.Create(companyId, FinanceExpenseKind.Claim, request, Today, Actor));

    [HttpPut("companies/{companyId:guid}/expense-claims/{id:guid}")]
    [Authorize(PermissionKeys.CanEditFinanceExpenseClaim)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EditFinanceExpenseClaim(Guid companyId, Guid id, [FromBody] SaveFinanceExpenseRequest request) => Answer(await documents.Edit(companyId, id, request, Today, Actor));

    [HttpPost("companies/{companyId:guid}/expense-claims/{id:guid}/submit")]
    [Authorize(PermissionKeys.CanSubmitFinanceExpenseClaim)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SubmitFinanceExpenseClaim(Guid companyId, Guid id) => Answer(await documents.Submit(companyId, id, Actor));

    [HttpPost("companies/{companyId:guid}/expense-claims/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceExpenseClaim)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceExpenseClaim(Guid companyId, Guid id, [FromBody] ApproveFinanceExpenseRequest request) => Answer(await documents.Approve(companyId, id, Claims, request, Today, Actor));

    [HttpPost("companies/{companyId:guid}/expense-claims/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceExpenseClaim)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceExpenseClaim(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await documents.Reject(companyId, id, Claims, request, Actor));

    /// <summary>Takes back one's own document of any kind before it is decided, or an approved advance before it is paid.</summary>
    [HttpPost("companies/{companyId:guid}/expense-documents/{id:guid}/withdraw")]
    [Authorize(PermissionKeys.CanWithdrawFinanceExpenseDocument)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> WithdrawFinanceExpenseDocument(Guid companyId, Guid id) => Answer(await documents.Withdraw(companyId, id, Actor));

    /// <summary>Employees a claim or an advance can be entered for.</summary>
    [HttpGet("companies/{companyId:guid}/expense-employees")]
    [Authorize(PermissionKeys.CanEnterFinanceExpensesForOthers)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceOptionDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceExpenseEmployees(Guid companyId, [FromQuery] string searchQuery = null) => Answer(await setup.Employees(companyId, searchQuery, Actor));

    /// <summary>Adds a photo or scan. It is private: the general file addresses refuse it.</summary>
    [HttpPost("companies/{companyId:guid}/expense-receipts")]
    [Authorize(PermissionKeys.CanUploadFinanceExpenseReceipt)]
    [RequestSizeLimit(FinanceExpenseReceipts.Largest + 65536)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceExpenseReceiptDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UploadFinanceExpenseReceipt(Guid companyId, IFormFile file) => Answer(await receipts.Add(companyId, file, Actor));

    [HttpGet("companies/{companyId:guid}/expense-receipts/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceExpenseReceipt)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IFormFile))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceExpenseReceipt(Guid companyId, Guid id)
    {
        var receipt = await receipts.Open(companyId, id, Actor);
        if (receipt.IsFailure) return receipt.ToProblemDetails();
        // The browser must not guess another type from the content, and shared caches must not keep it.
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "private, no-store";
        return TypedResults.File(receipt.Value.File, receipt.Value.ContentType, receipt.Value.Name);
    }

    [HttpGet("companies/{companyId:guid}/staff-advances")]
    [Authorize(PermissionKeys.CanViewFinanceStaffAdvances)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceExpenseDocumentDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceStaffAdvances(Guid companyId, [FromQuery] FinanceExpenseStatus? status = null, [FromQuery] Guid? employeeId = null, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await views.List(companyId, Advances, null, status, employeeId, searchQuery, page, pageSize, Actor));

    [HttpGet("companies/{companyId:guid}/staff-advances/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceStaffAdvances)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceExpenseDetailDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceStaffAdvance(Guid companyId, Guid id) => Answer(await views.Document(companyId, id, Advances, null, Today, Actor));

    [HttpPost("companies/{companyId:guid}/staff-advances")]
    [Authorize(PermissionKeys.CanCreateFinanceStaffAdvance)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceStaffAdvance(Guid companyId, [FromBody] SaveFinanceExpenseRequest request) => Answer(await documents.Create(companyId, FinanceExpenseKind.Advance, request, Today, Actor));

    [HttpPost("companies/{companyId:guid}/staff-advances/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceStaffAdvance)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceStaffAdvance(Guid companyId, Guid id, [FromBody] ApproveFinanceExpenseRequest request) => Answer(await documents.Approve(companyId, id, Advances, request, Today, Actor));

    [HttpPost("companies/{companyId:guid}/staff-advances/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceStaffAdvance)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceStaffAdvance(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await documents.Reject(companyId, id, Advances, request, Actor));

    /// <summary>Records that the money was handed over. The entry follows from this.</summary>
    [HttpPost("companies/{companyId:guid}/staff-advances/{id:guid}/pay")]
    [Authorize(PermissionKeys.CanPayFinanceStaffAdvance)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PayFinanceStaffAdvance(Guid companyId, Guid id, [FromBody] PayFinanceAdvanceRequest request) => Answer(await documents.Pay(companyId, id, request, Today, Actor));

    [HttpGet("companies/{companyId:guid}/staff-advance-returns")]
    [Authorize(PermissionKeys.CanViewFinanceStaffAdvances)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceExpenseDocumentDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceAdvanceReturns(Guid companyId, [FromQuery] FinanceExpenseStatus? status = null, [FromQuery] Guid? advanceId = null, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await views.List(companyId, Returns, null, status, advanceId, searchQuery, page, pageSize, Actor));

    [HttpGet("companies/{companyId:guid}/staff-advance-returns/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceStaffAdvances)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceExpenseDetailDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceAdvanceReturn(Guid companyId, Guid id) => Answer(await views.Document(companyId, id, Returns, null, Today, Actor));

    [HttpPost("companies/{companyId:guid}/staff-advance-returns")]
    [Authorize(PermissionKeys.CanCreateFinanceAdvanceReturn)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceAdvanceReturn(Guid companyId, [FromBody] SaveFinanceExpenseRequest request) => Answer(await documents.Create(companyId, FinanceExpenseKind.AdvanceReturn, request, Today, Actor));

    [HttpPost("companies/{companyId:guid}/staff-advance-returns/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceAdvanceReturn)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceAdvanceReturn(Guid companyId, Guid id, [FromBody] ApproveFinanceExpenseRequest request) => Answer(await documents.Approve(companyId, id, Returns, request, Today, Actor));

    [HttpPost("companies/{companyId:guid}/staff-advance-returns/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceAdvanceReturn)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceAdvanceReturn(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await documents.Reject(companyId, id, Returns, request, Actor));
}
