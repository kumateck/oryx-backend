using APP.Services.Shifts;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.ShiftAssignments;
using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.ShiftSchedules;
using DOMAIN.Entities.ShiftTypes;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using SHARED;
using SHARED.Requests;

namespace APP.Repository;

/// <summary>Changes to who works a schedule. Each one is checked by <see cref="ShiftRoster"/> before it is saved.</summary>
public partial class ShiftScheduleRepository
{
    private const int ReasonsShown = 10;

    public async Task<Result<ShiftRosterResultDto>> AssignEmployeesToShift(AssignShiftRequest request)
    {
        await using var transaction = await context.Database.BeginTransactionAsync();
        var opened = await OpenRoster(request.ShiftScheduleId, request.Reason);
        if (opened.IsFailure) return opened.Error;
        var schedule = opened.Value;

        var type = schedule.ShiftTypes.FirstOrDefault(item => item.Id == request.ShiftTypeId);
        if (type is null) return TypeNotInSchedule;
        var category = await context.ShiftCategories.FirstOrDefaultAsync(item => item.Id == request.ShiftCategoryId);
        if (category is null) return CategoryNotFound;

        var (from, to) = OpenPeriod(schedule);
        var employeeIds = request.EmployeeIds.Distinct().ToList();
        var roster = await ShiftRoster.Load(context, schedule.DepartmentId, employeeIds, from, to);
        var days = roster.WorkingDays(type, from, to);
        if (days.Count == 0) return NoWorkingDays;

        var result = new ShiftRosterResultDto { HolidaysOff = roster.HolidaysOff(type, from, to) };
        foreach (var id in employeeIds)
            Add(result, schedule, category.Id, id, roster.Plan(id, type, days));
        if (result.Assigned.Count == 0) return NobodyAssigned(result.Skipped);
        WarnAboutNights(result);

        await SaveRoster(transaction, schedule, request.Reason);
        return result;
    }

    public async Task<Result> SwapShift(SwapShiftRequest request)
    {
        if (request.EmployeeId == request.NewEmployeeId)
            return Error.Validation("Employee.Same", "Choose a different employee as the replacement.");
        if ((await RosterHistory.Rules(context)).Swaps == ShiftSwapRule.NotAllowed)
            return Error.Validation("ShiftSwap.NotAllowed", "The roster rules do not allow swaps.");

        await using var transaction = await context.Database.BeginTransactionAsync();
        var opened = await OpenRoster(request.ShiftScheduleId, request.Reason);
        if (opened.IsFailure) return opened.Error;
        var schedule = opened.Value;

        var day = ShiftRoster.Utc(request.ScheduleDate);
        if (day < Today) return PastShift;
        var assignment = await Rostered(schedule.Id, request.EmployeeId, request.ShiftCategoryId, request.ShiftTypeId, day);
        if (assignment is null)
            return Error.NotFound("ShiftAssignment.NotFound", "Shift assignment not found.");

        ShiftAssignment back = null;
        var backDay = day;
        if (request.Return is { } returned)
        {
            backDay = ShiftRoster.Utc(returned.ScheduleDate);
            if (backDay < Today) return PastShift;
            back = await Rostered(schedule.Id, request.NewEmployeeId, returned.ShiftCategoryId, returned.ShiftTypeId, backDay);
            if (back is null) return Error.NotFound("ShiftAssignment.ReturnNotFound", "The shift to take in exchange was not found. Refresh the roster and choose again.");
            if (backDay == day && back.ShiftTypeId == assignment.ShiftTypeId)
                return Error.Validation("ShiftAssignment.SameShift", "Both people already work this shift. Choose a different shift to exchange.");
        }

        // Both shifts are taken off first, so each person is checked on the roster as it will be.
        var roster = await ShiftRoster.Load(context, schedule.DepartmentId, [request.EmployeeId, request.NewEmployeeId],
            backDay < day ? backDay : day, backDay > day ? backDay : day, back is null ? [assignment.Id] : [assignment.Id, back.Id]);
        if (back is not null && roster.Plan(request.EmployeeId, back.ShiftType, [backDay]).Problem is { } own)
            return Error.Validation("Employee.NotAvailable", $"The first employee cannot take the shift in exchange. {own}");
        var plan = roster.Plan(request.NewEmployeeId, assignment.ShiftType, [day]);
        if (plan.Problem is not null)
            return Error.Validation("Employee.NotAvailable", $"The replacement cannot take this shift. {plan.Problem}");

        assignment.EmployeeId = request.NewEmployeeId;
        if (back is not null) back.EmployeeId = request.EmployeeId;
        await SaveRoster(transaction, schedule, request.Reason);
        return Result.Success();
    }

    private Task<ShiftAssignment> Rostered(Guid scheduleId, Guid employeeId, Guid categoryId, Guid shiftTypeId, DateTime day) => context.ShiftAssignments
        .Include(item => item.ShiftType)
        .FirstOrDefaultAsync(item => item.EmployeeId == employeeId && item.ShiftScheduleId == scheduleId && item.ShiftCategoryId == categoryId
            && item.ShiftTypeId == shiftTypeId && item.ScheduleDate >= day && item.ScheduleDate < day.AddDays(1));

    public async Task<Result<ShiftRosterResultDto>> UpdateShiftAssignment(Guid id, UpdateShiftAssignment request)
    {
        var adding = request.AddEmployeeIds.Distinct().ToList();
        var removing = request.RemoveEmployeeIds.Distinct().ToList();
        if (adding.Count == 0 && removing.Count == 0)
            return Error.Validation("ShiftAssignment.NothingToChange", "Choose who to add or remove.");

        await using var transaction = await context.Database.BeginTransactionAsync();
        var opened = await OpenRoster(id, request.Reason);
        if (opened.IsFailure) return opened.Error;
        var schedule = opened.Value;

        var from = ShiftRoster.Utc(request.ScheduleDate);
        var to = ShiftRoster.Utc(request.EndDate ?? request.ScheduleDate);
        if (from < Today) return PastShift;
        if (from > to || from < schedule.StartDate.Date || to > schedule.EndDate.Date)
            return Error.Validation("ShiftAssignment.InvalidDates", "Choose days inside the schedule's period.");

        var type = request.ShiftTypeId is { } typeId
            ? schedule.ShiftTypes.FirstOrDefault(item => item.Id == typeId)
            : schedule.ShiftTypes.Count == 1 ? schedule.ShiftTypes[0] : null;
        if (type is null) return TypeNotInSchedule;
        if (!await context.ShiftCategories.AnyAsync(item => item.Id == request.ShiftCategoryId)) return CategoryNotFound;

        var removed = await context.ShiftAssignments
            .Where(item => removing.Contains(item.EmployeeId)
                && item.ShiftScheduleId == schedule.Id
                && item.ShiftCategoryId == request.ShiftCategoryId
                && item.ShiftTypeId == type.Id
                && item.ScheduleDate >= from && item.ScheduleDate < to.AddDays(1))
            .ToListAsync();
        if (removing.Count > 0 && removed.Count == 0)
            return Error.NotFound("ShiftAssignment.NotFound", "Nobody chosen is on this shift on those days.");

        var result = new ShiftRosterResultDto { RemovedShifts = removed.Count };
        if (adding.Count > 0)
        {
            var roster = await ShiftRoster.Load(context, schedule.DepartmentId, adding, from, to, removed.Select(item => item.Id).ToList());
            var days = roster.WorkingDays(type, from, to);
            if (days.Count == 0) return NoWorkingDays;
            result.HolidaysOff = roster.HolidaysOff(type, from, to);
            foreach (var employeeId in adding)
                Add(result, schedule, request.ShiftCategoryId, employeeId, roster.Plan(employeeId, type, days));
            if (result.Assigned.Count == 0) return NobodyAssigned(result.Skipped);
            WarnAboutNights(result);
        }

        context.ShiftAssignments.RemoveRange(removed);
        await SaveRoster(transaction, schedule, request.Reason);
        return result;
    }

    public async Task<Result<ShiftRosterResultDto>> ImportShiftAssignmentsFromExcel(IFormFile file, Guid departmentId, Guid shiftId, string reason = null)
    {
        if (file is null || file.Length == 0) return UploadErrors.EmptyFile;

        using var stream = new MemoryStream();
        await file.CopyToAsync(stream);
        stream.Position = 0;
        ExcelPackage.License.SetNonCommercialPersonal("Oryx");
        using var package = new ExcelPackage(stream);

        var sheet = package.Workbook.Worksheets.FirstOrDefault();
        if (sheet is null) return UploadErrors.WorksheetNotFound;
        if (sheet.Dimension is null) return Error.Validation("Worksheet.Empty", "The uploaded worksheet is empty.");

        var headers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var column = 1; column <= sheet.Dimension.End.Column; column++)
        {
            var header = sheet.Cells[1, column].Text.Trim();
            if (header.Length > 0) headers[header] = column;
        }
        foreach (var header in (string[])["STAFF ID", "CATEGORY", "SHIFT TYPE"])
            if (!headers.ContainsKey(header)) return UploadErrors.MissingRequiredHeader(header);

        await using var transaction = await context.Database.BeginTransactionAsync();
        var opened = await OpenRoster(shiftId, reason);
        if (opened.IsFailure) return opened.Error;
        var schedule = opened.Value;
        if (schedule.DepartmentId != departmentId)
            return Error.Validation("ShiftSchedule.OtherDepartment", "The schedule belongs to another department.");

        var (from, to) = OpenPeriod(schedule);
        var staff = (await context.Employees.AsNoTracking().IgnoreAutoIncludes()
                .Where(item => item.DepartmentId == departmentId && item.StaffNumber != null)
                .Select(item => new { item.Id, item.StaffNumber }).ToListAsync())
            .ToLookup(item => item.StaffNumber.Trim(), item => item.Id, StringComparer.OrdinalIgnoreCase);
        var categories = (await context.ShiftCategories.AsNoTracking().Where(item => item.Name != null).ToListAsync())
            .ToLookup(item => item.Name.Trim(), item => item.Id, StringComparer.OrdinalIgnoreCase);
        var types = schedule.ShiftTypes.ToLookup(item => item.ShiftName.Trim(), StringComparer.OrdinalIgnoreCase);
        var roster = await ShiftRoster.Load(context, departmentId, staff.SelectMany(item => item).ToList(), from, to);

        var result = new ShiftRosterResultDto();
        var holidays = new SortedSet<DateTime>();
        for (var row = 2; row <= sheet.Dimension.End.Row; row++)
        {
            string Cell(string header) => sheet.Cells[row, headers[header]].Text.Trim();
            var (number, categoryName, typeName) = (Cell("STAFF ID"), Cell("CATEGORY"), Cell("SHIFT TYPE"));
            if (number.Length + categoryName.Length + typeName.Length == 0) continue;

            var (people, groups, shifts) = (staff[number].ToList(), categories[categoryName].ToList(), types[typeName].ToList());
            var unreadable = number.Length == 0 ? "STAFF ID is empty."
                : people.Count == 0 ? "No employee with this staff number in the department."
                : people.Count > 1 ? "More than one employee has this staff number."
                : groups.Count != 1 ? $"Shift category '{categoryName}' was not found."
                : shifts.Count != 1 ? $"Shift type '{typeName}' is not part of the schedule."
                : null;
            if (unreadable is not null)
            {
                result.Skipped.Add(new SkippedEmployeeDto { Row = row, StaffNumber = number, Reason = unreadable });
                continue;
            }

            var type = shifts[0];
            holidays.UnionWith(roster.HolidaysOff(type, from, to));
            Add(result, schedule, groups[0], people[0], roster.Plan(people[0], type, roster.WorkingDays(type, from, to)), row);
        }

        if (result.Assigned.Count == 0) return NobodyAssigned(result.Skipped);
        WarnAboutNights(result);
        result.HolidaysOff = holidays.ToList();

        await SaveRoster(transaction, schedule, reason);
        return result;
    }

    public async Task<Result> UpdateShiftSchedule(Guid id, CreateShiftScheduleRequest request)
    {
        await using var transaction = await context.Database.BeginTransactionAsync();
        var opened = await OpenSchedule(id);
        if (opened.IsFailure) return opened.Error;
        var schedule = opened.Value;
        if (schedule.StartDate.Date < Today)
            return Error.Validation("ShiftSchedule.NotModifiable", "Shift schedule is already running and cannot be modified.");

        var types = await context.ShiftTypes.Where(item => request.ShiftTypeIds.Contains(item.Id)).ToListAsync();
        if (types.Count != request.ShiftTypeIds.Distinct().Count())
            return Error.Validation("ShiftSchedule.InvalidShiftTypes", "One or more shift type IDs are invalid.");

        var start = ShiftRoster.Utc(request.StartDate);
        var moved = start != schedule.StartDate.Date || request.Frequency != schedule.Frequency;
        if (start != schedule.StartDate.Date && start <= Today) return StartTooEarly;
        if (request.DepartmentId != schedule.DepartmentId && !await context.Departments.AnyAsync(item => item.Id == request.DepartmentId))
            return Error.Validation("Department.NotFound", "Department not found.");

        // The people already on it were checked against this period, department and these shifts.
        var typesInUse = await context.ShiftAssignments.Where(item => item.ShiftScheduleId == id)
            .Select(item => item.ShiftTypeId).Distinct().ToListAsync();
        if (request.DepartmentId != schedule.DepartmentId && (await Planner()).Outside(request.DepartmentId) is { } outside) return outside;
        if (typesInUse.Count > 0 && (moved || request.DepartmentId != schedule.DepartmentId || typesInUse.Except(request.ShiftTypeIds).Any()))
            return Error.Validation("ShiftSchedule.HasAssignments",
                "People are already on this schedule, so its dates, department and their shifts are fixed. Take them off it, or create another schedule.");

        schedule.ShiftTypes.Clear();
        schedule.ShiftTypes.AddRange(types);
        mapper.Map(request, schedule);
        schedule.StartDate = start;
        schedule.EndDate = ComputeEndDate(start, request.Frequency);

        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        return Result.Success();
    }

    private static readonly Error ScheduleNotFound = Error.NotFound("ShiftSchedule.NotFound", "Shift schedule not found.");
    private static readonly Error CategoryNotFound = Error.NotFound("ShiftCategory.NotFound", "Shift category not found.");
    private static readonly Error TypeNotInSchedule = Error.Validation("ShiftType.NotInSchedule", "Choose a shift type that belongs to this schedule.");
    private static readonly Error PastShift = Error.Validation("ShiftAssignment.Past", "A shift that has passed cannot be changed.");
    private static readonly Error NoWorkingDays = Error.Validation("ShiftType.NoWorkingDays",
        "The shift does not run on any day in this period. Check its working days and the public holidays.");

    private static DateTime Today => ShiftRoster.Utc(DateTime.UtcNow);

    /// <summary>Reads the schedule inside the department's roster lock, so it cannot change until the write is saved.</summary>
    private async Task<ShiftSchedule> LockSchedule(Guid id)
    {
        var departmentId = await context.ShiftSchedules.Where(item => item.Id == id)
            .Select(item => (Guid?)item.DepartmentId).FirstOrDefaultAsync();
        if (departmentId is null) return null;
        await ShiftRoster.Lock(context, departmentId.Value);
        return await context.ShiftSchedules.AsSplitQuery().Include(item => item.ShiftTypes).FirstOrDefaultAsync(item => item.Id == id);
    }

    private static Error Closed(ShiftSchedule schedule) =>
        schedule.ScheduleStatus == ScheduleStatus.Cancelled || schedule.EndDate.Date < Today
            ? Error.Validation("ShiftSchedule.Closed", "The schedule has ended or was cancelled.")
            : null;

    /// <summary>The part of the schedule still to come; days that have passed are history.</summary>
    private static (DateTime From, DateTime To) OpenPeriod(ShiftSchedule schedule)
    {
        var start = ShiftRoster.Utc(schedule.StartDate);
        return (start < Today ? Today : start, ShiftRoster.Utc(schedule.EndDate));
    }

    private void Add(ShiftRosterResultDto result, ShiftSchedule schedule, Guid categoryId, Guid employeeId, ShiftPlan plan, int? row = null)
    {
        if (plan.Problem is not null)
        {
            result.Skipped.Add(new SkippedEmployeeDto
            {
                Row = row, EmployeeId = employeeId, StaffNumber = plan.Employee?.StaffNumber, Name = NameOf(plan.Employee), Reason = plan.Problem,
            });
            return;
        }

        context.ShiftAssignments.AddRange(plan.Shifts.Select(shift => new ShiftAssignment
        {
            Id = Guid.NewGuid(),
            EmployeeId = employeeId,
            ShiftScheduleId = schedule.Id,
            ShiftCategoryId = categoryId,
            ShiftTypeId = shift.Type.Id,
            ScheduleDate = shift.Day,
        }));
        result.Assigned.Add(new RosteredEmployeeDto
        {
            EmployeeId = employeeId, StaffNumber = plan.Employee.StaffNumber, Name = NameOf(plan.Employee), Days = plan.Shifts.Count, DaysAway = plan.DaysAway.Count,
            NightsInRow = NightsInRow(plan.Shifts),
        });
    }

    private static int NightsInRow(List<ShiftOn> shifts)
    {
        var nights = shifts.Where(shift => ShiftPatternRules.IsNight(shift.Type)).Select(shift => shift.Day).ToHashSet();
        return nights.Count == 0 ? 0 : ShiftPatternRules.LongestRun(ShiftRoster.Days(nights.Min(), nights.Max()).Select(nights.Contains));
    }

    private static string NameOf(Employee employee) => employee is null ? null : $"{employee.FirstName} {employee.LastName}".Trim();

    private static Error NobodyAssigned(List<SkippedEmployeeDto> skipped)
    {
        var reasons = skipped.Take(ReasonsShown).Select(item =>
            $"{(item.Row is null ? "" : $"Row {item.Row}, ")}{(string.IsNullOrEmpty(item.Name) ? item.StaffNumber : item.Name)}: {item.Reason}");
        var more = skipped.Count > ReasonsShown ? $" {skipped.Count - ReasonsShown} more were refused." : "";
        return Error.Validation("ShiftAssignment.NobodyAssigned", $"Nobody was assigned. {string.Join(" ", reasons)}{more}");
    }
}
