using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.ShiftSwaps;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[ApiController]
[Route("api/v{version:apiVersion}/my-shifts")]
[Authorize]
public class MyShiftsController(IShiftSwapRepository repository) : ControllerBase
{
    /// <summary>
    /// Returns the signed-in person's own published shifts.
    /// </summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewOwnShifts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(MyShiftsDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetMyShifts([FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var result = await repository.GetMyShifts(from, to);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Returns the swaps the signed-in person asked for or was asked to take.
    /// </summary>
    [HttpGet("swaps")]
    [Authorize(PermissionKeys.CanViewOwnShifts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<ShiftSwapDto>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetMySwaps()
    {
        var result = await repository.GetMySwaps();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Returns the colleagues who can be asked to take one of the signed-in person's shifts.
    /// </summary>
    [HttpGet("{assignmentId:guid}/colleagues")]
    [Authorize(PermissionKeys.CanRequestShiftSwap)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<SwapColleagueDto>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetSwapColleagues([FromRoute] Guid assignmentId)
    {
        var result = await repository.GetColleagues(assignmentId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Returns a colleague's shifts on the same roster that can be taken in return.
    /// </summary>
    [HttpGet("{assignmentId:guid}/colleagues/{employeeId:guid}/shifts")]
    [Authorize(PermissionKeys.CanRequestShiftSwap)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<MyShiftDto>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetColleagueShifts([FromRoute] Guid assignmentId, [FromRoute] Guid employeeId)
    {
        var result = await repository.GetColleagueShifts(assignmentId, employeeId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Asks a colleague to take a shift, or to exchange it for one of theirs.
    /// </summary>
    [HttpPost("swaps")]
    [Authorize(PermissionKeys.CanRequestShiftSwap)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> RequestSwap([FromBody] CreateShiftSwapRequest request)
    {
        var result = await repository.RequestSwap(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Agrees to a swap the signed-in person was asked for and sends it to the supervisor.
    /// </summary>
    [HttpPost("swaps/{id:guid}/accept")]
    [Authorize(PermissionKeys.CanRequestShiftSwap)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> AcceptSwap([FromRoute] Guid id)
    {
        var result = await repository.AcceptSwap(id);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Declines a swap the signed-in person was asked for.
    /// </summary>
    [HttpPost("swaps/{id:guid}/decline")]
    [Authorize(PermissionKeys.CanRequestShiftSwap)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> DeclineSwap([FromRoute] Guid id)
    {
        var result = await repository.DeclineSwap(id);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Takes back a swap request before it is decided.
    /// </summary>
    [HttpPost("swaps/{id:guid}/cancel")]
    [Authorize(PermissionKeys.CanRequestShiftSwap)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CancelSwap([FromRoute] Guid id)
    {
        var result = await repository.CancelSwap(id);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
