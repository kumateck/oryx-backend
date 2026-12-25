using API.Authorization;
using APP.Extensions;
using APP.Services.Ehs;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>EHS actions: given, changed, checked and cancelled by the EHS team. The responsible person's own steps are under my-work.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/ehs/actions")]
[Tags("Ehs")]
public class EhsActionsController(EhsActions actions, EhsActionViews views) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    private static IResult Done<T>(Result<T> result) => result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();

    /// <summary>The actions this person may see: all of them, or those given to people below them.</summary>
    [HttpGet]
    [AnyPermission(PermissionKeys.CanViewAllEhsActions, PermissionKeys.CanViewTeamEhsActions)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<EhsActionLineDto>>))]
    public async Task<IResult> GetEhsActions([FromQuery] EhsActionQuery query) => Answer(await views.List(query, Actor));

    /// <summary>The actions of a report. The key that counts is the one for the kind of the report.</summary>
    [HttpGet("of-report/{reportId:guid}")]
    [AnyPermission(PermissionKeys.CanViewAllIncidents, PermissionKeys.CanViewTeamIncidents, PermissionKeys.CanViewAllObservations, PermissionKeys.CanViewTeamObservations)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsActionLineDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsActionsOfReport(Guid reportId) => Answer(await views.OfReport(reportId, Actor));

    /// <summary>The actions of an inspection.</summary>
    [HttpGet("of-inspection/{inspectionId:guid}")]
    [AnyPermission(PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanViewTeamEhsInspections)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsActionLineDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsActionsOfInspection(Guid inspectionId) => Answer(await views.OfInspection(inspectionId, Actor));

    /// <summary>The actions of an audit.</summary>
    [HttpGet("of-audit/{auditId:guid}")]
    [AnyPermission(PermissionKeys.CanViewAllEhsAudits, PermissionKeys.CanViewTeamEhsAudits)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsActionLineDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsActionsOfAudit(Guid auditId) => Answer(await views.OfInspection(auditId, Actor, EhsInspectionKind.Audit));

    /// <summary>The actions of a regulation.</summary>
    [HttpGet("of-regulation/{regulationId:guid}")]
    [Authorize(PermissionKeys.CanViewEhsRegulations)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsActionLineDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsActionsOfRegulation(Guid regulationId) => Answer(await views.OfRegulation(regulationId, Actor));

    /// <summary>The actions of a licence.</summary>
    [HttpGet("of-licence/{licenceId:guid}")]
    [Authorize(PermissionKeys.CanViewEhsLicences)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsActionLineDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsActionsOfLicence(Guid licenceId) => Answer(await views.OfLicence(licenceId, Actor));

    /// <summary>One action with its comments, files and history: for the responsible person, and for people who may see it or the record behind it.</summary>
    [HttpGet("{id:guid}")]
    [AnyPermission(PermissionKeys.CanViewOwnEhsWork, PermissionKeys.CanViewAllEhsActions, PermissionKeys.CanViewTeamEhsActions, PermissionKeys.CanViewAllIncidents, PermissionKeys.CanViewTeamIncidents,
        PermissionKeys.CanViewAllObservations, PermissionKeys.CanViewTeamObservations, PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanViewTeamEhsInspections, PermissionKeys.CanViewAllEhsAudits, PermissionKeys.CanViewTeamEhsAudits,
        PermissionKeys.CanViewEhsRegulations, PermissionKeys.CanViewEhsLicences)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsActionDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsAction(Guid id) => Answer(await views.Get(id, Actor));

    /// <summary>Everybody who can be given an action, by name and department only.</summary>
    [HttpGet("people")]
    [AnyPermission(PermissionKeys.CanCreateEhsAction, PermissionKeys.CanEditEhsAction, PermissionKeys.CanViewAllEhsActions, PermissionKeys.CanViewTeamEhsActions)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsPersonChoiceDto>))]
    public async Task<IResult> GetEhsActionPeople() => Answer(await views.People());

    /// <summary>Gives somebody an action on a report the EHS team works on, on a submitted inspection or audit, or on a regulation or licence that has not ended.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanCreateEhsAction)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateEhsAction([FromBody] CreateEhsActionRequest request) => Answer(await actions.Give(request, Actor));

    /// <summary>Changes an action that is not done. Another person or due date needs a reason.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(PermissionKeys.CanEditEhsAction)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateEhsAction(Guid id, [FromBody] UpdateEhsActionRequest request) => Done(await actions.Save(id, request, Actor));

    /// <summary>Accepts a finished action. While the rules ask for a second person, nobody accepts their own.</summary>
    [HttpPut("{id:guid}/close")]
    [Authorize(PermissionKeys.CanCloseEhsAction)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CloseEhsAction(Guid id, [FromBody] EhsVersionRequest request) => Done(await actions.Close(id, request.Version, Actor));

    /// <summary>Returns a finished action to the responsible person, with a reason.</summary>
    [HttpPut("{id:guid}/return")]
    [Authorize(PermissionKeys.CanCloseEhsAction)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReturnEhsAction(Guid id, [FromBody] EhsReasonRequest request) => Done(await actions.Return(id, request, Actor));

    /// <summary>Cancels an action that is no longer needed, with a reason.</summary>
    [HttpPut("{id:guid}/cancel")]
    [Authorize(PermissionKeys.CanCancelEhsAction)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CancelEhsAction(Guid id, [FromBody] EhsReasonRequest request) => Done(await actions.Cancel(id, request, Actor));

    /// <summary>The EHS team comments on an action. Files are added to the comment afterwards.</summary>
    [HttpPost("{id:guid}/comments")]
    [Authorize(PermissionKeys.CanEditEhsAction)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CommentOnEhsAction(Guid id, [FromBody] AddEhsCommentRequest request) => Answer(await actions.CommentTeam(id, request, Actor));
}
