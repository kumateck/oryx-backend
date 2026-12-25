using APP.Extensions;
using APP.Services.Ehs;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>The checklists EHS inspections are made from.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/ehs/checklists")]
[Tags("Ehs")]
public class EhsChecklistsController(EhsChecklists checklists) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    private static IResult Done<T>(Result<T> result) => result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();

    /// <summary>All checklists, with those that are switched off.</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewEhsChecklists)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsChecklistLineDto>))]
    public async Task<IResult> GetEhsChecklists() => Answer(await checklists.List());

    /// <summary>One checklist with its questions in order.</summary>
    [HttpGet("{id:guid}")]
    [Authorize(PermissionKeys.CanViewEhsChecklists)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsChecklistDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsChecklist(Guid id) => Answer(await checklists.Get(id));

    /// <summary>Who changed what in a checklist, the newest first.</summary>
    [HttpGet("{id:guid}/history")]
    [Authorize(PermissionKeys.CanViewEhsChecklists)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsHistoryDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsChecklistHistory(Guid id) => Answer(await checklists.History(id));

    /// <summary>Makes a checklist.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanCreateEhsChecklist)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateEhsChecklist([FromBody] SaveEhsChecklistRequest request) => Answer(await checklists.Add(request, Actor));

    /// <summary>Changes a checklist, or switches it on or off. Inspections already made keep their questions.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(PermissionKeys.CanEditEhsChecklist)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateEhsChecklist(Guid id, [FromBody] SaveEhsChecklistRequest request) => Done(await checklists.Save(id, request, Actor));

    /// <summary>Deletes a checklist no inspection was ever made from.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(PermissionKeys.CanDeleteEhsChecklist)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DeleteEhsChecklist(Guid id, [FromQuery] int version) => Done(await checklists.Remove(id, version, Actor));
}
