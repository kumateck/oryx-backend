using API.Authorization;
using APP.Extensions;
using APP.Services.Ehs;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>The regulations that apply to the company, and the checks of whether they are met.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/ehs/regulations")]
[Tags("Ehs")]
public class EhsRegulationsController(EhsRegulations regulations, EhsComplianceViews views) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    private static IResult Done<T>(Result<T> result) => result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();

    /// <summary>The regulations with their status, which is worked out now.</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewEhsRegulations)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<EhsRegulationLineDto>>))]
    public async Task<IResult> GetEhsRegulations([FromQuery] EhsRegulationQuery query) => Answer(await views.Regulations(query, Actor));

    /// <summary>The sites, types, governing bodies and people to choose from.</summary>
    [HttpGet("options")]
    [AnyPermission(PermissionKeys.CanViewEhsRegulations, PermissionKeys.CanCreateEhsRegulation, PermissionKeys.CanEditEhsRegulation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsRegulationOptionsDto))]
    public async Task<IResult> GetEhsRegulationOptions() => Answer(await views.RegulationOptions());

    /// <summary>One regulation with its checks and files.</summary>
    [HttpGet("{id:guid}")]
    [Authorize(PermissionKeys.CanViewEhsRegulations)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsRegulationDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsRegulation(Guid id) => Answer(await views.Regulation(id, Actor));

    /// <summary>Who changed what, the newest first.</summary>
    [HttpGet("{id:guid}/history")]
    [Authorize(PermissionKeys.CanViewEhsRegulations)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsHistoryDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsRegulationHistory(Guid id) => Answer(await views.RegulationHistory(id, Actor));

    /// <summary>Adds a regulation.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanCreateEhsRegulation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateEhsRegulation([FromBody] SaveEhsRegulationRequest request) => Answer(await regulations.Add(request, Actor));

    /// <summary>Changes a regulation in force.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(PermissionKeys.CanEditEhsRegulation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateEhsRegulation(Guid id, [FromBody] UpdateEhsRegulationRequest request) => Done(await regulations.Save(id, request, Actor));

    /// <summary>Ends a regulation that no longer applies, with a reason, and cancels its unfinished actions.</summary>
    [HttpPut("{id:guid}/end")]
    [Authorize(PermissionKeys.CanEditEhsRegulation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EndEhsRegulation(Guid id, [FromBody] EhsReasonRequest request) => Done(await regulations.End(id, request, Actor));

    /// <summary>Puts an ended regulation back in force, with a reason.</summary>
    [HttpPut("{id:guid}/resume")]
    [Authorize(PermissionKeys.CanEditEhsRegulation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ResumeEhsRegulation(Guid id, [FromBody] EhsReasonRequest request) => Done(await regulations.Resume(id, request, Actor));

    /// <summary>Records a check. It is never changed afterwards. Files are added to it with its ID.</summary>
    [HttpPost("{id:guid}/assessments")]
    [Authorize(PermissionKeys.CanAssessEhsRegulation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AssessEhsRegulation(Guid id, [FromBody] CreateEhsAssessmentRequest request) => Answer(await regulations.Assess(id, request, Actor));

    /// <summary>Deletes a regulation without checks, licences and actions.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(PermissionKeys.CanDeleteEhsRegulation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DeleteEhsRegulation(Guid id, [FromQuery] int version) => Done(await regulations.Remove(id, version, Actor));
}
