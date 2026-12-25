using APP.Extensions;
using APP.Services.Ehs;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>Environment, health and safety: the lists and rules, and the private files on EHS records.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/ehs")]
[Tags("Ehs")]
public class EhsController(EhsSetup setup, EhsFiles files) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    private static IResult Done<T>(Result<T> result) => result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();

    /// <summary>One EHS list in its order, with the choices that are switched off.</summary>
    [HttpGet("lists/{kind}")]
    [Authorize(PermissionKeys.CanViewEhsLists)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsListItemDto>))]
    public async Task<IResult> GetEhsList(EhsListKind kind) => Answer(await setup.GetList(kind));

    /// <summary>Adds a choice at the end of a list.</summary>
    [HttpPost("lists")]
    [Authorize(PermissionKeys.CanCreateEhsListItem)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateEhsListItem([FromBody] CreateEhsListItemRequest request) => Answer(await setup.AddItem(request, Actor));

    /// <summary>Renames a choice, moves it, or switches it on or off.</summary>
    [HttpPut("lists/items/{id:guid}")]
    [Authorize(PermissionKeys.CanEditEhsListItem)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateEhsListItem(Guid id, [FromBody] UpdateEhsListItemRequest request) => Done(await setup.UpdateItem(id, request, Actor));

    /// <summary>Deletes a choice no record ever used.</summary>
    [HttpDelete("lists/items/{id:guid}")]
    [Authorize(PermissionKeys.CanDeleteEhsListItem)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DeleteEhsListItem(Guid id) => Done(await setup.DeleteItem(id, Actor));

    /// <summary>The company's EHS rules.</summary>
    [HttpGet("rules")]
    [Authorize(PermissionKeys.CanViewEhsRules)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsRulesDto))]
    public async Task<IResult> GetEhsRules() => Answer(await setup.GetRules());

    /// <summary>Changes the EHS rules. Refused when somebody changed them since they were read.</summary>
    [HttpPut("rules")]
    [Authorize(PermissionKeys.CanEditEhsRules)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsRulesDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateEhsRules([FromBody] EhsRulesDto request) => Answer(await setup.UpdateRules(request, Actor));

    /// <summary>Adds a photo or document to a record the person may work on. It is private: the general file addresses refuse it.</summary>
    [HttpPost("files/{owner}/{recordId:guid}")]
    [Authorize(PermissionKeys.CanAddEhsFile)]
    [RequestSizeLimit(EhsFiles.Largest + 65536)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsFileDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AddEhsFile(EhsFileOwner owner, Guid recordId, IFormFile file, [FromQuery] bool showsInjury = false, [FromQuery] Guid? commentId = null, [FromQuery] Guid? questionId = null) =>
        Answer(await files.Add(owner, recordId, file, showsInjury, Actor, commentId, questionId));

    /// <summary>Opens a file for somebody who may see its record. A photo of an injury also needs the injury details permission.</summary>
    [HttpGet("files/{id:guid}")]
    [Authorize(PermissionKeys.CanViewEhsFile)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IFormFile))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsFile(Guid id)
    {
        var file = await files.Open(id, Actor);
        if (file.IsFailure) return file.ToProblemDetails();
        // The browser must not guess another type from the content, and shared caches must not keep it.
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "private, no-store";
        return TypedResults.File(file.Value.File, file.Value.ContentType, file.Value.Name);
    }

    /// <summary>Takes a file off a record that is still worked on.</summary>
    [HttpDelete("files/{id:guid}")]
    [Authorize(PermissionKeys.CanRemoveEhsFile)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RemoveEhsFile(Guid id) => Done(await files.Remove(id, Actor));
}
