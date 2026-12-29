using APP.IRepository;
using APP.Services.Authorization;
using APP.Services.Background;
using APP.Services.Employees;
using APP.Services.Leave;
using APP.Services.StaffLoans;
using APP.Utils;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Leavers;
using DOMAIN.Entities.Notifications;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using SHARED.Services.Identity;

namespace APP.Repository;

/// <summary>People leaving: notice, what each department signs off, and closing the record and sign-in after the last day.</summary>
public class LeaverRepository(ApplicationDbContext context, IBackgroundWorkerService backgroundWorkerService, ICurrentUserService currentUser) : ILeaverRepository
{
    private static readonly string[] ExitInterviews = ["exit interview held", "exit interview"];
    private static bool NotApplicable(LeaverCase leaver, LeaverItem item) =>
        leaver.Reason == EmployeeInactiveStatus.Deceased && ExitInterviews.Contains(item.Name.Trim().ToLowerInvariant());

    private static readonly Error NotFound = Error.NotFound("Leaver.NotFound", "Leaver not found.");
    private static readonly Error Over = Error.Conflict("Leaver.Closed", "This is already completed or cancelled.");
    private static readonly Error Exists = Error.Conflict("Leaver.Exists", "This person already has an open leaver record.");

    public async Task<Result<Paginateable<IEnumerable<LeaverListDto>>>> GetLeavers(int page, int pageSize, string searchQuery, LeaverStatus? status)
    {
        var query = context.LeaverCases.IgnoreQueryFilters().AsNoTracking().Where(item => item.DeletedAt == null);
        if (status is { } wanted) query = query.Where(item => item.Status == wanted);
        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            var text = searchQuery.Trim().ToLower();
            query = query.Where(item => (item.Employee.FirstName + " " + item.Employee.LastName).ToLower().Contains(text) || item.Employee.StaffNumber.ToLower().Contains(text));
        }
        return await PaginationHelper.GetPaginatedResultAsync(
            query.OrderBy(item => item.Status).ThenByDescending(item => item.LastDay).ThenBy(item => item.Id).Select(item => new LeaverListDto
            {
                Id = item.Id, EmployeeName = item.Employee.FirstName + " " + item.Employee.LastName, StaffNumber = item.Employee.StaffNumber,
                Department = item.Employee.Department.Name, LastDay = item.LastDay, Status = item.Status, Items = item.Items.Count(line => item.Reason != EmployeeInactiveStatus.Deceased || !ExitInterviews.Contains(line.Name.Trim().ToLower())),
                Cleared = item.Items.Count(line => line.ClearedAt != null &&
                    (item.Reason != EmployeeInactiveStatus.Deceased || !ExitInterviews.Contains(line.Name.Trim().ToLower()))),
            }), page, pageSize, item => item);
    }

    public async Task<Result<LeaverDto>> GetLeaver(Guid id)
    {
        var item = await context.LeaverCases.IgnoreQueryFilters().AsNoTracking().AsSplitQuery().IgnoreAutoIncludes().Include(row => row.ClosedBy)
            .Include(row => row.Employee).ThenInclude(person => person.Department).Include(row => row.Employee).ThenInclude(person => person.Designation)
            .Include(row => row.Items).ThenInclude(line => line.Department).Include(row => row.Items).ThenInclude(line => line.ClearedBy)
            .FirstOrDefaultAsync(row => row.Id == id && row.DeletedAt == null);
        if (item is null) return NotFound;

        var keys = await CurrentPermissionSet.Load(context, currentUser.UserId);
        var mine = await MyDepartment();
        var manages = Manages(keys);
        return new LeaverDto
        {
            Id = item.Id, EmployeeId = item.EmployeeId, EmployeeName = $"{item.Employee.FirstName} {item.Employee.LastName}".Trim(), StaffNumber = item.Employee.StaffNumber,
            Department = item.Employee.Department?.Name, Designation = item.Employee.Designation?.Name, LastDay = item.LastDay, Status = item.Status,
            Items = item.Items.Count(line => !NotApplicable(item, line)), Cleared = item.Items.Count(line => line.ClearedAt is not null && !NotApplicable(item, line)),
            Checklist = item.Items.OrderBy(line => line.Order).Select(line => new LeaverItemDto
            {
                Id = line.Id, Name = line.Name, Department = line.Department?.Name, ClearedAt = line.ClearedAt, Note = line.Note,
                ClearedBy = line.ClearedBy is null ? null : $"{line.ClearedBy.FirstName} {line.ClearedBy.LastName}".Trim(), NotApplicable = NotApplicable(item, line), IsMine = !NotApplicable(item, line) && SignsOff(line, keys, mine),
            }).ToList(),
            Details = !manages ? null : new LeaverDetailsDto
            {
                Reason = item.Reason, NoticeDate = item.NoticeDate, Note = item.Note, LeaveLeft = item.LeaveLeft ?? await LeaveLeft(item.EmployeeId, item.LastDay),
                LoanLeft = keys.Contains(PermissionKeys.CanViewStaffLoans) && (await StaffLoanBook.StillOwed(context, [item.EmployeeId])).TryGetValue(item.EmployeeId, out var owed) ? owed : null,
                LeaveDaysToPay = item.LeaveDaysToPay, FinalPayNote = item.FinalPayNote, ClosedAt = item.ClosedAt, CancelReason = item.CancelReason,
                ClosedBy = item.ClosedBy is null ? null : $"{item.ClosedBy.FirstName} {item.ClosedBy.LastName}".Trim(),
            },
        };
    }

    public async Task<Result<LeaverOptionsDto>> GetOptions() => new LeaverOptionsDto
    {
        People = await PersonChoices.Others(context, currentUser.UserId), NoticeDays = (await ContractWatch.Rules(context)).NoticeDays,
    };

    public async Task<Result<Guid>> Start(StartLeaverRequest request)
    {
        var person = await context.Employees.FirstOrDefaultAsync(item => item.Id == request.EmployeeId);
        if (person is null) return Error.NotFound("Employee.NotFound", "Employee not found.");
        if (person.Status != EmployeeStatus.Active) return Error.Validation("Leaver.Employee", "Only somebody who works here now can leave.");
        if (Own(person) is { } own) return own;
        if (Problem(person, request.Reason, request.NoticeDate, request.LastDay, request.Note) is { } problem) return problem;
        if (await context.LeaverCases.AnyAsync(item => item.EmployeeId == person.Id && item.Status == LeaverStatus.Open)) return Exists;

        var leaver = new LeaverCase
        {
            Id = Guid.NewGuid(), EmployeeId = person.Id, Reason = request.Reason, NoticeDate = Day(request.NoticeDate), LastDay = Day(request.LastDay), Note = Clean(request.Note),
            Items = (await context.LeaverChecklist.OrderBy(item => item.Order).ToListAsync())
                .Select(item => new LeaverItem { Id = Guid.NewGuid(), Order = item.Order, Name = item.Name, DepartmentId = item.DepartmentId }).ToList(),
        };
        context.LeaverCases.Add(leaver);
        var saved = await Save();
        if (saved.IsFailure) return saved.Error;

        var departments = leaver.Items.Where(item => item.DepartmentId is not null && !NotApplicable(leaver, item)).Select(item => item.DepartmentId).Distinct().ToList();
        var people = await PermissionHolders.Query(context, [PermissionKeys.CanClearLeaverItem]).Where(user => departments.Contains(user.DepartmentId)).ToListAsync();
        if (people.Count > 0)
            backgroundWorkerService.EnqueueNotification($"{person.FirstName} {person.LastName} leaves on {leaver.LastDay:dd MMM yyyy}. Sign off what your department must get back.",
                NotificationType.Leaver, users: people, relatedEntityType: nameof(LeaverCase), relatedEntityId: leaver.Id, relatedEntityStatus: leaver.Status.ToString());
        return leaver.Id;
    }

    public async Task<Result> Update(Guid id, UpdateLeaverRequest request)
    {
        var leaver = await Find(id);
        if (leaver is null) return NotFound;
        if (leaver.Status != LeaverStatus.Open) return Over;
        if (Own(leaver.Employee) is { } own) return own;
        if (Problem(leaver.Employee, request.Reason, request.NoticeDate, request.LastDay, request.Note) is { } problem) return problem;
        if (request.LeaveDaysToPay is < 0 or > 366 || request.LeaveDaysToPay is { } days && decimal.Round(days, 2) != days)
            return Error.Validation("Leaver.LeaveDays", "Enter the leave days to pay, up to 366 with two decimals.");
        if (request.FinalPayNote?.Trim().Length > 2000) return Error.Validation("Leaver.FinalPay", "Keep the final pay note under 2000 characters.");
        (leaver.Reason, leaver.NoticeDate, leaver.LastDay) = (request.Reason, Day(request.NoticeDate), Day(request.LastDay));
        (leaver.Note, leaver.LeaveDaysToPay, leaver.FinalPayNote) = (Clean(request.Note), request.LeaveDaysToPay, Clean(request.FinalPayNote));
        return await Save();
    }

    public async Task<Result> Clear(Guid id, Guid itemId, ClearLeaverItemRequest request)
    {
        var leaver = await Find(id);
        var item = leaver?.Items.FirstOrDefault(line => line.Id == itemId);
        if (item is null) return NotFound;
        if (leaver.Status != LeaverStatus.Open) return Over;
        if (Own(leaver.Employee) is { } own) return own;
        if (request.Note?.Trim().Length > 1000) return Error.Validation("Leaver.Note", "Keep the note under 1000 characters.");
        if (!SignsOff(item, await CurrentPermissionSet.Load(context, currentUser.UserId), await MyDepartment()))
            return Error.Forbidden("Leaver.OtherDepartment", "Another department signs this off.");
        if (NotApplicable(leaver, item)) return Error.Validation("Leaver.NotApplicable", "This checklist item does not require sign-off.");
        item.ClearedAt = request.Cleared ? DateTime.UtcNow : null;
        item.ClearedById = request.Cleared ? currentUser.UserId : null;
        item.Note = Clean(request.Note);
        return await Save();
    }

    public async Task<Result> Complete(Guid id)
    {
        var leaver = await Find(id);
        if (leaver is null) return NotFound;
        if (leaver.Status != LeaverStatus.Open) return Over;
        if (Own(leaver.Employee) is { } own) return own;
        if (leaver.Items.FirstOrDefault(item => item.ClearedAt is null && !NotApplicable(leaver, item)) is { } waiting)
            return Error.Validation("Leaver.Waiting", $"{waiting.Name} is not signed off yet.");
        if (leaver.LeaveDaysToPay is null) return Error.Validation("Leaver.LeaveDays", "Enter how many unused leave days are paid, or 0.");

        var left = await LeaveLeft(leaver.EmployeeId, leaver.LastDay);
        if (EmploymentStatus.Apply(leaver.Employee, new UpdateEmployeeStatus
            {
                Status = EmployeeStatus.Inactive, InactiveStatus = leaver.Reason, ExitDate = leaver.LastDay,
            }, DateTime.UtcNow) is { } invalid) return invalid;
        await SignInClosure.Close(context, leaver.Employee);
        await JobHistory.Record(context, leaver.Employee, DateTime.UtcNow);
        leaver.LeaveLeft = left;
        return await End(leaver, LeaverStatus.Completed);
    }

    public async Task<Result> Cancel(Guid id, CancelLeaverRequest request)
    {
        var leaver = await Find(id);
        if (leaver is null) return NotFound;
        if (leaver.Status != LeaverStatus.Open) return Over;
        if (Own(leaver.Employee) is { } own) return own;
        var reason = request.Reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > 1000) return Error.Validation("Leaver.Reason", "Say why in up to 1000 characters.");
        leaver.CancelReason = reason;
        return await End(leaver, LeaverStatus.Cancelled);
    }

    public async Task<Result<LeaverChecklistDto>> GetChecklist() => new LeaverChecklistDto
    {
        Items = await context.LeaverChecklist.AsNoTracking().OrderBy(item => item.Order).Select(item => new LeaverChecklistItemDto
        {
            Name = item.Name, DepartmentId = item.DepartmentId, Department = item.Department == null ? null : item.Department.Name,
        }).ToListAsync(),
        Departments = await context.Departments.AsNoTracking().OrderBy(item => item.Name).Select(item => new LeaverDepartmentDto { Id = item.Id, Name = item.Name }).ToListAsync(),
    };

    /// <summary>Replaces the list. People already leaving keep the list they started with.</summary>
    public async Task<Result> SaveChecklist(SaveLeaverChecklistRequest request)
    {
        var items = request.Items ?? [];
        if (items.Count > 50) return Error.Validation("LeaverChecklist.TooMany", "Keep the checklist to 50 lines.");
        if (items.Any(item => string.IsNullOrWhiteSpace(item.Name) || item.Name.Trim().Length > 200))
            return Error.Validation("LeaverChecklist.Name", "Name every line in up to 200 characters.");
        if (items.GroupBy(item => (item.Name.Trim().ToLower(), item.DepartmentId)).Any(group => group.Count() > 1))
            return Error.Validation("LeaverChecklist.Duplicate", "The same line is in the list twice.");
        var departments = items.Where(item => item.DepartmentId is not null).Select(item => item.DepartmentId!.Value).Distinct().ToList();
        if (await context.Departments.CountAsync(item => departments.Contains(item.Id)) != departments.Count)
            return Error.Validation("LeaverChecklist.Department", "One or more departments were not found.");

        context.LeaverChecklist.RemoveRange(await context.LeaverChecklist.ToListAsync());
        context.LeaverChecklist.AddRange(items.Select((item, index) => new LeaverChecklistItem
        {
            Id = Guid.NewGuid(), Order = index, Name = item.Name.Trim(), DepartmentId = item.DepartmentId,
        }));
        await context.SaveChangesAsync();
        return Result.Success();
    }

    private Task<LeaverCase> Find(Guid id) =>
        context.LeaverCases.Include(item => item.Items).Include(item => item.Employee).FirstOrDefaultAsync(item => item.Id == id);

    private Error Own(Employee person) => person.UserId is { } account && currentUser.UserId is { } me ? AccessGuard.Self(me, account, "manage leaving") : null;

    private static bool Manages(IReadOnlySet<string> keys) =>
        keys.Contains(PermissionKeys.CanCreateLeaver) || keys.Contains(PermissionKeys.CanEditLeaver) || keys.Contains(PermissionKeys.CanCompleteLeaver);

    /// <summary>A department signs off its own lines. People who edit leavers sign off HR's lines and can stand in for a department.</summary>
    private static bool SignsOff(LeaverItem item, IReadOnlySet<string> keys, Guid? department) =>
        keys.Contains(PermissionKeys.CanClearLeaverItem)
        && (keys.Contains(PermissionKeys.CanEditLeaver) || item.DepartmentId is { } owner && owner == department);

    private async Task<Guid?> MyDepartment() =>
        await context.Users.Where(user => user.Id == currentUser.UserId).Select(user => user.DepartmentId).FirstOrDefaultAsync();

    private async Task<decimal> LeaveLeft(Guid employeeId, DateTime lastDay)
    {
        var policy = await LeavePolicy.Load(context);
        return (await LeaveBook.Totals(context, policy, [employeeId], LeaveYear.Of(lastDay, policy.StartMonth))).GetValueOrDefault(employeeId, LeaveTotals.None).Balance;
    }

    private static Error Problem(Employee person, EmployeeInactiveStatus reason, DateTime notice, DateTime last, string note)
    {
        if (!Enum.IsDefined(reason)) return Error.Validation("Leaver.Why", "Choose why the person is leaving.");
        if (notice.Date > DateTime.UtcNow.Date) return Error.Validation("Leaver.Notice", "The notice cannot be given in the future.");
        if (last.Date < notice.Date) return Error.Validation("Leaver.LastDay", "The last day must be on or after the day notice was given.");
        if (last.Date < person.DateEmployed.Date) return Error.Validation("Leaver.LastDay", "The last day cannot be before the person was employed.");
        return note?.Trim().Length > 2000 ? Error.Validation("Leaver.Note", "Keep the note under 2000 characters.") : null;
    }

    private async Task<Result> End(LeaverCase leaver, LeaverStatus status)
    {
        leaver.Status = status;
        leaver.ClosedAt = DateTime.UtcNow;
        leaver.ClosedById = currentUser.UserId;
        return await Save();
    }

    private async Task<Result> Save()
    {
        try
        {
            await context.SaveChangesAsync();
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException) { return Over; }
        catch (DbUpdateException error) when (error.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation }) { return Exists; }
    }

    private static string Clean(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    private static DateTime Day(DateTime value) => DateTime.SpecifyKind(value.Date, DateTimeKind.Utc);
}
