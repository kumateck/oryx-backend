using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SHARED;

namespace API.Controllers;

/// <summary>
/// Payrolls as totals in a company's books. No answer holds a name, a staff number or the pay of one person. Every path starts
/// with "payroll", which the activity log never copies. Preview, not official books.
/// </summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger/companies/{companyId:guid}/payroll")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinancePayrollController(FinancePayrolls payrolls, FinancePayrollSetup setup, FinanceStaffProvisions provisions, FinanceLabourCosts labour, FinanceOpenItems items) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    [HttpGet("runs")]
    [Authorize(PermissionKeys.CanViewFinancePayroll)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinancePayrollSummaryDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePayrolls(Guid companyId, [FromQuery] FinancePayrollStatus? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await payrolls.List(companyId, status, page, pageSize, Actor));

    /// <summary>One payroll as totals.</summary>
    [HttpGet("runs/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinancePayroll)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinancePayrollDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePayroll(Guid companyId, Guid id) =>
        Answer(await payrolls.Read(companyId, id, Actor));

    /// <summary>Approved ORYX payroll runs that are not in these books yet.</summary>
    [HttpGet("oryx-runs")]
    [Authorize(PermissionKeys.CanImportFinancePayrollRun)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinancePayrollRunOptionDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePayrollRunOptions(Guid companyId) =>
        Answer(await payrolls.Runs(companyId, Actor));

    /// <summary>Brings in an ORYX payroll run as totals. It waits for another person.</summary>
    [HttpPost("oryx-runs")]
    [Authorize(PermissionKeys.CanImportFinancePayrollRun)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ImportFinancePayrollRun(Guid companyId, [FromBody] ImportFinancePayrollRunRequest request) =>
        Answer(await payrolls.ImportRun(companyId, request, Actor));

    /// <summary>An empty sheet with the company's departments and pay item codes.</summary>
    [HttpGet("sheet-template")]
    [Authorize(PermissionKeys.CanUploadFinancePayrollSheet)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinancePayrollTemplateDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePayrollTemplate(Guid companyId) =>
        Answer(await payrolls.Template(companyId, Actor));

    /// <summary>Brings in a sheet of totals. With an error in any row nothing is saved, and the answer lists the errors.</summary>
    [HttpPost("sheets")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(2_000_000)]
    [Authorize(PermissionKeys.CanUploadFinancePayrollSheet)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinancePayrollUploadDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UploadFinancePayrollSheet(Guid companyId, [FromForm] UploadFinancePayrollRequest request) =>
        Answer(await payrolls.Upload(companyId, request, Actor));

    /// <summary>Approves a payroll another person brought in. ORYX then posts it.</summary>
    [HttpPost("runs/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinancePayroll)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinancePayroll(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) =>
        Answer(await payrolls.Decide(companyId, id, true, request, Actor));

    [HttpPost("runs/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinancePayroll)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinancePayroll(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) =>
        Answer(await payrolls.Decide(companyId, id, false, request, Actor));

    /// <summary>What is still owed to staff and to each body on a day, or what staff owe on loans, as totals.</summary>
    [HttpGet("debts/ageing")]
    [Authorize(PermissionKeys.CanViewFinancePayrollDebts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceAgeingDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePayrollDebtAgeing(Guid companyId, [FromQuery, BindRequired] DateOnly asOf, [FromQuery] bool loans = false) =>
        Answer(await items.Ageing(companyId, loans ? FinanceItemArea.StaffLoans : FinanceItemArea.Payroll, asOf, Actor));

    [HttpGet("debts")]
    [Authorize(PermissionKeys.CanViewFinancePayrollDebts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceOpenItemDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePayrollDebts(Guid companyId, [FromQuery, BindRequired] DateOnly asOf, [FromQuery] bool loans = false, [FromQuery] Guid? partyId = null, [FromQuery] bool unnamed = false,
        [FromQuery] bool settledToo = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] Guid? matchWith = null) =>
        Answer(await items.Items(companyId, loans ? FinanceItemArea.StaffLoans : FinanceItemArea.Payroll, asOf, partyId, unnamed, settledToo, page, pageSize, Actor, matchWith));

    [HttpGet("debts/{id:guid}/matches")]
    [Authorize(PermissionKeys.CanViewFinancePayrollDebts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceItemMatchDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePayrollDebtMatches(Guid companyId, Guid id) =>
        Answer(await items.Matches(companyId, id, false, Actor, payroll: true));

    /// <summary>Where pay items and departments go in the books.</summary>
    [HttpGet("setup")]
    [Authorize(PermissionKeys.CanViewFinancePayrollMapping)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinancePayrollSetupDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePayrollSetup(Guid companyId) =>
        Answer(await setup.Read(companyId, Actor));

    [HttpPost("setup/items")]
    [Authorize(PermissionKeys.CanEditFinancePayrollMapping)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SaveFinancePayItem(Guid companyId, [FromBody] SaveFinancePayItemRequest request) =>
        Answer(await setup.SaveItem(companyId, request, Actor));

    /// <summary>Adds the usual pay items the company does not have yet.</summary>
    [HttpPost("setup/usual-items")]
    [Authorize(PermissionKeys.CanEditFinancePayrollMapping)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(int))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AddUsualFinancePayItems(Guid companyId) =>
        Answer(await setup.AddUsualItems(companyId, Actor));

    [HttpPost("setup/departments")]
    [Authorize(PermissionKeys.CanEditFinancePayrollMapping)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SaveFinancePayDepartment(Guid companyId, [FromBody] SaveFinancePayDepartmentRequest request) =>
        Answer(await setup.SaveDepartment(companyId, request, Actor));

    /// <summary>Asks for another number of people a payroll figure must stand for. It waits for another person.</summary>
    [HttpPost("setup/smallest-group")]
    [Authorize(PermissionKeys.CanEditFinancePayrollPrivacy)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ChangeFinancePayrollPrivacy(Guid companyId, [FromBody] ChangeFinancePayrollPrivacyRequest request) =>
        Answer(await setup.AskSmallestGroup(companyId, request, Actor));

    [HttpPost("setup/smallest-group/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinancePayrollPrivacy)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinancePayrollPrivacy(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) =>
        Answer(await setup.DecideSmallestGroup(companyId, id, FinanceDecision.Approved, request, Actor));

    [HttpPost("setup/smallest-group/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinancePayrollPrivacy)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinancePayrollPrivacy(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) =>
        Answer(await setup.DecideSmallestGroup(companyId, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>What is set aside for leave and the end of service.</summary>
    [HttpGet("provisions")]
    [Authorize(PermissionKeys.CanViewFinanceStaffProvisions)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceStaffProvisionDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceStaffProvisions(Guid companyId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await provisions.List(companyId, page, pageSize, Actor));

    [HttpPost("provisions")]
    [Authorize(PermissionKeys.CanCreateFinanceStaffProvision)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceStaffProvision(Guid companyId, [FromBody] CreateFinanceStaffProvisionRequest request) =>
        Answer(await provisions.Create(companyId, request, Actor));

    [HttpPost("provisions/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceStaffProvision)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceStaffProvision(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) =>
        Answer(await provisions.Decide(companyId, id, FinanceDecision.Approved, request, Actor));

    [HttpPost("provisions/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceStaffProvision)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceStaffProvision(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) =>
        Answer(await provisions.Decide(companyId, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>Actual labour cost from payrolls beside the approved rates, for whole months.</summary>
    [HttpGet("labour-cost")]
    [Authorize(PermissionKeys.CanViewFinanceLabourCost)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceLabourCostDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceLabourCost(Guid companyId, [FromQuery, BindRequired] DateOnly from, [FromQuery, BindRequired] DateOnly to) =>
        Answer(await labour.Compare(companyId, from, to, Actor));
}
