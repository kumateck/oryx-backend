using APP.Extensions;
using APP.Services.Ehs;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>EHS records on paper. Each call is written into the history of the record, so these are steps and not reads.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/ehs")]
[Tags("Ehs")]
public class EhsPrintsController(EhsPrints prints) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>Gives an incident for printing and records that. Injury details only when asked for, with their permission.</summary>
    [HttpPost("incidents/{id:guid}/print")]
    [Authorize(PermissionKeys.CanPrintIncident)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsReportPrintDto))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> PrintEhsIncident(Guid id, [FromBody] PrintEhsRequest request) => Answer(await prints.Report(EhsReportKind.Incident, id, request, Actor));

    /// <summary>Gives an observation for printing and records that. Pictures of injuries only when asked for, with their permission.</summary>
    [HttpPost("observations/{id:guid}/print")]
    [Authorize(PermissionKeys.CanPrintObservation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsReportPrintDto))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> PrintEhsObservation(Guid id, [FromBody] PrintEhsRequest request) => Answer(await prints.Report(EhsReportKind.Observation, id, request, Actor));

    /// <summary>Gives an inspection for printing and records that. Pictures of injuries only when asked for, with their permission.</summary>
    [HttpPost("inspections/{id:guid}/print")]
    [Authorize(PermissionKeys.CanPrintEhsInspection)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsInspectionPrintDto))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> PrintEhsInspection(Guid id, [FromBody] PrintEhsRequest request) => Answer(await prints.Inspection(id, request, Actor));

    /// <summary>Gives an audit for printing and records that. Pictures of injuries only when asked for, with their permission.</summary>
    [HttpPost("audits/{id:guid}/print")]
    [Authorize(PermissionKeys.CanPrintEhsAudit)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsAuditPrintDto))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> PrintEhsAudit(Guid id, [FromBody] PrintEhsRequest request) => Answer(await prints.Audit(id, request, Actor));
}
