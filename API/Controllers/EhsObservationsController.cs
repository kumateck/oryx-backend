using API.Authorization;
using APP.Extensions;
using APP.Services.Ehs;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>EHS observations: reported by anybody, completed by the EHS team.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/ehs/observations")]
[Tags("Ehs")]
public class EhsObservationsController(EhsReports reports, EhsReportViews views) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    private static IResult Done<T>(Result<T> result) => result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();

    /// <summary>Reports an observation.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanReportObservation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> ReportEhsObservation([FromBody] ReportEhsRequest request) => Answer(await reports.Report(EhsReportKind.Observation, request, Actor));

    /// <summary>Records an observation in full. It starts in progress. Needs sight of every observation as well.</summary>
    [HttpPost("record")]
    [Authorize(PermissionKeys.CanRecordObservation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RecordEhsObservation([FromBody] RecordEhsReportRequest request) => Answer(await reports.Record(EhsReportKind.Observation, request, Actor));

    /// <summary>Corrects your own report, until the EHS team starts on it.</summary>
    [HttpPut("{id:guid}/own-report")]
    [Authorize(PermissionKeys.CanReportObservation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CorrectOwnEhsObservation(Guid id, [FromBody] ReportEhsRequest request) => Done(await reports.CorrectOwn(EhsReportKind.Observation, id, request, Actor));

    /// <summary>The observations this person may see: all of them, or those reported by people below them.</summary>
    [HttpGet]
    [AnyPermission(PermissionKeys.CanViewAllObservations, PermissionKeys.CanViewTeamObservations)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<EhsReportLineDto>>))]
    public async Task<IResult> GetEhsObservations([FromQuery] EhsReportQuery query) => Answer(await views.List(EhsReportKind.Observation, query, Actor));

    /// <summary>One observation with its people and files.</summary>
    [HttpGet("{id:guid}")]
    [AnyPermission(PermissionKeys.CanViewAllObservations, PermissionKeys.CanViewTeamObservations)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsReportDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsObservation(Guid id) => Answer(await views.Get(EhsReportKind.Observation, id, Actor));

    /// <summary>What changed in an observation, the newest first.</summary>
    [HttpGet("{id:guid}/history")]
    [AnyPermission(PermissionKeys.CanViewAllObservations, PermissionKeys.CanViewTeamObservations)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsHistoryDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsObservationHistory(Guid id) => Answer(await views.History(EhsReportKind.Observation, id, Actor));

    /// <summary>The EHS team starts on a reported observation.</summary>
    [HttpPut("{id:guid}/start")]
    [Authorize(PermissionKeys.CanEditObservation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> StartEhsObservation(Guid id, [FromBody] EhsVersionRequest request) => Done(await reports.Start(EhsReportKind.Observation, id, request.Version, Actor));

    /// <summary>Completes or corrects an observation that was started.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(PermissionKeys.CanEditObservation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateEhsObservation(Guid id, [FromBody] SaveEhsReportRequest request) => Done(await reports.Save(EhsReportKind.Observation, id, request, Actor));

    /// <summary>Turns an observation in which somebody was hurt into an incident. Needs the permission to edit incidents as well.</summary>
    [HttpPut("{id:guid}/make-incident")]
    [Authorize(PermissionKeys.CanEditObservation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> MakeEhsIncident(Guid id, [FromBody] EhsVersionRequest request) => Done(await reports.MakeIncident(id, request.Version, Actor));

    /// <summary>Adds somebody involved or a witness.</summary>
    [HttpPost("{id:guid}/people")]
    [Authorize(PermissionKeys.CanEditObservation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AddEhsObservationPerson(Guid id, [FromBody] SaveEhsObservationPersonRequest request) => Done(await reports.SaveObservationPerson(id, null, request, Actor));

    /// <summary>Changes somebody involved or a witness.</summary>
    [HttpPut("{id:guid}/people/{personId:guid}")]
    [Authorize(PermissionKeys.CanEditObservation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateEhsObservationPerson(Guid id, Guid personId, [FromBody] SaveEhsObservationPersonRequest request) => Done(await reports.SaveObservationPerson(id, personId, request, Actor));

    /// <summary>Takes somebody involved or a witness out again.</summary>
    [HttpDelete("{id:guid}/people/{personId:guid}")]
    [Authorize(PermissionKeys.CanEditObservation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RemoveEhsObservationPerson(Guid id, Guid personId, [FromQuery] int version) => Done(await reports.RemoveObservationPerson(id, personId, version, Actor));

    /// <summary>Asks for an observation to be closed. Refused with what is missing while something still has to be done.</summary>
    [HttpPut("{id:guid}/request-closure")]
    [Authorize(PermissionKeys.CanRequestObservationClosure)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RequestEhsObservationClosure(Guid id, [FromBody] EhsVersionRequest request) => Done(await reports.RequestClosure(EhsReportKind.Observation, id, request.Version, Actor));

    /// <summary>Closes an observation that waits for it, or signs this person's stage. Never by the person who asked, unless Settings names them.</summary>
    [HttpPut("{id:guid}/close")]
    [Authorize(PermissionKeys.CanCloseObservation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CloseEhsObservation(Guid id, [FromBody] EhsVersionRequest request) => Done(await reports.Close(EhsReportKind.Observation, id, request.Version, Actor));

    /// <summary>Returns an observation that waits for closing to the EHS team, with a reason.</summary>
    [HttpPut("{id:guid}/return")]
    [Authorize(PermissionKeys.CanCloseObservation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReturnEhsObservation(Guid id, [FromBody] EhsReasonRequest request) => Done(await reports.ReturnClosure(EhsReportKind.Observation, id, request, Actor));

    /// <summary>Opens a closed observation again, with a reason.</summary>
    [HttpPut("{id:guid}/reopen")]
    [Authorize(PermissionKeys.CanReopenObservation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReopenEhsObservation(Guid id, [FromBody] EhsReasonRequest request) => Done(await reports.Reopen(EhsReportKind.Observation, id, request, Actor));

    /// <summary>Cancels an observation that is a duplicate or not genuine, with a reason. Its unfinished actions are cancelled too.</summary>
    [HttpPut("{id:guid}/cancel")]
    [Authorize(PermissionKeys.CanCancelObservation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CancelEhsObservation(Guid id, [FromBody] EhsReasonRequest request) => Done(await reports.Cancel(EhsReportKind.Observation, id, request, Actor));
}
