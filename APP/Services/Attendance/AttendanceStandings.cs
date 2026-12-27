using DOMAIN.Entities.Employees;
using DOMAIN.Entities.LeaveRequests;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Attendance;

public enum Standing
{
    Present,
    /// <summary>Rostered, the shift is over, attendance was uploaded, and there is no record and no approved reason.</summary>
    Absent,
    /// <summary>One or two days off that were approved.</summary>
    Permission,
    Leave, UnpaidLeave, Sick, Maternity, OfficialDuty, Suspended,
    /// <summary>No record and nothing to say why: no shift planned, a holiday, a shift still running, or no upload yet.</summary>
    NotRecorded,
}

/// <summary>The part of the day a shift belongs to in the department summary, by when it starts.</summary>
public enum ShiftPart { None, EarlyMorning, Morning, Afternoon, Night }

/// <summary>Where one person was on one day. Everybody has exactly one, so the counts of a department add up to its staff.</summary>
public sealed record PersonStanding(Guid EmployeeId, string Department, bool Casual, Standing Standing, ShiftPart Part);

public static class AttendanceStandings
{
    public static async Task<List<PersonStanding>> On(ApplicationDbContext context, DateTime date, DateTime now, Guid? departmentId = null)
    {
        var day = DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);
        var next = day.AddDays(1);
        var people = await context.Employees.AsNoTracking().IgnoreAutoIncludes()
            .Where(employee => (departmentId == null || employee.DepartmentId == departmentId)
                && (employee.Status != EmployeeStatus.Inactive || employee.ExitDate >= day))
            .Select(employee => new
            {
                employee.Id, employee.Type, Department = employee.Department == null ? null : employee.Department.Name,
                employee.ActiveStatus, employee.SuspensionStartDate, employee.SuspensionEndDate,
            }).ToListAsync();
        var requests = (await context.LeaveRequests.AsNoTracking().IgnoreAutoIncludes()
                .Where(request => request.LeaveStatus == LeaveStatus.Approved && request.RequestCategory != RequestCategory.ExitPassRequest
                    && request.StartDate < next && request.EndDate >= day)
                .Select(request => new
                {
                    request.EmployeeId, request.RequestCategory, Type = request.LeaveType == null ? null : request.LeaveType.Name,
                    Unpaid = request.LeaveType != null && !request.LeaveType.IsPaid,
                }).ToListAsync())
            .ToLookup(request => request.EmployeeId, request => Of(request.RequestCategory, request.Type, request.Unpaid));
        var lines = (await AttendanceBook.Load(context, day, day, now, departmentId)).Days.ToLookup(line => line.EmployeeId);

        return people.Select(person =>
        {
            var worked = lines[person.Id].FirstOrDefault(line => line.ClockIn is not null || line.ClockOut is not null);
            var standing = worked is not null ? Standing.Present
                : requests[person.Id].Any() ? requests[person.Id].First()
                : person.ActiveStatus == EmployeeActiveStatus.Suspension && person.SuspensionStartDate?.Date <= day
                    && (person.SuspensionEndDate is null || person.SuspensionEndDate.Value.Date >= day) ? Standing.Suspended
                : lines[person.Id].Any(line => line.Status == DOMAIN.Entities.AttendanceRecords.AttendanceDayStatus.Absent) ? Standing.Absent
                : Standing.NotRecorded;
            return new PersonStanding(person.Id, person.Department ?? "Unassigned", person.Type == EmployeeType.Casual, standing, Part(worked?.PlannedStart));
        }).ToList();
    }

    /// <summary>Sick and maternity leave are told apart by the name of the leave type, because types are set up by each company.</summary>
    private static Standing Of(RequestCategory category, string type, bool unpaid)
    {
        bool Named(string word) => type?.Contains(word, StringComparison.OrdinalIgnoreCase) == true;
        return category == RequestCategory.OfficialDuty ? Standing.OfficialDuty
            : Named("sick") ? Standing.Sick
            : Named("maternity") ? Standing.Maternity
            : category == RequestCategory.AbsenceRequest ? Standing.Permission
            : unpaid ? Standing.UnpaidLeave : Standing.Leave;
    }

    public static ShiftPart Part(DateTime? start) => start?.Hour switch
    {
        null => ShiftPart.None,
        >= 5 and < 7 => ShiftPart.EarlyMorning,
        >= 7 and < 11 => ShiftPart.Morning,
        >= 11 and < 17 => ShiftPart.Afternoon,
        _ => ShiftPart.Night,
    };
}
