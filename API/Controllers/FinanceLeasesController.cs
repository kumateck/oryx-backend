using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SHARED;

namespace API.Controllers;

/// <summary>Leases, their payments, monthly interest and disclosure figures. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceLeasesController(FinanceLeases leases, FinanceAssetRuns runs, FinanceAssetReports reports, FinanceAssets assets) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>Classes and currencies to choose from.</summary>
    [HttpGet("companies/{companyId:guid}/leases/options")]
    [Authorize(PermissionKeys.CanViewFinanceLeases)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceAssetOptionsDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceLeaseOptions(Guid companyId) => Answer(await assets.Options(companyId, Actor));

    /// <summary>Leases with what each one owes.</summary>
    [HttpGet("companies/{companyId:guid}/leases")]
    [Authorize(PermissionKeys.CanViewFinanceLeases)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceLeaseRowDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceLeases(Guid companyId, [FromQuery] FinanceLeaseStatus? status = null, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await leases.List(companyId, status, searchQuery, page, pageSize, Actor));

    /// <summary>One lease with its plan, entries and requests.</summary>
    [HttpGet("companies/{companyId:guid}/leases/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceLeases)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceLeaseDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceLease(Guid companyId, Guid id) => Answer(await leases.Lease(companyId, id, Actor));

    /// <summary>The debt and the plan of a contract. Nothing is saved.</summary>
    [HttpPost("companies/{companyId:guid}/leases/preview")]
    [Authorize(PermissionKeys.CanViewFinanceLeases)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceLeasePreviewDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> PreviewFinanceLease(Guid companyId, [FromBody] PreviewFinanceLeaseRequest request) => Answer(await leases.Preview(companyId, request, Actor));

    /// <summary>Enters a lease and asks for approval.</summary>
    [HttpPost("companies/{companyId:guid}/leases")]
    [Authorize(PermissionKeys.CanCreateFinanceLease)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceLease(Guid companyId, [FromBody] CreateFinanceLeaseRequest request) => Answer(await leases.Create(companyId, request, Actor));

    /// <summary>Approves a lease. Another person than the one who asked must do it.</summary>
    [HttpPost("companies/{companyId:guid}/leases/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceLease)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceLease(Guid companyId, Guid id) => Answer(await leases.Approve(companyId, id, Actor));

    /// <summary>Turns a lease down with a reason. The person who asked may take it back the same way.</summary>
    [HttpPost("companies/{companyId:guid}/leases/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceLease)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceLease(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await leases.Reject(companyId, id, request, Actor));

    /// <summary>Enters a payment to the lessor and asks for approval.</summary>
    [HttpPost("companies/{companyId:guid}/leases/{id:guid}/payments")]
    [Authorize(PermissionKeys.CanRecordFinanceLeasePayment)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RecordFinanceLeasePayment(Guid companyId, Guid id, [FromBody] FinanceLeaseChangeRequest request) => Answer(await leases.Ask(companyId, id, FinanceLeaseChangeKind.Payment, request, Actor));

    /// <summary>Asks to change the payments, the rate or the last day of a lease, or to give a part back.</summary>
    [HttpPost("companies/{companyId:guid}/leases/{id:guid}/terms")]
    [Authorize(PermissionKeys.CanChangeFinanceLease)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ChangeFinanceLease(Guid companyId, Guid id, [FromBody] FinanceLeaseChangeRequest request) => Answer(await leases.Ask(companyId, id, FinanceLeaseChangeKind.Terms, request, Actor));

    /// <summary>Asks to end a lease early.</summary>
    [HttpPost("companies/{companyId:guid}/leases/{id:guid}/end")]
    [Authorize(PermissionKeys.CanEndFinanceLease)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EndFinanceLease(Guid companyId, Guid id, [FromBody] FinanceLeaseChangeRequest request) => Answer(await leases.Ask(companyId, id, FinanceLeaseChangeKind.End, request, Actor));

    /// <summary>Payments and other requests about leases.</summary>
    [HttpGet("companies/{companyId:guid}/lease-changes")]
    [Authorize(PermissionKeys.CanViewFinanceLeases)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceLeaseChangeDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceLeaseChanges(Guid companyId, [FromQuery] FinanceAssetChangeStatus? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await leases.Changes(companyId, status, page, pageSize, Actor));

    /// <summary>Approves a request about a lease and posts it. Another person than the one who asked must do it.</summary>
    [HttpPost("companies/{companyId:guid}/lease-changes/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceLeaseChange)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceLeaseChange(Guid companyId, Guid id) => Answer(await leases.ApproveChange(companyId, id, Actor));

    /// <summary>Turns a request about a lease and posts it down with a reason. The person who asked may take it back the same way.</summary>
    [HttpPost("companies/{companyId:guid}/lease-changes/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceLeaseChange)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceLeaseChange(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await leases.RejectChange(companyId, id, request, Actor));

    /// <summary>Months of lease interest, and the one that is next.</summary>
    [HttpGet("companies/{companyId:guid}/lease-interest")]
    [Authorize(PermissionKeys.CanViewFinanceLeaseInterest)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceAssetRunsDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceLeaseInterestMonths(Guid companyId) => Answer(await runs.Runs(companyId, FinanceAssetRunKind.LeaseInterest, Actor));

    /// <summary>One month of lease interest, line by line.</summary>
    [HttpGet("companies/{companyId:guid}/lease-interest/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceLeaseInterest)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceAssetRunDetailDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceLeaseInterestMonth(Guid companyId, Guid id) => Answer(await runs.Run(companyId, FinanceAssetRunKind.LeaseInterest, id, Actor));

    /// <summary>What a month of lease interest would charge. Nothing is saved.</summary>
    [HttpPost("companies/{companyId:guid}/lease-interest/preview")]
    [Authorize(PermissionKeys.CanViewFinanceLeaseInterest)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceAssetRunPreviewDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> PreviewFinanceLeaseInterestMonth(Guid companyId, [FromBody] FinanceAssetRunRequest request) => Answer(await runs.Preview(companyId, FinanceAssetRunKind.LeaseInterest, request, Actor));

    /// <summary>Prepares the next month of lease interest and asks for approval.</summary>
    [HttpPost("companies/{companyId:guid}/lease-interest")]
    [Authorize(PermissionKeys.CanPrepareFinanceLeaseInterest)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PrepareFinanceLeaseInterestMonth(Guid companyId, [FromBody] FinanceAssetRunRequest request) => Answer(await runs.Prepare(companyId, FinanceAssetRunKind.LeaseInterest, request, Actor));

    /// <summary>Approves a month of lease interest and posts it. Another person must do it.</summary>
    [HttpPost("companies/{companyId:guid}/lease-interest/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceLeaseInterest)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceLeaseInterestMonth(Guid companyId, Guid id) => Answer(await runs.Approve(companyId, FinanceAssetRunKind.LeaseInterest, id, Actor));

    /// <summary>Turns a prepared month of lease interest down with a reason.</summary>
    [HttpPost("companies/{companyId:guid}/lease-interest/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceLeaseInterest)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceLeaseInterestMonth(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await runs.Reject(companyId, FinanceAssetRunKind.LeaseInterest, id, request, Actor));

    /// <summary>The figures the lease standard asks a company to show.</summary>
    [HttpGet("companies/{companyId:guid}/lease-disclosure")]
    [Authorize(PermissionKeys.CanViewFinanceLeaseReport)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceLeaseDisclosureDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceLeaseDisclosure(Guid companyId, [FromQuery, BindRequired] DateOnly from, [FromQuery, BindRequired] DateOnly to) => Answer(await reports.Disclosure(companyId, from, to, Actor));
}
