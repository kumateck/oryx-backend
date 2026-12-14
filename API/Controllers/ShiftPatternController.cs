using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.ShiftPatterns;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[ApiController]
[Route("api/v{version:apiVersion}/shift-patterns")]
[Authorize]
public class ShiftPatternController(IShiftPatternRepository repository) : ControllerBase
{
    /// <summary>Creates a shift pattern.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanCreateShiftPattern)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateShiftPattern([FromBody] CreateShiftPatternRequest request)
    {
        var result = await repository.CreateShiftPattern(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Lists every shift pattern.</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewShiftPatterns)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<ShiftPatternDto>))]
    public async Task<IResult> GetShiftPatterns()
    {
        var result = await repository.GetShiftPatterns();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Changes a shift pattern. People already rostered keep their shifts.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(PermissionKeys.CanEditShiftPattern)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateShiftPattern([FromRoute] Guid id, [FromBody] CreateShiftPatternRequest request)
    {
        var result = await repository.UpdateShiftPattern(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Deletes a shift pattern. People already rostered keep their shifts.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(PermissionKeys.CanDeleteShiftPattern)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> DeleteShiftPattern([FromRoute] Guid id)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var userId)) return TypedResults.Unauthorized();

        var result = await repository.DeleteShiftPattern(id, userId);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
