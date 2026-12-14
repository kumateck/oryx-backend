using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.Leavers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[ApiController]
[Route("api/v{version:apiVersion}/leaver")]
[Authorize]
public class LeaverController(ILeaverRepository repository) : ControllerBase
{
    /// <summary>Lists people who are leaving or have left.</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewLeavers)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<LeaverListDto>>))]
    public async Task<IResult> GetLeavers([FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] string searchQuery = null, [FromQuery] LeaverStatus? status = null)
    {
        var result = await repository.GetLeavers(page, pageSize, searchQuery, status);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Returns the checklist of one leaver. The reason, notes and pay come only to people who manage leavers.</summary>
    [HttpGet("{id:guid}")]
    [Authorize(PermissionKeys.CanViewLeavers)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(LeaverDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetLeaver([FromRoute] Guid id)
    {
        var result = await repository.GetLeaver(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Returns the people who work here now and the usual notice, for the form.</summary>
    [HttpGet("options")]
    [Authorize(PermissionKeys.CanCreateLeaver)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(LeaverOptionsDto))]
    public async Task<IResult> GetLeaverOptions()
    {
        var result = await repository.GetOptions();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Records that somebody is leaving and tells the departments what to sign off.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanCreateLeaver)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> StartLeaver([FromBody] StartLeaverRequest request)
    {
        var result = await repository.Start(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Changes the dates, reason, leave days to pay or final pay note.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(PermissionKeys.CanEditLeaver)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateLeaver([FromRoute] Guid id, [FromBody] UpdateLeaverRequest request)
    {
        var result = await repository.Update(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Signs off one line, or takes the signature back. A department signs only its own lines.</summary>
    [HttpPut("{id:guid}/items/{itemId:guid}")]
    [Authorize(PermissionKeys.CanClearLeaverItem)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ClearLeaverItem([FromRoute] Guid id, [FromRoute] Guid itemId, [FromBody] ClearLeaverItemRequest request)
    {
        var result = await repository.Clear(id, itemId, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>After the last day, makes the employee inactive and closes their sign-in.</summary>
    [HttpPut("{id:guid}/complete")]
    [Authorize(PermissionKeys.CanCompleteLeaver)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CompleteLeaver([FromRoute] Guid id)
    {
        var result = await repository.Complete(id);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Stops the process because the person stays.</summary>
    [HttpPut("{id:guid}/cancel")]
    [Authorize(PermissionKeys.CanEditLeaver)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CancelLeaver([FromRoute] Guid id, [FromBody] CancelLeaverRequest request)
    {
        var result = await repository.Cancel(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Returns what every leaver must hand back or have signed off.</summary>
    [HttpGet("checklist")]
    [Authorize(PermissionKeys.CanViewLeaverChecklist)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(LeaverChecklistDto))]
    public async Task<IResult> GetLeaverChecklist()
    {
        var result = await repository.GetChecklist();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Replaces the checklist for people who leave from now on.</summary>
    [HttpPut("checklist")]
    [Authorize(PermissionKeys.CanManageLeaverChecklist)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SaveLeaverChecklist([FromBody] SaveLeaverChecklistRequest request)
    {
        var result = await repository.SaveChecklist(request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
