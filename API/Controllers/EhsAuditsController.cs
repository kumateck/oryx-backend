using API.Authorization;
using APP.Extensions;
using APP.Services.Ehs;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>EHS audits: planned, changed, returned and cancelled by the EHS team, answered by the lead auditor and the team, submitted by the lead.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/ehs")]
[Tags("Ehs")]
public class EhsAuditsController(EhsInspections audits, EhsInspectionViews views, EhsChecklists checklists, EhsActionViews people) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    private static IResult Done<T>(Result<T> result) => result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();

    /// <summary>The audits this person may see: all of them, or those led by people below them.</summary>
    [HttpGet("audits")]
    [AnyPermission(PermissionKeys.CanViewAllEhsAudits, PermissionKeys.CanViewTeamEhsAudits)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<EhsAuditLineDto>>))]
    public async Task<IResult> GetEhsAudits([FromQuery] EhsAuditQuery query) => Answer(await views.Audits(query, Actor));

    /// <summary>One audit with its team, scope, questions, answers and files.</summary>
    [HttpGet("audits/{id:guid}")]
    [AnyPermission(PermissionKeys.CanViewAllEhsAudits, PermissionKeys.CanViewTeamEhsAudits)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsAuditDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsAudit(Guid id) => Answer(await views.GetAudit(id, Actor));

    /// <summary>Who changed what in an audit, the newest first.</summary>
    [HttpGet("audits/{id:guid}/history")]
    [AnyPermission(PermissionKeys.CanViewAllEhsAudits, PermissionKeys.CanViewTeamEhsAudits)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsHistoryDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsAuditHistory(Guid id) => Answer(await views.History(id, Actor, EhsInspectionKind.Audit));

    /// <summary>The checklists a new audit can be made from, by name only.</summary>
    [HttpGet("audits/checklists")]
    [Authorize(PermissionKeys.CanCreateEhsAudit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsChoiceDto>))]
    public async Task<IResult> GetEhsAuditChecklists() => Answer(await checklists.Choices(EhsInspectionKind.Audit));

    /// <summary>Everybody who can lead an audit or be in its team, by name and department only.</summary>
    [HttpGet("audits/people")]
    [AnyPermission(PermissionKeys.CanCreateEhsAudit, PermissionKeys.CanEditEhsAudit, PermissionKeys.CanViewAllEhsAudits, PermissionKeys.CanViewTeamEhsAudits)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsPersonChoiceDto>))]
    public async Task<IResult> GetEhsAuditors() => Answer(await people.People());

    /// <summary>Plans an audit, with a copy of the questions of its checklist. One from outside may have no checklist.</summary>
    [HttpPost("audits")]
    [Authorize(PermissionKeys.CanCreateEhsAudit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateEhsAudit([FromBody] CreateEhsAuditRequest request) => Answer(await audits.PlanAudit(request, Actor));

    /// <summary>Changes an audit that is not submitted. Another lead auditor or other days need a reason.</summary>
    [HttpPut("audits/{id:guid}")]
    [Authorize(PermissionKeys.CanEditEhsAudit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateEhsAudit(Guid id, [FromBody] UpdateEhsAuditRequest request) => Done(await audits.SaveAudit(id, request, Actor));

    /// <summary>Returns a submitted audit to its auditors, with a reason.</summary>
    [HttpPut("audits/{id:guid}/return")]
    [Authorize(PermissionKeys.CanReturnEhsAudit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReturnEhsAudit(Guid id, [FromBody] EhsReasonRequest request) => Done(await audits.Return(id, request, Actor, EhsInspectionKind.Audit));

    /// <summary>Cancels an audit that is no longer needed, with a reason.</summary>
    [HttpPut("audits/{id:guid}/cancel")]
    [Authorize(PermissionKeys.CanCancelEhsAudit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CancelEhsAudit(Guid id, [FromBody] EhsReasonRequest request) => Done(await audits.Cancel(id, request, Actor, EhsInspectionKind.Audit));

    /// <summary>Asks for a submitted audit to be closed. Refused with what is missing while an action is still open.</summary>
    [HttpPut("audits/{id:guid}/request-closure")]
    [Authorize(PermissionKeys.CanRequestEhsAuditClosure)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RequestEhsAuditClosure(Guid id, [FromBody] EhsVersionRequest request) => Done(await audits.RequestClosure(id, request.Version, Actor, EhsInspectionKind.Audit));

    /// <summary>Closes an audit that waits for it, or signs this person's stage. Never by the person who asked, unless Settings names them.</summary>
    [HttpPut("audits/{id:guid}/close")]
    [Authorize(PermissionKeys.CanCloseEhsAudit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CloseEhsAudit(Guid id, [FromBody] EhsVersionRequest request) => Done(await audits.Close(id, request.Version, Actor, EhsInspectionKind.Audit));

    /// <summary>Returns an audit that waits for closing to the EHS team, with a reason.</summary>
    [HttpPut("audits/{id:guid}/return-closure")]
    [Authorize(PermissionKeys.CanCloseEhsAudit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReturnEhsAuditClosure(Guid id, [FromBody] EhsReasonRequest request) => Done(await audits.ReturnClosure(id, request, Actor, EhsInspectionKind.Audit));

    /// <summary>Opens a closed audit again, with a reason. Its answers stay locked.</summary>
    [HttpPut("audits/{id:guid}/reopen")]
    [Authorize(PermissionKeys.CanReopenEhsAudit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReopenEhsAudit(Guid id, [FromBody] EhsReasonRequest request) => Done(await audits.Reopen(id, request, Actor, EhsInspectionKind.Audit));

    /// <summary>The audits this person leads or is in the team of, the most urgent first; or those that are submitted or no longer have to be done.</summary>
    [HttpGet("my-work/audits")]
    [Authorize(PermissionKeys.CanViewOwnEhsWork)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<EhsAuditLineDto>>))]
    public async Task<IResult> GetOwnEhsAudits([FromQuery] bool finished = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await views.OwnAudits(finished, page, pageSize, Actor));

    /// <summary>One audit this person leads or is in the team of.</summary>
    [HttpGet("my-work/audits/{id:guid}")]
    [Authorize(PermissionKeys.CanViewOwnEhsWork)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsAuditDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetOwnEhsAudit(Guid id) => Answer(await views.GetOwnAudit(id, Actor));

    /// <summary>The lead auditor or the team keeps answers in between. Refused only when somebody else answered the same question meanwhile.</summary>
    [HttpPut("my-work/audits/{id:guid}/answers")]
    [Authorize(PermissionKeys.CanViewOwnEhsWork)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SaveEhsAuditAnswers(Guid id, [FromBody] SaveEhsAuditAnswersRequest request) => Done(await audits.AnswerAudit(id, request, Actor));

    /// <summary>The lead auditor hands the audit in. Refused while a required answer is missing.</summary>
    [HttpPut("my-work/audits/{id:guid}/submit")]
    [Authorize(PermissionKeys.CanViewOwnEhsWork)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SubmitEhsAudit(Guid id, [FromBody] SubmitEhsAuditRequest request) => Done(await audits.SubmitAudit(id, request, Actor));
}
