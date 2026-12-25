using System.Linq.Expressions;
using APP.Services.Attendance;
using APP.Services.Authorization;
using APP.Services.Employees;
using APP.Utils;
using DOMAIN.Entities.AttendanceRecords;
using DOMAIN.Entities.Employees;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class AttendanceRepository
{
    private const int LongestAllowance = 240;

    public async Task<Result<AttendanceSettingsDto>> GetAttendanceSettings()
    {
        var settings = await AttendanceBook.Rules(context);
        return new AttendanceSettingsDto
        {
            LateAfterMinutes = settings.LateAfterMinutes, EarlyBeforeMinutes = settings.EarlyBeforeMinutes, OutsideShiftMinutes = settings.OutsideShiftMinutes,
        };
    }

    public async Task<Result> UpdateAttendanceSettings(AttendanceSettingsDto request, Guid actorId)
    {
        if (request.LateAfterMinutes is < 0 or > LongestAllowance || request.EarlyBeforeMinutes is < 0 or > LongestAllowance)
            return Error.Validation("AttendanceSettings.Allowance", $"Enter 0 to {LongestAllowance} minutes.");
        if (request.OutsideShiftMinutes is < 1 or > LongestAllowance)
            return Error.Validation("AttendanceSettings.OutsideShift", $"Work outside a shift can be listed from 1 to {LongestAllowance} minutes.");

        await using var transaction = context.Database.IsRelational() ? await context.Database.BeginTransactionAsync() : null;
        await LockAttendance();
        if (!(await CurrentPermissionSet.Load(context, actorId)).Contains(PermissionKeys.CanManageAttendanceSettings))
            return Error.Forbidden("AttendanceSettings.Permission", "You do not have permission to change the attendance settings.");
        var settings = await AttendanceBook.Rules(context);
        if (settings.Id == Guid.Empty)
        {
            settings.Id = Guid.NewGuid();
            context.AttendanceSettings.Add(settings);
        }
        (settings.LateAfterMinutes, settings.EarlyBeforeMinutes, settings.OutsideShiftMinutes) =
            (request.LateAfterMinutes, request.EarlyBeforeMinutes, request.OutsideShiftMinutes);
        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        return Result.Success();
    }

    public async Task<Result<List<AttendanceCorrectionDto>>> GetAttendanceCorrections(AttendanceReportFilter filter)
    {
        if (filter.StartDate is not { } start || filter.EndDate is not { } end)
            return Error.Validation("Attendance.Period", "Choose a start date and an end date.");
        var from = DateTime.SpecifyKind(start.Date, DateTimeKind.Utc);
        var to = DateTime.SpecifyKind(end.Date.AddDays(1), DateTimeKind.Utc);
        if (to <= from) return Error.Validation("Attendance.Period", "The end date must be on or after the start date.");
        if ((to - from).TotalDays > LongestListDays)
            return Error.Validation("Attendance.Period", $"Choose a period of {LongestListDays} days or fewer.");
        return await context.AttendanceCorrections.AsNoTracking().IgnoreAutoIncludes()
            .Where(item => item.TimeStamp >= from && item.TimeStamp < to
                && (filter.DepartmentId == null || item.Employee.DepartmentId == filter.DepartmentId))
            .OrderByDescending(item => item.TimeStamp).ThenBy(item => item.Employee.StaffNumber).Select(AsCorrection).ToListAsync();
    }

    /// <summary>Active staff to choose from, without the person asking.</summary>
    public async Task<Result<List<PersonChoiceDto>>> GetAttendanceCorrectionPeople(Guid actorId) => await PersonChoices.Others(context, actorId);

    /// <summary>Adds a clock-in or clock-out the attendance system missed. The uploaded records are not changed.</summary>
    public async Task<Result<Guid>> CreateAttendanceCorrection(CreateAttendanceCorrectionRequest request, Guid actorId)
    {
        var reason = request.Reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > AttendanceCorrection.LongestReason)
            return Error.Validation("AttendanceCorrection.Reason", $"Say why in up to {AttendanceCorrection.LongestReason} characters.");
        if (!Enum.IsDefined(request.WorkState)) return Error.Validation("AttendanceCorrection.State", "Choose clock-in or clock-out.");
        // The site's wall clock to the minute, whatever offset the client sent it with.
        var time = new DateTime(request.TimeStamp.Year, request.TimeStamp.Month, request.TimeStamp.Day, request.TimeStamp.Hour, request.TimeStamp.Minute, 0, DateTimeKind.Utc);
        if (time > DateTime.UtcNow) return Error.Validation("AttendanceCorrection.Time", "The time cannot be in the future.");

        await using var transaction = context.Database.IsRelational() ? await context.Database.BeginTransactionAsync() : null;
        await LockAttendance();
        if (!(await CurrentPermissionSet.Load(context, actorId)).Contains(PermissionKeys.CanCreateAttendanceCorrection))
            return Error.Forbidden("AttendanceCorrection.Permission", "You do not have permission to correct attendance.");
        var person = await context.Employees.AsNoTracking().IgnoreAutoIncludes().Where(employee => employee.Id == request.EmployeeId)
            .Select(employee => new { employee.StaffNumber, employee.UserId, employee.DateEmployed, employee.ExitDate, employee.Status }).FirstOrDefaultAsync();
        if (person is null) return Error.NotFound("Employee.NotFound", "Employee not found.");
        if (person.UserId == actorId) return OwnAttendance;
        // The last night shift can end the morning after somebody's last day.
        if (time.Date < person.DateEmployed.Date
            || person.Status == EmployeeStatus.Inactive && person.ExitDate is { } exit && time.Date > exit.Date.AddDays(1))
            return Error.Validation("AttendanceCorrection.Employed", "This person did not work here on that day.");

        var (from, to) = (time - AttendanceRules.Repeat, time + AttendanceRules.Repeat);
        var number = person.StaffNumber?.Trim();
        if (!string.IsNullOrEmpty(number) && await context.AttendanceRecords.AnyAsync(record => record.EmployeeId == person.StaffNumber
                && record.WorkState == request.WorkState && record.TimeStamp >= from && record.TimeStamp <= to)
            || await context.AttendanceCorrections.AnyAsync(item => item.EmployeeId == request.EmployeeId && item.WithdrawnAt == null
                && item.WorkState == request.WorkState && item.TimeStamp >= from && item.TimeStamp <= to))
            return Error.Conflict("AttendanceCorrection.Exists", "There is already a record like this within five minutes of that time.");

        var correction = new AttendanceCorrection { Id = Guid.NewGuid(), EmployeeId = request.EmployeeId, TimeStamp = time, WorkState = request.WorkState, Reason = reason };
        context.AttendanceCorrections.Add(correction);
        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        return correction.Id;
    }

    /// <summary>Stops a correction from counting. The line stays, with who withdrew it and why.</summary>
    public async Task<Result> WithdrawAttendanceCorrection(Guid id, WithdrawAttendanceCorrectionRequest request, Guid actorId)
    {
        var reason = request.Reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > AttendanceCorrection.LongestReason)
            return Error.Validation("AttendanceCorrection.Reason", $"Say why in up to {AttendanceCorrection.LongestReason} characters.");

        await using var transaction = context.Database.IsRelational() ? await context.Database.BeginTransactionAsync() : null;
        await LockAttendance();
        if (!(await CurrentPermissionSet.Load(context, actorId)).Contains(PermissionKeys.CanWithdrawAttendanceCorrection))
            return Error.Forbidden("AttendanceCorrection.Permission", "You do not have permission to withdraw attendance corrections.");
        var correction = await context.AttendanceCorrections.IgnoreAutoIncludes().FirstOrDefaultAsync(item => item.Id == id);
        if (correction is null) return Error.NotFound("AttendanceCorrection.NotFound", "Correction not found.");
        if (correction.WithdrawnAt is not null) return Error.Conflict("AttendanceCorrection.Withdrawn", "This correction was already withdrawn.");
        if (await context.Employees.AnyAsync(employee => employee.Id == correction.EmployeeId && employee.UserId == actorId)) return OwnAttendance;

        (correction.WithdrawnAt, correction.WithdrawnById, correction.WithdrawnReason) = (DateTime.UtcNow, actorId, reason);
        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        return Result.Success();
    }

    private static readonly Error OwnAttendance = Error.Validation("AttendanceCorrection.Own", "Somebody else must correct your own attendance.");

    /// <summary>Uploads and corrections take turns, so the same clock-in is never saved twice.</summary>
    private async Task LockAttendance()
    {
        if (context.Database.IsNpgsql())
            await context.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtextextended('attendance-upload', 0))");
    }

    private static readonly Expression<Func<AttendanceCorrection, AttendanceCorrectionDto>> AsCorrection = item => new AttendanceCorrectionDto
    {
        Id = item.Id, EmployeeId = item.EmployeeId, StaffNumber = item.Employee.StaffNumber,
        StaffName = item.Employee.FirstName + " " + item.Employee.LastName,
        Department = item.Employee.Department == null ? null : item.Employee.Department.Name,
        TimeStamp = item.TimeStamp, WorkState = item.WorkState, Reason = item.Reason, EnteredAt = item.CreatedAt,
        EnteredBy = item.CreatedBy == null ? null : item.CreatedBy.FirstName + " " + item.CreatedBy.LastName,
        WithdrawnAt = item.WithdrawnAt, WithdrawnReason = item.WithdrawnReason,
        WithdrawnBy = item.WithdrawnBy == null ? null : item.WithdrawnBy.FirstName + " " + item.WithdrawnBy.LastName,
    };
}
