using APP.Services.Approvals;
using System.Linq.Expressions;
using APP.Extensions;
using APP.IRepository;
using APP.Services.Background;
using APP.Services.Shifts;
using APP.Utils;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.ShiftAssignments;
using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.ShiftSchedules;
using DOMAIN.Entities.ShiftSwaps;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using SHARED.Services.Identity;

namespace APP.Repository;

/// <summary>
/// What staff see and ask for themselves: their published shifts and swaps with colleagues. The person is always the one
/// signed in; a swap needs the colleague's agreement and then a supervisor who is neither of them.
/// </summary>
public partial class ShiftSwapRepository(ApplicationDbContext context, IBackgroundWorkerService backgroundWorkerService, ICurrentUserService currentUser)
    : IShiftSwapRepository
{
    private const int DaysShown = 92;
    private const int LongestText = 1000;

    public async Task<Result<MyShiftsDto>> GetMyShifts(DateTime? from, DateTime? to)
    {
        var first = ShiftRoster.Utc(from ?? DateTime.UtcNow);
        var last = ShiftRoster.Utc(to ?? first.AddDays(DaysShown));
        if (first > last || (last - first).TotalDays > DaysShown)
            return Error.Validation("MyShifts.Dates", $"Choose a period of up to {DaysShown} days.");

        var rules = await RosterHistory.Rules(context);
        var me = await Me();
        if (me is null) return new MyShiftsDto { Swaps = rules.Swaps };
        var pending = (await Open().Where(item => item.RequesterId == me.Id || item.ColleagueId == me.Id)
                .Select(item => new { item.ShiftAssignmentId, item.ReturnAssignmentId }).ToListAsync())
            .SelectMany(item => new[] { item.ShiftAssignmentId, item.ReturnAssignmentId }).ToHashSet();
        var shifts = await Published().Where(item => item.EmployeeId == me.Id && item.ScheduleDate >= first && item.ScheduleDate < last.AddDays(1))
            .OrderBy(item => item.ScheduleDate).ThenBy(item => item.ShiftType.StartTime).Select(AsShift).ToListAsync();
        foreach (var shift in shifts) shift.SwapPending = pending.Contains(shift.Id);
        return new MyShiftsDto { IsEmployee = true, EmployeeId = me.Id, Swaps = rules.Swaps, Shifts = shifts };
    }

    public async Task<Result<List<ShiftSwapDto>>> GetMySwaps()
    {
        var me = await Me();
        if (me is null) return new List<ShiftSwapDto>();
        var since = ShiftRoster.Utc(DateTime.UtcNow).AddDays(-DaysShown);
        return await context.ShiftSwapRequests.AsNoTracking()
            .Where(item => (item.RequesterId == me.Id || item.ColleagueId == me.Id) && item.CreatedAt >= since)
            .OrderByDescending(item => item.CreatedAt).Select(AsSwap).ToListAsync();
    }

    public async Task<Result<List<SwapColleagueDto>>> GetColleagues(Guid assignmentId)
    {
        var mine = await MyShift(assignmentId);
        if (mine.IsFailure) return mine.Error;
        var shift = mine.Value;
        var people = await context.Employees.AsNoTracking().IgnoreAutoIncludes()
            .Where(item => item.DepartmentId == shift.ShiftSchedules.DepartmentId && item.Id != shift.EmployeeId && item.Status == EmployeeStatus.Active
                && context.Users.Any(user => user.Id == item.UserId && !user.IsDisabled))
            .OrderBy(item => item.FirstName).ThenBy(item => item.LastName).ToListAsync();
        var roster = await ShiftRoster.Load(context, shift.ShiftSchedules.DepartmentId, people.Select(item => item.Id).ToList(), shift.ScheduleDate, shift.ScheduleDate);
        return people.Select(item => new SwapColleagueDto
        {
            EmployeeId = item.Id, Name = NameOf(item),
            Available = roster.Plan(item.Id, shift.ShiftType, [ShiftRoster.Utc(shift.ScheduleDate)]).Problem is null,
        }).ToList();
    }

    /// <summary>The colleague's shifts on the same roster that could be taken in return.</summary>
    public async Task<Result<List<MyShiftDto>>> GetColleagueShifts(Guid assignmentId, Guid employeeId)
    {
        var mine = await MyShift(assignmentId);
        if (mine.IsFailure) return mine.Error;
        var tomorrow = ShiftRoster.Utc(DateTime.UtcNow).AddDays(1);
        return await Published().Where(item => item.EmployeeId == employeeId && item.ShiftScheduleId == mine.Value.ShiftScheduleId && item.ScheduleDate >= tomorrow)
            .OrderBy(item => item.ScheduleDate).Select(AsShift).ToListAsync();
    }

    public async Task<Result<Guid>> RequestSwap(CreateShiftSwapRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Reason)) return Error.Validation("ShiftSwap.Reason", "Say why you want to swap.");
        if (TooLong(request.Reason) is { } tooLong) return tooLong;
        if (await StaffMayNotSwap() is { } closed) return closed;

        await using var transaction = await context.Database.BeginTransactionAsync();
        var departmentId = await context.ShiftAssignments.Where(item => item.Id == request.ShiftAssignmentId)
            .Select(item => (Guid?)item.ShiftSchedules.DepartmentId).FirstOrDefaultAsync();
        if (departmentId is null) return ShiftNotFound;
        await ShiftRoster.Lock(context, departmentId.Value);
        var mine = await MyShift(request.ShiftAssignmentId);
        if (mine.IsFailure) return mine.Error;
        var shift = mine.Value;
        if (request.ColleagueId == shift.EmployeeId) return Error.Validation("ShiftSwap.Same", "Choose a colleague.");
        var colleague = await context.Employees.FirstOrDefaultAsync(item => item.Id == request.ColleagueId);
        if (colleague is null || colleague.DepartmentId != departmentId) return Error.Validation("ShiftSwap.Colleague", "Choose a colleague from your department.");
        if (!await context.Users.AnyAsync(user => user.Id == colleague.UserId && !user.IsDisabled))
            return Error.Validation("ShiftSwap.NoLogin", "This colleague has no login to answer with. Ask your supervisor to make the swap.");

        ShiftAssignment back = null;
        if (request.ReturnAssignmentId is { } returnId)
        {
            back = await Published().Include(item => item.ShiftType).FirstOrDefaultAsync(item => item.Id == returnId
                && item.EmployeeId == request.ColleagueId && item.ShiftScheduleId == shift.ShiftScheduleId);
            if (back is null || Started(back)) return Error.Validation("ShiftSwap.Return", "Choose one of the colleague's shifts still to come on the same roster.");
        }
        var involved = new[] { shift.Id, back?.Id ?? shift.Id };
        if (await Open().AnyAsync(item => involved.Contains(item.ShiftAssignmentId) || (item.ReturnAssignmentId != null && involved.Contains(item.ReturnAssignmentId.Value))))
            return Error.Conflict("ShiftSwap.Pending", "There is already a swap waiting on this shift.");
        // Staff are not told a colleague's reason, which may be leave or a suspension.
        if (await Problem(shift, back, request.ColleagueId, forStaff: true) is { } problem) return problem;

        var swap = new ShiftSwapRequest
        {
            Id = Guid.NewGuid(), ShiftScheduleId = shift.ShiftScheduleId, RequesterId = shift.EmployeeId, ColleagueId = request.ColleagueId,
            ShiftAssignmentId = shift.Id, ScheduleDate = shift.ScheduleDate, ShiftTypeId = shift.ShiftTypeId,
            ReturnAssignmentId = back?.Id, ReturnDate = back?.ScheduleDate, ReturnShiftTypeId = back?.ShiftTypeId,
            Reason = request.Reason.Trim(), Status = ShiftSwapStatus.AwaitingColleague,
        };
        context.ShiftSwapRequests.Add(swap);
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        Tell(swap, await UsersOf(colleague.Id), $"{NameOf(shift.Employee)} asks you to take their shift on {ShiftRules.Day(shift.ScheduleDate)}. Answer in My shifts.");
        return swap.Id;
    }

    public async Task<Result> AcceptSwap(Guid id)
    {
        if (await StaffMayNotSwap() is { } closed) return closed;
        await using var transaction = await context.Database.BeginTransactionAsync();
        var swap = await LockSwap(id);
        var me = await Me();
        if (swap is null || me is null || swap.ColleagueId != me.Id) return SwapNotFound;
        if (swap.Status != ShiftSwapStatus.AwaitingColleague) return AlreadyDecided;
        var shifts = await Shifts(swap);
        if (shifts.IsFailure) return shifts.Error;
        if (await Problem(shifts.Value.Shift, shifts.Value.Back, swap.ColleagueId, forStaff: true) is { } problem) return problem;

        swap.Status = ShiftSwapStatus.AwaitingApproval;
        swap.AnsweredAt = DateTime.UtcNow;
        if (await DirectApprovals.Automatic(context, DirectApprovalTypes.ShiftSwap, id, currentUser.UserId))
        {
            (swap.Status, swap.DecidedAt, swap.DecisionComment) = (ShiftSwapStatus.Approved, DateTime.UtcNow, DirectApprovals.SystemReason);
            await Exchange(transaction, swap, shifts.Value.Shift, shifts.Value.Back);
            return Result.Success();
        }
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        var approvers = (await ShiftPlanner.Holders(context, PermissionKeys.CanApproveShiftSwap, swap.ShiftSchedule.DepartmentId))
            .Where(user => user.Id != swap.Requester.UserId && user.Id != swap.Colleague.UserId).ToList();
        Tell(swap, approvers, $"{NameOf(swap.Requester)} and {NameOf(swap.Colleague)} want to swap a shift on {ShiftRules.Day(swap.ScheduleDate)}. It is waiting for your approval.", NotificationType.ShiftSwapApproval);
        return Result.Success();
    }

    public async Task<Result> DeclineSwap(Guid id)
    {
        await using var transaction = await context.Database.BeginTransactionAsync();
        var swap = await LockSwap(id);
        var me = await Me();
        if (swap is null || me is null || swap.ColleagueId != me.Id) return SwapNotFound;
        if (swap.Status != ShiftSwapStatus.AwaitingColleague) return AlreadyDecided;
        swap.Status = ShiftSwapStatus.Declined;
        swap.AnsweredAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        Tell(swap, await UsersOf(swap.RequesterId), $"{NameOf(swap.Colleague)} cannot take your shift on {ShiftRules.Day(swap.ScheduleDate)}.");
        return Result.Success();
    }

    public async Task<Result> CancelSwap(Guid id)
    {
        await using var transaction = await context.Database.BeginTransactionAsync();
        var swap = await LockSwap(id);
        var me = await Me();
        if (swap is null || me is null || swap.RequesterId != me.Id) return SwapNotFound;
        if (!IsOpen(swap)) return AlreadyDecided;
        swap.Status = ShiftSwapStatus.Cancelled;
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        Tell(swap, await UsersOf(swap.ColleagueId), $"{NameOf(swap.Requester)} no longer needs to swap the shift on {ShiftRules.Day(swap.ScheduleDate)}.");
        return Result.Success();
    }

    private static readonly Error ShiftNotFound = Error.NotFound("ShiftSwap.ShiftNotFound", "This is not one of your published shifts.");
    private static readonly Error SwapNotFound = Error.NotFound("ShiftSwap.NotFound", "Swap request not found.");
    private static readonly Error AlreadyDecided = Error.Conflict("ShiftSwap.Decided", "This swap request was already answered or closed.");

    private static string NameOf(Employee employee) => $"{employee?.FirstName} {employee?.LastName}".Trim();

    private static Error TooLong(string text) => text?.Trim().Length > LongestText
        ? Error.Validation("ShiftSwap.Text", $"Keep it under {LongestText} characters.") : null;

    private async Task<Error> StaffMayNotSwap() => (await RosterHistory.Rules(context)).Swaps == ShiftSwapRule.StaffAsk ? null
        : Error.Validation("ShiftSwap.NotAllowed", "Staff do not ask for swaps here. Speak to your supervisor.");

    private async Task<Employee> Me() => currentUser.UserId is not { } userId ? null
        : await context.Employees.AsNoTracking().IgnoreAutoIncludes().Where(item => item.UserId == userId && item.Status == EmployeeStatus.Active).FirstOrDefaultAsync();

    private IQueryable<ShiftAssignment> Published() => context.ShiftAssignments.AsNoTracking().IgnoreAutoIncludes()
        .Where(item => item.ShiftSchedules.RosterStatus == RosterStatus.Published && item.ShiftSchedules.ScheduleStatus != ScheduleStatus.Cancelled);

    private IQueryable<ShiftSwapRequest> Open() => context.ShiftSwapRequests
        .Where(item => item.Status == ShiftSwapStatus.AwaitingColleague || item.Status == ShiftSwapStatus.AwaitingApproval);

    private static bool IsOpen(ShiftSwapRequest swap) => swap.Status is ShiftSwapStatus.AwaitingColleague or ShiftSwapStatus.AwaitingApproval;

    private static bool Started(ShiftAssignment shift) => shift.ScheduleDate.Date + shift.ShiftType.StartTime.ToTimeSpan() <= DateTime.UtcNow;

    private async Task<Result<ShiftAssignment>> MyShift(Guid assignmentId)
    {
        var me = await Me();
        if (me is null) return ShiftNotFound;
        var shift = await Published().Include(item => item.ShiftType).Include(item => item.ShiftSchedules).Include(item => item.Employee)
            .FirstOrDefaultAsync(item => item.Id == assignmentId && item.EmployeeId == me.Id);
        if (shift is null) return ShiftNotFound;
        return Started(shift) ? Error.Validation("ShiftSwap.Started", "This shift has already started.") : shift;
    }

    /// <summary>Reads the request inside the department's roster lock, so the roster and the answer cannot change together.</summary>
    private async Task<ShiftSwapRequest> LockSwap(Guid id)
    {
        var departmentId = await context.ShiftSwapRequests.Where(item => item.Id == id).Select(item => (Guid?)item.ShiftSchedule.DepartmentId).FirstOrDefaultAsync();
        if (departmentId is null) return null;
        await ShiftRoster.Lock(context, departmentId.Value);
        return await context.ShiftSwapRequests.IgnoreAutoIncludes().Include(item => item.ShiftSchedule).Include(item => item.Requester).Include(item => item.Colleague)
            .FirstOrDefaultAsync(item => item.Id == id);
    }

    /// <summary>The shifts as they are now, refused when either one changed or started since the swap was asked for.</summary>
    private async Task<Result<(ShiftAssignment Shift, ShiftAssignment Back)>> Shifts(ShiftSwapRequest swap)
    {
        var ids = new[] { swap.ShiftAssignmentId, swap.ReturnAssignmentId ?? swap.ShiftAssignmentId };
        var found = await context.ShiftAssignments.IgnoreAutoIncludes().Include(item => item.ShiftType).Include(item => item.ShiftSchedules)
            .Where(item => ids.Contains(item.Id) && item.ShiftSchedules.RosterStatus == RosterStatus.Published
                && item.ShiftSchedules.ScheduleStatus != ScheduleStatus.Cancelled).ToListAsync();
        var shift = found.FirstOrDefault(item => item.Id == swap.ShiftAssignmentId && item.EmployeeId == swap.RequesterId
            && item.ScheduleDate == swap.ScheduleDate && item.ShiftTypeId == swap.ShiftTypeId);
        var back = found.FirstOrDefault(item => item.Id == swap.ReturnAssignmentId && item.EmployeeId == swap.ColleagueId
            && item.ScheduleDate == swap.ReturnDate && item.ShiftTypeId == swap.ReturnShiftTypeId);
        if (shift is null || (swap.ReturnAssignmentId is not null && back is null))
            return Error.Conflict("ShiftSwap.Changed", "The roster changed after this swap was asked for. Cancel it and ask again.");
        if (Started(shift) || (back is not null && Started(back)))
            return Error.Validation("ShiftSwap.Started", "One of these shifts has already started.");
        return (shift, back);
    }

    /// <summary>Checks both people against the same limits as any other roster change, with the swapped shifts taken off first.</summary>
    private async Task<Error> Problem(ShiftAssignment shift, ShiftAssignment back, Guid colleagueId, bool forStaff)
    {
        var days = new[] { shift.ScheduleDate, back?.ScheduleDate ?? shift.ScheduleDate };
        var roster = await ShiftRoster.Load(context, shift.ShiftSchedules.DepartmentId, [shift.EmployeeId, colleagueId], days.Min(), days.Max(),
            back is null ? [shift.Id] : [shift.Id, back.Id]);
        if (roster.Plan(colleagueId, shift.ShiftType, [ShiftRoster.Utc(shift.ScheduleDate)]).Problem is { } theirs)
            return Error.Validation("ShiftSwap.ColleagueUnavailable", forStaff
                ? "This colleague cannot take the shift because of leave, another shift, or the limits on hours and rest."
                : $"The colleague cannot take this shift. {theirs}");
        if (back is not null && roster.Plan(shift.EmployeeId, back.ShiftType, [ShiftRoster.Utc(back.ScheduleDate)]).Problem is { } own)
            return Error.Validation("ShiftSwap.RequesterUnavailable", forStaff
                ? "The shift in return cannot be worked because of leave, another shift, or the limits on hours and rest."
                : $"The person asking cannot take the shift in return. {own}");
        return null;
    }

    private Task<List<User>> UsersOf(params Guid[] employees) => context.Users.Where(user => !user.IsDisabled
        && context.Employees.Any(employee => employees.Contains(employee.Id) && employee.UserId == user.Id)).ToListAsync();

    private void Tell(ShiftSwapRequest swap, List<User> people, string message, NotificationType type = NotificationType.ShiftAssigned)
    {
        if (people.Count == 0) return;
        backgroundWorkerService.EnqueueNotification(message, type, users: people,
            relatedEntityType: nameof(ShiftSwapRequest), relatedEntityId: swap.Id, relatedEntityStatus: swap.Status.ToString());
    }

    private static readonly Expression<Func<ShiftAssignment, MyShiftDto>> AsShift = item => new MyShiftDto
    {
        Id = item.Id, ScheduleDate = item.ScheduleDate, ShiftName = item.ShiftType.ShiftName, StartTime = item.ShiftType.StartTime,
        EndTime = item.ShiftType.EndTime, UnpaidBreakMinutes = item.ShiftType.UnpaidBreakMinutes,
        ScheduleName = item.ShiftSchedules.ScheduleName, CategoryName = item.ShiftCategory.Name,
    };

    private static readonly Expression<Func<ShiftSwapRequest, ShiftSwapDto>> AsSwap = item => new ShiftSwapDto
    {
        Id = item.Id, ShiftScheduleId = item.ShiftScheduleId, ScheduleName = item.ShiftSchedule.ScheduleName, DepartmentName = item.ShiftSchedule.Department.Name,
        RequesterId = item.RequesterId, RequesterName = item.Requester.FirstName + " " + item.Requester.LastName,
        ColleagueId = item.ColleagueId, ColleagueName = item.Colleague.FirstName + " " + item.Colleague.LastName,
        ScheduleDate = item.ScheduleDate, ShiftName = item.ShiftType.ShiftName, StartTime = item.ShiftType.StartTime, EndTime = item.ShiftType.EndTime,
        ReturnDate = item.ReturnDate, ReturnShiftName = item.ReturnShiftType == null ? null : item.ReturnShiftType.ShiftName,
        ReturnStartTime = item.ReturnShiftType == null ? null : item.ReturnShiftType.StartTime,
        ReturnEndTime = item.ReturnShiftType == null ? null : item.ReturnShiftType.EndTime,
        Reason = item.Reason, Status = item.Status, RequestedAt = item.CreatedAt,
        DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName,
        DecidedAt = item.DecidedAt, DecisionComment = item.DecisionComment,
    };
}
