using API.Authorization;
using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.ShiftCrews;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[ApiController]
[Route("api/v{version:apiVersion}/shift-crews")]
[Authorize]
public class ShiftCrewController(IShiftCrewRepository repository) : ControllerBase
{
    /// <summary>Creates a shift crew.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanCreateShiftCrew)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateShiftCrew([FromBody] CreateShiftCrewRequest request)
    {
        var result = await repository.CreateShiftCrew(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Lists every shift crew.</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewShiftCrews)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<ShiftCrewDto>))]
    public async Task<IResult> GetShiftCrews([FromQuery] Guid? departmentId = null)
    {
        var result = await repository.GetShiftCrews(departmentId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Lists the active people of a department by name, for choosing who is in a crew.</summary>
    [HttpGet("candidates")]
    [AnyPermission(PermissionKeys.CanCreateShiftCrew, PermissionKeys.CanEditShiftCrew)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<ShiftCrewCandidateDto>))]
    public async Task<IResult> GetCandidates([FromQuery] Guid departmentId)
    {
        var result = await repository.GetCandidates(departmentId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Changes a shift crew. People already rostered keep their shifts.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(PermissionKeys.CanEditShiftCrew)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateShiftCrew([FromRoute] Guid id, [FromBody] CreateShiftCrewRequest request)
    {
        var result = await repository.UpdateShiftCrew(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Deletes a shift crew. People already rostered keep their shifts.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(PermissionKeys.CanDeleteShiftCrew)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> DeleteShiftCrew([FromRoute] Guid id)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var userId)) return TypedResults.Unauthorized();

        var result = await repository.DeleteShiftCrew(id, userId);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
