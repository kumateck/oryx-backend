using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.StaffingNeeds;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[ApiController]
[Route("api/v{version:apiVersion}/staffing-needs")]
[Authorize]
public class StaffingNeedController(IStaffingNeedRepository repository) : ControllerBase
{
    /// <summary>Lists the smallest team each line or room needs.</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewStaffingNeeds)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<StaffingNeedDto>))]
    public async Task<IResult> GetStaffingNeeds()
    {
        var result = await repository.GetNeeds();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Sets what a line needs, on every shift or on one.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanCreateStaffingNeed)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateStaffingNeed([FromBody] SaveStaffingNeedRequest request)
    {
        var result = await repository.CreateNeed(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Changes what a line needs.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(PermissionKeys.CanEditStaffingNeed)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateStaffingNeed([FromRoute] Guid id, [FromBody] SaveStaffingNeedRequest request)
    {
        var result = await repository.UpdateNeed(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Deletes a staffing need, so the line is no longer checked for it.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(PermissionKeys.CanDeleteStaffingNeed)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> DeleteStaffingNeed([FromRoute] Guid id)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var userId)) return TypedResults.Unauthorized();

        var result = await repository.DeleteNeed(id, userId);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
