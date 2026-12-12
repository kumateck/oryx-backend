using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.ShiftAssignments;
using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.ShiftSchedules;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[ApiController]
[Route("api/v{version:apiVersion}/shift-schedules")]
[Authorize]
public class ShiftScheduleController(IShiftScheduleRepository repository) : ControllerBase
{
    /// <summary>
    /// Creates a new shift schedule.
    /// </summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanCreateShiftSchedule)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateShiftSchedule([FromBody] CreateShiftScheduleRequest request)
    {
        var result = await repository.CreateShiftSchedule(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Assigns employees to a shift on every day it runs. The response lists anyone skipped and why.
    /// </summary>
    [HttpPost("assign")]
    [Authorize(PermissionKeys.CanCreateShiftSchedule)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ShiftRosterResultDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> AssignShiftToEmployee([FromBody] AssignShiftRequest request)
    {
        var result = await repository.AssignEmployeesToShift(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Puts crews on a schedule, each following a rotating pattern. The response lists anyone skipped and why.
    /// </summary>
    [HttpPost("{id:guid}/roster-crews")]
    [Authorize(PermissionKeys.CanCreateShiftSchedule)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ShiftRosterResultDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> RosterCrews([FromRoute] Guid id, [FromBody] RosterCrewsRequest request)
    {
        var result = await repository.RosterCrews(id, request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Returns whether the roster is a draft, submitted or published, what needs correcting, and its history.
    /// </summary>
    [HttpGet("{id:guid}/roster")]
    [Authorize(PermissionKeys.CanViewShiftSchedule)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ShiftRosterStateDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetRoster([FromRoute] Guid id)
    {
        var result = await repository.GetRoster(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Sends a draft roster for approval, or publishes it when the roster rules ask for no approval.
    /// </summary>
    [HttpPost("{id:guid}/roster/submit")]
    [Authorize(PermissionKeys.CanSubmitShiftRoster)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> SubmitRoster([FromRoute] Guid id, [FromBody] RosterDecisionRequest request)
    {
        var result = await repository.SubmitRoster(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Takes a submitted roster back to draft so it can be changed.
    /// </summary>
    [HttpPost("{id:guid}/roster/withdraw")]
    [Authorize(PermissionKeys.CanSubmitShiftRoster)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> WithdrawRoster([FromRoute] Guid id)
    {
        var result = await repository.WithdrawRoster(id);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Approves a submitted roster and publishes it to staff. Refused for anyone who helped prepare it.
    /// </summary>
    [HttpPost("{id:guid}/roster/approve")]
    [Authorize(PermissionKeys.CanApproveShiftRoster)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> ApproveRoster([FromRoute] Guid id, [FromBody] RosterDecisionRequest request)
    {
        var result = await repository.ApproveRoster(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Returns a submitted roster to its planner with a reason.
    /// </summary>
    [HttpPost("{id:guid}/roster/return")]
    [Authorize(PermissionKeys.CanApproveShiftRoster)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> ReturnRoster([FromRoute] Guid id, [FromBody] RosterDecisionRequest request)
    {
        var result = await repository.ReturnRoster(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Swap an employee shift assignment with another employee
    /// </summary>
    [HttpPost("swap")]
    [Authorize(PermissionKeys.CanEditShiftSchedule)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> SwapShift([FromBody] SwapShiftRequest request)
    {
        var result = await repository.SwapShift(request);
        return result.IsSuccess ? TypedResults.Ok() : result.ToProblemDetails();
    }

    /// <summary>
    /// Returns a paginated list of shift schedules based on a search criteria.
    /// </summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewShiftSchedule)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<ShiftScheduleDto>>))]
    public async Task<IResult> GetShiftSchedules([FromQuery] ScheduleStatus? status, [FromQuery] ScheduleFrequency? frequency, [FromQuery] int page = 1, [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null)
    {
        var result = await repository.GetShiftSchedules(page, pageSize, searchQuery, status, frequency);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Returns a shift schedule by its ID.
    /// </summary>
    [HttpGet("{id:guid}")]
    [Authorize(PermissionKeys.CanViewShiftSchedule)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ShiftScheduleDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetShiftSchedule([FromRoute] Guid id)
    {
        var result = await repository.GetShiftSchedule(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Returns a shift schedule by its department ID.
    /// </summary>
    [HttpGet("department/{id:guid}")]
    [Authorize(PermissionKeys.CanViewShiftSchedule)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<ShiftScheduleDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetShiftScheduleByDepartment([FromRoute] Guid id)
    {
        var result = await repository.GetShiftScheduleByDepartment(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }


    /// <summary>
    /// Returns the schedule for a specified date range
    /// </summary>
    [HttpGet("{scheduleId:guid}/view")]
    [Authorize(PermissionKeys.CanViewShiftSchedule)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IEnumerable<ShiftAssignmentDto>))]
    public async Task<IResult> GetShiftScheduleRangeView([FromRoute] Guid scheduleId, [FromQuery] DateTime startDate,
       [FromQuery] DateTime endDate)
    {
        var result = await repository.GetShiftScheduleRangeView(scheduleId, startDate, endDate);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Returns the schedule for a specified date
    /// </summary>
    [HttpGet("{scheduleId:guid}/day")]
    [Authorize(PermissionKeys.CanViewShiftSchedule)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IEnumerable<ShiftAssignmentDto>))]
    public async Task<IResult> GetShiftScheduleDayView([FromRoute] Guid scheduleId, [FromQuery] DateTime date)
    {
        var result = await repository.GetShiftScheduleDayView(scheduleId, date);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates the details of an existing shift schedule.
    /// </summary>
    [HttpPut("{id:guid}")]
    [Authorize(PermissionKeys.CanEditShiftSchedule)]
    [ProducesResponseType(StatusCodes.Status204NoContent, Type = typeof(ShiftScheduleDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateShiftSchedule([FromRoute] Guid id, [FromBody] CreateShiftScheduleRequest request)
    {
        var result = await repository.UpdateShiftSchedule(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Adds people to a shift, or takes them off it, for one day or a range of days.
    /// </summary>
    [HttpPut("{id:guid}/update-schedule")]
    [Authorize(PermissionKeys.CanEditShiftSchedule)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ShiftRosterResultDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateAssignments([FromRoute] Guid id, [FromBody] UpdateShiftAssignment request)
    {
        var result = await repository.UpdateShiftAssignment(id, request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Deletes a specific shift schedule by its ID.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [Authorize(PermissionKeys.CanDeleteShiftSchedule)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> DeleteShiftSchedule([FromRoute] Guid id, [FromQuery] string reason = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.DeleteShiftSchedule(id, Guid.Parse(userId), reason);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Imports shift assignments from an Excel file. The response lists every skipped row and why.
    /// </summary>
    /// <param name="file">The Excel file containing the shift assignments.</param>
    /// <param name="departmentId">The department the shift assignment is for</param>
    /// <param name="shiftId">The shift schedule</param>
    /// <param name="reason">Why the roster changes. Required once it is published.</param>
    [HttpPost("assign/import")]
    [Authorize(PermissionKeys.CanSubmitShiftScheduleReportUpload)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ShiftRosterResultDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> ImportShiftAssignmentsFromExcel(IFormFile file, [FromQuery] Guid departmentId,
        [FromQuery] Guid shiftId, [FromQuery] string reason = null)
    {
        var result = await repository.ImportShiftAssignmentsFromExcel(file, departmentId, shiftId, reason);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }
}