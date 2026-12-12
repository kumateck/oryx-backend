using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.ShiftSwaps;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[ApiController]
[Route("api/v{version:apiVersion}/shift-swaps")]
[Authorize]
public class ShiftSwapController(IShiftSwapRepository repository) : ControllerBase
{
    /// <summary>
    /// Returns swap requests of the departments the signed-in person plans for, those waiting for a decision first.
    /// </summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewShiftSwapRequests)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<ShiftSwapDto>>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetShiftSwaps([FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] ShiftSwapStatus? status = null)
    {
        var result = await repository.GetSwaps(page, pageSize, status);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Approves a swap both people agreed to and changes the roster. Refused for either of them.
    /// </summary>
    [HttpPost("{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveShiftSwap)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> ApproveShiftSwap([FromRoute] Guid id, [FromBody] RosterDecisionRequest request)
    {
        var result = await repository.ApproveSwap(id, request?.Reason);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Refuses a swap with a reason.
    /// </summary>
    [HttpPost("{id:guid}/reject")]
    [Authorize(PermissionKeys.CanApproveShiftSwap)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> RejectShiftSwap([FromRoute] Guid id, [FromBody] RosterDecisionRequest request)
    {
        var result = await repository.RejectSwap(id, request?.Reason);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
