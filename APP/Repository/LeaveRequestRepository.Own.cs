using APP.Services.Leave;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.LeaveBalances;
using DOMAIN.Entities.LeaveRequests;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>Leave people ask for themselves. The employee is always the one linked to the signed-in account.</summary>
public partial class LeaveRequestRepository
{
    private static readonly Error NoEmployee = Error.Validation("MyLeave.NoEmployee", "Your account is not linked to an employee record. Ask HR to link it.");

    public async Task<Result<List<OwnLeaveTypeDto>>> GetOwnLeaveTypes(Guid userId)
    {
        var me = await Me(userId);
        if (me is null) return new List<OwnLeaveTypeDto>();
        return await context.LeaveTypes.AsNoTracking()
            .Where(type => type.IsActive && (type.Designations.Count == 0 || type.Designations.Any(item => item.Id == me.DesignationId)))
            .OrderBy(type => type.Name).Select(type => new OwnLeaveTypeDto { Id = type.Id, Name = type.Name }).ToListAsync();
    }

    /// <summary>The same checks and approvals as a request HR enters. One or two days count as an absence, as they do there.</summary>
    public async Task<Result<Guid>> RequestOwnLeave(RequestOwnLeaveRequest request, Guid userId)
    {
        var me = await Me(userId);
        if (me is null) return NoEmployee;
        var (start, end) = (Day(request.StartDate), Day(request.EndDate));
        if (start > end) return Error.Validation("Request.InvalidDates", "Start date must be before end date.");
        if ((end - start).TotalDays > 366) return Error.Validation("Request.InvalidDates", "Ask for at most one year at a time.");
        var length = (await LeaveCalendar.Load(context)).Length(start, end);
        if (length == 0) return Error.Validation("MyLeave.NoWorkingDays", "There are no working days between these dates.");
        return await CreateLeaveOrAbsenceRequest(new CreateLeaveRequest
        {
            EmployeeId = me.Id, LeaveTypeId = request.LeaveTypeId, StartDate = start, EndDate = end,
            RequestCategory = length > 2 ? RequestCategory.LeaveRequest : RequestCategory.AbsenceRequest,
            ContactPerson = request.ContactPerson?.Trim(), ContactPersonNumber = request.ContactPersonNumber?.Trim(), Justification = request.Justification?.Trim(),
        });
    }

    /// <summary>Takes back the person's own request while nobody has finished deciding it. Approved leave is cancelled by HR.</summary>
    public async Task<Result> CancelOwnLeave(Guid id, Guid userId)
    {
        var me = await Me(userId);
        var missing = Error.NotFound("LeaveRequest.NotFound", "Leave request not found.");
        if (me is null) return missing;
        return await Locked(me.Id, async () =>
        {
            var leave = await context.LeaveRequests.Include(item => item.Approvals).FirstOrDefaultAsync(item => item.Id == id && item.EmployeeId == me.Id);
            if (leave is null) return missing;
            if (!Waiting(leave))
                return Error.Conflict("MyLeave.Decided", "Only a request that is still waiting can be taken back. Ask HR about approved leave.");
            return await TakeBack(leave, "Taken back by the employee");
        });
    }

    private Task<Employee> Me(Guid userId) =>
        context.Employees.AsNoTracking().IgnoreAutoIncludes().FirstOrDefaultAsync(item => item.UserId == userId && item.Status == EmployeeStatus.Active);

    private static DateTime Day(DateTime value) => DateTime.SpecifyKind(value.Date, DateTimeKind.Utc);
}
