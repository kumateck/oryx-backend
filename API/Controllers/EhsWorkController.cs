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
public class EhsWorkController(EhsReportViews views) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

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

    /// <summary>The sites, departments and list choices for the EHS forms and filters.</summary>
    [HttpGet("options")]
    [AnyPermission(PermissionKeys.CanReportIncident, PermissionKeys.CanReportObservation, PermissionKeys.CanViewAllIncidents, PermissionKeys.CanViewTeamIncidents, PermissionKeys.CanViewAllObservations, PermissionKeys.CanViewTeamObservations)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsOptionsDto))]
    public async Task<IResult> GetEhsOptions() => Answer(await views.Options());

    /// <summary>Everybody who works here, by name and department only.</summary>
    [HttpGet("people")]
    [AnyPermission(PermissionKeys.CanReportIncident, PermissionKeys.CanReportObservation, PermissionKeys.CanEditIncident, PermissionKeys.CanEditObservation, PermissionKeys.CanEditInjuryDetails)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsPersonChoiceDto>))]
    public async Task<IResult> GetEhsPeople() => Answer(await views.People());
}
