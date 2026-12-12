using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.ShiftHandovers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[ApiController]
[Route("api/v{version:apiVersion}/shift-handovers")]
[Authorize]
public class ShiftHandoverController(IShiftHandoverRepository repository) : ControllerBase
{
    /// <summary>Lists the handovers of the signed-in person's departments, newest first.</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewShiftHandovers)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<ShiftHandoverListDto>>))]
    public async Task<IResult> GetShiftHandovers([FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] ShiftHandoverStatus? status = null)
    {
        var result = await repository.GetHandovers(page, pageSize, status);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Returns one handover with its notes and open batches.</summary>
    [HttpGet("{id:guid}")]
    [Authorize(PermissionKeys.CanViewShiftHandovers)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ShiftHandoverDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetShiftHandover([FromRoute] Guid id)
    {
        var result = await repository.GetHandover(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Returns the departments, lines, shifts and open batches a handover can be written for.</summary>
    [HttpGet("options")]
    [Authorize(PermissionKeys.CanWriteShiftHandover)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(HandoverOptionsDto))]
    public async Task<IResult> GetShiftHandoverOptions()
    {
        var result = await repository.GetOptions();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Starts a handover as a draft.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanWriteShiftHandover)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateShiftHandover([FromBody] SaveShiftHandoverRequest request)
    {
        var result = await repository.CreateHandover(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Changes a draft.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(PermissionKeys.CanWriteShiftHandover)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateShiftHandover([FromRoute] Guid id, [FromBody] SaveShiftHandoverRequest request)
    {
        var result = await repository.UpdateHandover(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Deletes a draft. A signed handover is kept.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(PermissionKeys.CanWriteShiftHandover)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DeleteShiftHandover([FromRoute] Guid id)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var userId)) return TypedResults.Unauthorized();

        var result = await repository.DeleteHandover(id, userId);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Signs the handover for the outgoing shift. It cannot be changed after this.</summary>
    [HttpPut("{id:guid}/hand-over")]
    [Authorize(PermissionKeys.CanWriteShiftHandover)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> HandOverShift([FromRoute] Guid id)
    {
        var result = await repository.HandOver(id);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Signs the handover for the incoming shift. Never the person who handed it over.</summary>
    [HttpPut("{id:guid}/receive")]
    [Authorize(PermissionKeys.CanReceiveShiftHandover)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReceiveShiftHandover([FromRoute] Guid id, [FromBody] ReceiveShiftHandoverRequest request)
    {
        var result = await repository.Receive(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
