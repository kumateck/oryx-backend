using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.LeaveBalances;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[ApiController]
[Route("api/v{version:apiVersion}/leave-balance")]
[Authorize]
public class LeaveBalanceController(ILeaveBalanceRepository repository) : ControllerBase
{
    /// <summary>
    /// Returns the annual leave balance of active staff for a leave year.
    /// </summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewLeaveBalances)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<LeaveBalanceDto>>))]
    public async Task<IResult> GetLeaveBalances([FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] string searchQuery = null,
        [FromQuery] Guid? departmentId = null, [FromQuery] int? year = null, [FromQuery] bool unconfirmedOnly = false)
    {
        var result = await repository.GetBalances(page, pageSize, searchQuery, departmentId, year, unconfirmedOnly);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Returns every line behind one person's balance.
    /// </summary>
    [HttpGet("{employeeId:guid}")]
    [Authorize(PermissionKeys.CanViewLeaveBalances)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(LeaveStatementDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetLeaveStatement([FromRoute] Guid employeeId, [FromQuery] int? year = null)
    {
        var result = await repository.GetStatement(employeeId, year);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Adds or removes days by hand, with a reason.
    /// </summary>
    [HttpPost("{employeeId:guid}/adjustment")]
    [Authorize(PermissionKeys.CanAdjustLeaveBalance)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> AdjustLeaveBalance([FromRoute] Guid employeeId, [FromBody] AdjustLeaveBalanceRequest request)
    {
        var result = await repository.Adjust(employeeId, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Records the balances HR confirmed, by staff number. Returns how many were set.
    /// </summary>
    [HttpPut("opening")]
    [Authorize(PermissionKeys.CanSetOpeningLeaveBalances)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(int))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> SetOpeningLeaveBalances([FromBody] SetOpeningBalancesRequest request)
    {
        var result = await repository.SetOpeningBalances(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }
}

[ApiController]
[Route("api/v{version:apiVersion}/leave-rules")]
[Authorize]
public class LeaveRulesController(ILeaveBalanceRepository repository) : ControllerBase
{
    /// <summary>
    /// Returns how staff earn annual leave and what they can carry over.
    /// </summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewLeaveRules)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(LeaveRulesDto))]
    public async Task<IResult> GetLeaveRules()
    {
        var result = await repository.GetRules();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Changes the leave rules for the whole company and gives the days that are due under them.
    /// </summary>
    [HttpPut]
    [Authorize(PermissionKeys.CanManageLeaveRules)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> UpdateLeaveRules([FromBody] LeaveRulesDto request)
    {
        var result = await repository.UpdateRules(request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}

[ApiController]
[Route("api/v{version:apiVersion}/my-leave")]
[Authorize]
public class MyLeaveController(ILeaveBalanceRepository repository, ILeaveRequestRepository requests, SHARED.Services.Identity.ICurrentUserService currentUser) : ControllerBase
{
    /// <summary>
    /// Returns the signed-in person's own leave balance, the lines behind it and their requests.
    /// </summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewOwnLeave)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(MyLeaveDto))]
    public async Task<IResult> GetMyLeave([FromQuery] int? year = null)
    {
        var result = await repository.GetMyLeave(year);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Lists the kinds of leave the signed-in person may ask for.</summary>
    [HttpGet("types")]
    [Authorize(PermissionKeys.CanRequestOwnLeave)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<OwnLeaveTypeDto>))]
    public async Task<IResult> GetMyLeaveTypes()
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await requests.GetOwnLeaveTypes(me);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Asks for leave for the signed-in person. It goes through the same approval as a request HR enters.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanRequestOwnLeave)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> RequestMyLeave([FromBody] RequestOwnLeaveRequest request)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await requests.RequestOwnLeave(request, me);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Takes back the signed-in person's own request while it is still waiting.</summary>
    [HttpPut("{id:guid}/cancel")]
    [Authorize(PermissionKeys.CanRequestOwnLeave)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CancelMyLeave([FromRoute] Guid id)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await requests.CancelOwnLeave(id, me);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
