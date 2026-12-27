using API.Authorization;
using APP.Extensions;
using APP.Services.Ehs;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>A person's own EHS work, and what the EHS forms choose from.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/ehs")]
[Tags("Ehs")]
public class EhsWorkController(EhsReportViews views, EhsActions actions, EhsActionViews actionViews, EhsOverview overview) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    private static IResult Done<T>(Result<T> result) => result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();

    /// <summary>The reports this person made, the newest first.</summary>
    [HttpGet("my-work/reports")]
    [Authorize(PermissionKeys.CanViewOwnEhsWork)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<EhsReportLineDto>>))]
    public async Task<IResult> GetOwnEhsReports([FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await views.Own(page, pageSize, Actor));

    /// <summary>One report this person made: what they sent, and how far it is.</summary>
    [HttpGet("my-work/reports/{id:guid}")]
    [Authorize(PermissionKeys.CanViewOwnEhsWork)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsOwnReportDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetOwnEhsReport(Guid id) => Answer(await views.GetOwn(id, Actor));

    /// <summary>The actions this person must do, the most urgent first; or those they finished or no longer have to do.</summary>
    [HttpGet("my-work/actions")]
    [Authorize(PermissionKeys.CanViewOwnEhsWork)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<EhsActionLineDto>>))]
    public async Task<IResult> GetOwnEhsActions([FromQuery] bool finished = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await actionViews.Own(finished, page, pageSize, Actor));

    /// <summary>The responsible person starts on their action.</summary>
    [HttpPut("my-work/actions/{id:guid}/start")]
    [Authorize(PermissionKeys.CanViewOwnEhsWork)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> StartEhsAction(Guid id, [FromBody] EhsVersionRequest request) => Done(await actions.Start(id, request.Version, Actor));

    /// <summary>The responsible person says their action is done, with a comment or file. The rules decide whether that closes it.</summary>
    [HttpPut("my-work/actions/{id:guid}/done")]
    [Authorize(PermissionKeys.CanViewOwnEhsWork)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> FinishEhsAction(Guid id, [FromBody] FinishEhsActionRequest request) => Done(await actions.Finish(id, request, Actor));

    /// <summary>The responsible person comments on their action. Files are added to the comment afterwards.</summary>
    [HttpPost("my-work/actions/{id:guid}/comments")]
    [Authorize(PermissionKeys.CanViewOwnEhsWork)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CommentOnOwnEhsAction(Guid id, [FromBody] AddEhsCommentRequest request) => Answer(await actions.CommentOwn(id, request, Actor));

    /// <summary>How many records and actions are open, overdue or waiting for closing, among the records this person may see.</summary>
    [HttpGet("overview")]
    [AnyPermission(PermissionKeys.CanViewAllIncidents, PermissionKeys.CanViewTeamIncidents, PermissionKeys.CanViewAllObservations, PermissionKeys.CanViewTeamObservations, PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanViewTeamEhsInspections)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsOverviewDto))]
    public async Task<IResult> GetEhsOverview() => Answer(await overview.Get(Actor));

    /// <summary>The open records this person may see, with how many of their actions are open, closed and overdue.</summary>
    [HttpGet("overview/records")]
    [AnyPermission(PermissionKeys.CanViewAllIncidents, PermissionKeys.CanViewTeamIncidents, PermissionKeys.CanViewAllObservations, PermissionKeys.CanViewTeamObservations)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<EhsOverviewLineDto>>))]
    public async Task<IResult> GetEhsOverviewRecords([FromQuery] EhsOverviewQuery query) => Answer(await overview.Records(query, Actor));

    /// <summary>The sites, departments and list choices for the EHS forms and filters.</summary>
    [HttpGet("options")]
    [AnyPermission(PermissionKeys.CanReportIncident, PermissionKeys.CanReportObservation, PermissionKeys.CanViewAllIncidents, PermissionKeys.CanViewTeamIncidents, PermissionKeys.CanViewAllObservations, PermissionKeys.CanViewTeamObservations, PermissionKeys.CanViewAllEhsActions, PermissionKeys.CanViewTeamEhsActions,
        PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanViewTeamEhsInspections, PermissionKeys.CanCreateEhsInspection,
        PermissionKeys.CanViewAllEhsAudits, PermissionKeys.CanViewTeamEhsAudits, PermissionKeys.CanCreateEhsAudit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsOptionsDto))]
    public async Task<IResult> GetEhsOptions() => Answer(await views.Options());

    /// <summary>Everybody who works here, by name and department only.</summary>
    [HttpGet("people")]
    [AnyPermission(PermissionKeys.CanReportIncident, PermissionKeys.CanReportObservation, PermissionKeys.CanRecordIncident, PermissionKeys.CanRecordObservation, PermissionKeys.CanEditIncident, PermissionKeys.CanEditObservation, PermissionKeys.CanEditInjuryDetails)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsPersonChoiceDto>))]
    public async Task<IResult> GetEhsPeople() => Answer(await views.People());
}
