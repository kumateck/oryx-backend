using API.Authorization;
using APP.Extensions;
using APP.Services.Ehs;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>EHS incidents: reported by anybody, completed by the EHS team.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/ehs/incidents")]
[Tags("Ehs")]
public class EhsIncidentsController(EhsReports reports, EhsReportViews views) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    private static IResult Done<T>(Result<T> result) => result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();

    /// <summary>Reports an incident.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanReportIncident)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> ReportEhsIncident([FromBody] ReportEhsRequest request) => Answer(await reports.Report(EhsReportKind.Incident, request, Actor));

    /// <summary>Records an incident in full: what happened, when and where. It starts in progress. People, findings, costs and files are added to it afterwards.</summary>
    [HttpPost("record")]
    [Authorize(PermissionKeys.CanRecordIncident)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RecordEhsIncident([FromBody] RecordEhsReportRequest request) => Answer(await reports.Record(EhsReportKind.Incident, request, Actor));

    /// <summary>Corrects your own report, until the EHS team starts on it.</summary>
    [HttpPut("{id:guid}/own-report")]
    [Authorize(PermissionKeys.CanReportIncident)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CorrectOwnEhsIncident(Guid id, [FromBody] ReportEhsRequest request) => Done(await reports.CorrectOwn(EhsReportKind.Incident, id, request, Actor));

    /// <summary>The incidents this person may see: all of them, or those reported by people below them.</summary>
    [HttpGet]
    [AnyPermission(PermissionKeys.CanViewAllIncidents, PermissionKeys.CanViewTeamIncidents)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<EhsReportLineDto>>))]
    public async Task<IResult> GetEhsIncidents([FromQuery] EhsReportQuery query) => Answer(await views.List(EhsReportKind.Incident, query, Actor));

    /// <summary>One incident with its people and files. Who was hurt is left out without the injury details permission.</summary>
    [HttpGet("{id:guid}")]
    [AnyPermission(PermissionKeys.CanViewAllIncidents, PermissionKeys.CanViewTeamIncidents)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsReportDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsIncident(Guid id) => Answer(await views.Get(EhsReportKind.Incident, id, Actor));

    /// <summary>What changed in an incident, the newest first.</summary>
    [HttpGet("{id:guid}/history")]
    [AnyPermission(PermissionKeys.CanViewAllIncidents, PermissionKeys.CanViewTeamIncidents)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsHistoryDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsIncidentHistory(Guid id) => Answer(await views.History(EhsReportKind.Incident, id, Actor));

    /// <summary>The EHS team starts on a reported incident.</summary>
    [HttpPut("{id:guid}/start")]
    [Authorize(PermissionKeys.CanEditIncident)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> StartEhsIncident(Guid id, [FromBody] EhsVersionRequest request) => Done(await reports.Start(EhsReportKind.Incident, id, request.Version, Actor));

    /// <summary>Completes or corrects an incident that was started.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(PermissionKeys.CanEditIncident)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateEhsIncident(Guid id, [FromBody] SaveEhsReportRequest request) => Done(await reports.Save(EhsReportKind.Incident, id, request, Actor));

    /// <summary>Adds somebody involved, with their injuries.</summary>
    [HttpPost("{id:guid}/involved")]
    [Authorize(PermissionKeys.CanEditInjuryDetails)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AddEhsInvolvedPerson(Guid id, [FromBody] SaveEhsInvolvedRequest request) => Done(await reports.SaveInvolved(id, null, request, Actor));

    /// <summary>Changes somebody involved, with their injuries.</summary>
    [HttpPut("{id:guid}/involved/{personId:guid}")]
    [Authorize(PermissionKeys.CanEditInjuryDetails)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateEhsInvolvedPerson(Guid id, Guid personId, [FromBody] SaveEhsInvolvedRequest request) => Done(await reports.SaveInvolved(id, personId, request, Actor));

    /// <summary>Takes somebody involved, with their injuries out again.</summary>
    [HttpDelete("{id:guid}/involved/{personId:guid}")]
    [Authorize(PermissionKeys.CanEditInjuryDetails)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RemoveEhsInvolvedPerson(Guid id, Guid personId, [FromQuery] int version) => Done(await reports.RemoveInvolved(id, personId, version, Actor));

    /// <summary>What an incident cost, with a total for each currency.</summary>
    [HttpGet("{id:guid}/costs")]
    [Authorize(PermissionKeys.CanViewIncidentCosts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsIncidentCostsDto))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsIncidentCosts(Guid id) => Answer(await views.Costs(id, Actor));

    /// <summary>Adds a cost. The server works out the total.</summary>
    [HttpPost("{id:guid}/costs")]
    [Authorize(PermissionKeys.CanCreateIncidentCost)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AddEhsIncidentCost(Guid id, [FromBody] SaveEhsIncidentCostRequest request) => Done(await reports.AddCost(id, request, Actor));

    /// <summary>Changes a cost.</summary>
    [HttpPut("{id:guid}/costs/{costId:guid}")]
    [Authorize(PermissionKeys.CanEditIncidentCost)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateEhsIncidentCost(Guid id, Guid costId, [FromBody] SaveEhsIncidentCostRequest request) => Done(await reports.SaveCost(id, costId, request, Actor));

    /// <summary>Removes a cost. The history keeps it.</summary>
    [HttpDelete("{id:guid}/costs/{costId:guid}")]
    [Authorize(PermissionKeys.CanDeleteIncidentCost)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RemoveEhsIncidentCost(Guid id, Guid costId, [FromQuery] int version) => Done(await reports.RemoveCost(id, costId, version, Actor));

    /// <summary>Adds a witness.</summary>
    [HttpPost("{id:guid}/witnesses")]
    [Authorize(PermissionKeys.CanEditIncident)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AddEhsWitness(Guid id, [FromBody] SaveEhsWitnessRequest request) => Done(await reports.SaveWitness(id, null, request, Actor));

    /// <summary>Changes a witness.</summary>
    [HttpPut("{id:guid}/witnesses/{personId:guid}")]
    [Authorize(PermissionKeys.CanEditIncident)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateEhsWitness(Guid id, Guid personId, [FromBody] SaveEhsWitnessRequest request) => Done(await reports.SaveWitness(id, personId, request, Actor));

    /// <summary>Takes a witness out again.</summary>
    [HttpDelete("{id:guid}/witnesses/{personId:guid}")]
    [Authorize(PermissionKeys.CanEditIncident)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RemoveEhsWitness(Guid id, Guid personId, [FromQuery] int version) => Done(await reports.RemoveWitness(id, personId, version, Actor));

    /// <summary>Asks for an incident to be closed. Refused with what is missing while something still has to be done.</summary>
    [HttpPut("{id:guid}/request-closure")]
    [Authorize(PermissionKeys.CanRequestIncidentClosure)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RequestEhsIncidentClosure(Guid id, [FromBody] EhsVersionRequest request) => Done(await reports.RequestClosure(EhsReportKind.Incident, id, request.Version, Actor));

    /// <summary>Closes an incident that waits for it, or signs this person's stage. Never by the person who asked, unless Settings names them.</summary>
    [HttpPut("{id:guid}/close")]
    [Authorize(PermissionKeys.CanCloseIncident)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CloseEhsIncident(Guid id, [FromBody] EhsVersionRequest request) => Done(await reports.Close(EhsReportKind.Incident, id, request.Version, Actor));

    /// <summary>Returns an incident that waits for closing to the EHS team, with a reason.</summary>
    [HttpPut("{id:guid}/return")]
    [Authorize(PermissionKeys.CanCloseIncident)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReturnEhsIncident(Guid id, [FromBody] EhsReasonRequest request) => Done(await reports.ReturnClosure(EhsReportKind.Incident, id, request, Actor));

    /// <summary>Opens a closed incident again, with a reason.</summary>
    [HttpPut("{id:guid}/reopen")]
    [Authorize(PermissionKeys.CanReopenIncident)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReopenEhsIncident(Guid id, [FromBody] EhsReasonRequest request) => Done(await reports.Reopen(EhsReportKind.Incident, id, request, Actor));

    /// <summary>Cancels an incident that is a duplicate or not genuine, with a reason. Its unfinished actions are cancelled too.</summary>
    [HttpPut("{id:guid}/cancel")]
    [Authorize(PermissionKeys.CanCancelIncident)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CancelEhsIncident(Guid id, [FromBody] EhsReasonRequest request) => Done(await reports.Cancel(EhsReportKind.Incident, id, request, Actor));
}
