using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SHARED;

namespace API.Controllers;

/// <summary>Bills for services without a purchase order, and costs paid ahead that become an expense month by month. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceServiceBillsController(FinanceExpenses documents, FinanceExpenseViews views, FinancePrepaidCosts prepaid) : ControllerBase
{
    private static readonly FinanceExpenseKind[] Bills = [FinanceExpenseKind.ServiceBill];
    private static readonly FinanceExpenseKind[] Ends = [FinanceExpenseKind.PrepaidEnd];

    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    [HttpGet("companies/{companyId:guid}/service-bills")]
    [Authorize(PermissionKeys.CanViewFinanceServiceBills)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceExpenseDocumentDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceServiceBills(Guid companyId, [FromQuery] FinanceExpenseStatus? status = null, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await views.List(companyId, Bills, null, status, null, searchQuery, page, pageSize, Actor));

    [HttpGet("companies/{companyId:guid}/service-bills/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceServiceBills)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceExpenseDetailDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceServiceBill(Guid companyId, Guid id) => Answer(await views.Document(companyId, id, Bills, null, Today, Actor));

    [HttpPost("companies/{companyId:guid}/service-bills")]
    [Authorize(PermissionKeys.CanCreateFinanceServiceBill)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceServiceBill(Guid companyId, [FromBody] SaveFinanceExpenseRequest request) => Answer(await documents.Create(companyId, FinanceExpenseKind.ServiceBill, request, Today, Actor));

    [HttpPost("companies/{companyId:guid}/service-bills/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceServiceBill)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceServiceBill(Guid companyId, Guid id, [FromBody] ApproveFinanceExpenseRequest request) => Answer(await documents.Approve(companyId, id, Bills, request, Today, Actor));

    [HttpPost("companies/{companyId:guid}/service-bills/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceServiceBill)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceServiceBill(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await documents.Reject(companyId, id, Bills, request, Actor));

    /// <summary>Approved service memos a bill can be for.</summary>
    [HttpGet("companies/{companyId:guid}/service-bill-memos")]
    [Authorize(PermissionKeys.CanCreateFinanceServiceBill)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceServiceMemoDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceServiceBillMemos(Guid companyId, [FromQuery] string searchQuery = null) => Answer(await views.Memos(companyId, searchQuery, Actor));

    /// <summary>What is left of costs paid ahead, on a day.</summary>
    [HttpGet("companies/{companyId:guid}/prepaid-costs")]
    [Authorize(PermissionKeys.CanViewFinancePrepaidCosts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinancePrepaidCostDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePrepaidCosts(Guid companyId, [FromQuery, BindRequired] DateOnly asOf, [FromQuery] bool usedToo = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await prepaid.List(companyId, asOf, usedToo, page, pageSize, Actor));

    [HttpGet("companies/{companyId:guid}/prepaid-costs/{id:guid}/history")]
    [Authorize(PermissionKeys.CanViewFinancePrepaidCosts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceExpenseMoveDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePrepaidCostHistory(Guid companyId, Guid id, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await views.History(companyId, FinanceExpenseRegister.PrepaidCost, id, page, pageSize, Actor));

    [HttpGet("companies/{companyId:guid}/prepaid-ends")]
    [Authorize(PermissionKeys.CanViewFinancePrepaidCosts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceExpenseDocumentDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePrepaidEnds(Guid companyId, [FromQuery] FinanceExpenseStatus? status = null, [FromQuery] Guid? prepaidId = null, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await views.List(companyId, Ends, null, status, prepaidId, searchQuery, page, pageSize, Actor));

    [HttpGet("companies/{companyId:guid}/prepaid-ends/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinancePrepaidCosts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceExpenseDetailDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePrepaidEnd(Guid companyId, Guid id) => Answer(await views.Document(companyId, id, Ends, null, Today, Actor));

    /// <summary>Asks to make all that is left of a prepaid cost an expense now.</summary>
    [HttpPost("companies/{companyId:guid}/prepaid-ends")]
    [Authorize(PermissionKeys.CanCreateFinancePrepaidEnd)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinancePrepaidEnd(Guid companyId, [FromBody] SaveFinanceExpenseRequest request) => Answer(await documents.Create(companyId, FinanceExpenseKind.PrepaidEnd, request, Today, Actor));

    [HttpPost("companies/{companyId:guid}/prepaid-ends/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinancePrepaidEnd)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinancePrepaidEnd(Guid companyId, Guid id, [FromBody] ApproveFinanceExpenseRequest request) => Answer(await documents.Approve(companyId, id, Ends, request, Today, Actor));

    [HttpPost("companies/{companyId:guid}/prepaid-ends/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinancePrepaidEnd)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinancePrepaidEnd(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await documents.Reject(companyId, id, Ends, request, Actor));
}
