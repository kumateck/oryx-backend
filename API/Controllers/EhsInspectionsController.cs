using API.Authorization;
using APP.Extensions;
using APP.Services.Ehs;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>EHS inspections: given, changed, returned and cancelled by the EHS team, answered and submitted by the inspector.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/ehs")]
[Tags("Ehs")]
public class EhsInspectionsController(EhsInspections inspections, EhsInspectionViews views, EhsChecklists checklists, EhsActionViews people) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    private static IResult Done<T>(Result<T> result) => result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();

    /// <summary>The inspections this person may see: all of them, or those of people below them.</summary>
    [HttpGet("inspections")]
    [AnyPermission(PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanViewTeamEhsInspections)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<EhsInspectionLineDto>>))]
    public async Task<IResult> GetEhsInspections([FromQuery] EhsInspectionQuery query) => Answer(await views.List(query, Actor));

    /// <summary>One inspection with its questions, answers and files.</summary>
    [HttpGet("inspections/{id:guid}")]
    [AnyPermission(PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanViewTeamEhsInspections)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsInspectionDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsInspection(Guid id) => Answer(await views.Get(id, Actor));

    /// <summary>Who changed what in an inspection, the newest first.</summary>
    [HttpGet("inspections/{id:guid}/history")]
    [AnyPermission(PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanViewTeamEhsInspections)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsHistoryDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsInspectionHistory(Guid id) => Answer(await views.History(id, Actor));

    /// <summary>The checklists a new inspection can be made from, by name only.</summary>
    [HttpGet("inspections/checklists")]
    [Authorize(PermissionKeys.CanCreateEhsInspection)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsChoiceDto>))]
    public async Task<IResult> GetEhsInspectionChecklists() => Answer(await checklists.Choices());

    /// <summary>Everybody who can be given an inspection, by name and department only.</summary>
    [HttpGet("inspections/people")]
    [AnyPermission(PermissionKeys.CanCreateEhsInspection, PermissionKeys.CanEditEhsInspection, PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanViewTeamEhsInspections)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsPersonChoiceDto>))]
    public async Task<IResult> GetEhsInspectors() => Answer(await people.People());

    /// <summary>Gives somebody an inspection, with a copy of the questions of a checklist.</summary>
    [HttpPost("inspections")]
    [Authorize(PermissionKeys.CanCreateEhsInspection)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateEhsInspection([FromBody] CreateEhsInspectionRequest request) => Answer(await inspections.Give(request, Actor));

    /// <summary>Changes an inspection that is not submitted. Another inspector or due date needs a reason.</summary>
    [HttpPut("inspections/{id:guid}")]
    [Authorize(PermissionKeys.CanEditEhsInspection)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateEhsInspection(Guid id, [FromBody] UpdateEhsInspectionRequest request) => Done(await inspections.Save(id, request, Actor));

    /// <summary>Returns a submitted inspection to the inspector, with a reason.</summary>
    [HttpPut("inspections/{id:guid}/return")]
    [Authorize(PermissionKeys.CanReturnEhsInspection)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReturnEhsInspection(Guid id, [FromBody] EhsReasonRequest request) => Done(await inspections.Return(id, request, Actor));

    /// <summary>Cancels an inspection that is no longer needed, with a reason.</summary>
    [HttpPut("inspections/{id:guid}/cancel")]
    [Authorize(PermissionKeys.CanCancelEhsInspection)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CancelEhsInspection(Guid id, [FromBody] EhsReasonRequest request) => Done(await inspections.Cancel(id, request, Actor));

    /// <summary>Asks for a submitted inspection to be closed. Refused with what is missing while an action is still open.</summary>
    [HttpPut("inspections/{id:guid}/request-closure")]
    [Authorize(PermissionKeys.CanRequestEhsInspectionClosure)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RequestEhsInspectionClosure(Guid id, [FromBody] EhsVersionRequest request) => Done(await inspections.RequestClosure(id, request.Version, Actor));

    /// <summary>Closes an inspection that waits for it, or signs this person's stage. Never by the person who asked, unless Settings names them.</summary>
    [HttpPut("inspections/{id:guid}/close")]
    [Authorize(PermissionKeys.CanCloseEhsInspection)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CloseEhsInspection(Guid id, [FromBody] EhsVersionRequest request) => Done(await inspections.Close(id, request.Version, Actor));

    /// <summary>Returns an inspection that waits for closing to the EHS team, with a reason.</summary>
    [HttpPut("inspections/{id:guid}/return-closure")]
    [Authorize(PermissionKeys.CanCloseEhsInspection)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReturnEhsInspectionClosure(Guid id, [FromBody] EhsReasonRequest request) => Done(await inspections.ReturnClosure(id, request, Actor));

    /// <summary>Opens a closed inspection again, with a reason. Its answers stay locked.</summary>
    [HttpPut("inspections/{id:guid}/reopen")]
    [Authorize(PermissionKeys.CanReopenEhsInspection)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReopenEhsInspection(Guid id, [FromBody] EhsReasonRequest request) => Done(await inspections.Reopen(id, request, Actor));

    /// <summary>The inspections this person must carry out, the most urgent first; or those they submitted or no longer have to do.</summary>
    [HttpGet("my-work/inspections")]
    [Authorize(PermissionKeys.CanViewOwnEhsWork)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<EhsInspectionLineDto>>))]
    public async Task<IResult> GetOwnEhsInspections([FromQuery] bool finished = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await views.Own(finished, page, pageSize, Actor));

    /// <summary>One inspection this person carries out.</summary>
    [HttpGet("my-work/inspections/{id:guid}")]
    [Authorize(PermissionKeys.CanViewOwnEhsWork)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsInspectionDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetOwnEhsInspection(Guid id) => Answer(await views.GetOwn(id, Actor));

    /// <summary>The inspector keeps answers in between.</summary>
    [HttpPut("my-work/inspections/{id:guid}/answers")]
    [Authorize(PermissionKeys.CanViewOwnEhsWork)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SaveEhsAnswers(Guid id, [FromBody] SaveEhsAnswersRequest request) => Done(await inspections.Answer(id, request, Actor));

    /// <summary>The inspector hands the inspection in. Refused while a required answer is missing.</summary>
    [HttpPut("my-work/inspections/{id:guid}/submit")]
    [Authorize(PermissionKeys.CanViewOwnEhsWork)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SubmitEhsInspection(Guid id, [FromBody] SaveEhsAnswersRequest request) => Done(await inspections.Submit(id, request, Actor));
}
