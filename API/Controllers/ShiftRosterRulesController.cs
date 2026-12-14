using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.ShiftRosters;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[ApiController]
[Route("api/v{version:apiVersion}/shift-roster-rules")]
[Authorize]
public class ShiftRosterRulesController(IShiftRosterRulesRepository repository) : ControllerBase
{
    /// <summary>
    /// Returns how rosters are approved, how much notice staff get and who may swap shifts.
    /// </summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewShiftRosterRules)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ShiftRosterRulesDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetShiftRosterRules()
    {
        var result = await repository.GetRules();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Changes the roster rules for the whole company.
    /// </summary>
    [HttpPut]
    [Authorize(PermissionKeys.CanManageShiftRosterRules)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> UpdateShiftRosterRules([FromBody] ShiftRosterRulesDto request)
    {
        var result = await repository.UpdateRules(request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
