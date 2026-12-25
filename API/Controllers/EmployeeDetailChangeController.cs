using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using Asp.Versioning;
using DOMAIN.Entities.EmployeeDetailChanges;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED.Services.Identity;

namespace API.Controllers;

/// <summary>The signed-in person's own details. No route takes an employee, so nobody else's can be asked for.</summary>
[ApiController]
[ApiVersion(1)]
[Route("api/v{version:apiVersion}/my-details")]
[Authorize]
public class MyDetailsController(IEmployeeDetailChangeRepository repository, ICurrentUserService currentUser) : ControllerBase
{
    /// <summary>Returns the signed-in person's own details and the changes they asked for.</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewOwnDetails)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(MyDetailsDto))]
    public async Task<IResult> GetMyDetails()
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.GetMine(me);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Asks for a change to the signed-in person's own details. Nothing changes until somebody approves it.</summary>
    [HttpPost("changes")]
    [Authorize(PermissionKeys.CanRequestOwnDetailChange)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RequestMyDetailChange([FromBody] RequestDetailChangeRequest request)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.Request(request, me);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Takes back the signed-in person's own request while it is still waiting.</summary>
    [HttpPut("changes/{id:guid}/withdraw")]
    [Authorize(PermissionKeys.CanRequestOwnDetailChange)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> WithdrawMyDetailChange([FromRoute] Guid id)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.Withdraw(id, me);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}

[ApiController]
[ApiVersion(1)]
[Route("api/v{version:apiVersion}/employee-detail-changes")]
[Authorize]
public class EmployeeDetailChangeController(IEmployeeDetailChangeRepository repository, ICurrentUserService currentUser) : ControllerBase
{
    /// <summary>Lists what employees asked to change, for the groups of details the reader may see.</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewEmployeeDetailChanges)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<EmployeeDetailChangeDto>>))]
    public async Task<IResult> GetEmployeeDetailChanges([FromQuery] DetailChangeStatus? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 10)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.GetChanges(status, page, pageSize, me);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Approves a request and updates the employee's record.</summary>
    [HttpPut("{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveEmployeeDetailChange)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveEmployeeDetailChange([FromRoute] Guid id, [FromBody] DecideDetailChangeRequest request)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.Approve(id, request, me);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Rejects a request with a reason. The record stays as it is.</summary>
    [HttpPut("{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectEmployeeDetailChange)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectEmployeeDetailChange([FromRoute] Guid id, [FromBody] DecideDetailChangeRequest request)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.Reject(id, request, me);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
