using API.Authorization;
using APP.Extensions;
using APP.Services.Ehs;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>What the EHS team found wrong in an incident, observation or inspection.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/ehs/findings")]
[Tags("Ehs")]
public class EhsFindingsController(EhsFindings findings) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    private static IResult Done<T>(Result<T> result) => result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();

    /// <summary>The findings of a report. The key that counts is the one for the kind of the report.</summary>
    [HttpGet("of-report/{reportId:guid}")]
    [AnyPermission(PermissionKeys.CanViewAllIncidents, PermissionKeys.CanViewTeamIncidents, PermissionKeys.CanViewAllObservations, PermissionKeys.CanViewTeamObservations)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsFindingDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsFindings(Guid reportId) => Answer(await findings.List(reportId, Actor));

    /// <summary>The findings of an inspection.</summary>
    [HttpGet("of-inspection/{inspectionId:guid}")]
    [AnyPermission(PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanViewTeamEhsInspections)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsFindingDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsFindingsOfInspection(Guid inspectionId) => Answer(await findings.OfInspection(inspectionId, Actor));

    /// <summary>The findings of an audit.</summary>
    [HttpGet("of-audit/{auditId:guid}")]
    [AnyPermission(PermissionKeys.CanViewAllEhsAudits, PermissionKeys.CanViewTeamEhsAudits)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsFindingDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsFindingsOfAudit(Guid auditId) => Answer(await findings.OfInspection(auditId, Actor, EhsInspectionKind.Audit));

    /// <summary>Adds a finding to a report the EHS team works on, or to a submitted inspection or audit.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanCreateEhsFinding)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateEhsFinding([FromBody] CreateEhsFindingRequest request) => Answer(await findings.Add(request, Actor));

    /// <summary>Changes a finding.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(PermissionKeys.CanEditEhsFinding)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateEhsFinding(Guid id, [FromBody] SaveEhsFindingRequest request) => Done(await findings.Save(id, request, Actor));

    /// <summary>Deletes a finding that has no actions.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(PermissionKeys.CanDeleteEhsFinding)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DeleteEhsFinding(Guid id, [FromQuery] int version) => Done(await findings.Remove(id, version, Actor));
}
