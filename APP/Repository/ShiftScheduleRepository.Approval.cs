using DOMAIN.Entities.Approvals;
using APP.Services.Approvals;
using APP.Services.Shifts;
using APP.Utils;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.ShiftAssignments;
using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.ShiftSchedules;
using DOMAIN.Entities.StaffingNeeds;
using DOMAIN.Entities.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SHARED;

namespace APP.Repository;

/// <summary>A roster is drafted, submitted, approved and published. After that each change needs a reason and is kept.</summary>
public partial class ShiftScheduleRepository
{
    private const int LongestReason = 1000;

    public async Task<Result<ShiftRosterStateDto>> GetRoster(Guid id)
    {
        var planner = await Planner();
        var schedule = await context.ShiftSchedules.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
        if (schedule is null) return ScheduleNotFound;
        if (planner.Outside(schedule.DepartmentId) is { } outside) return outside;

        var rules = await RosterHistory.Rules(context);
        var (conflicts, holidays) = await Conflicts(schedule);
        var history = await context.ShiftRosterEvents.AsNoTracking().AsSplitQuery().Where(item => item.ShiftScheduleId == id)
            .OrderByDescending(item => item.CreatedAt)
            .Select(item => new ShiftRosterEventDto
            {
                Id = item.Id, Kind = item.Kind, Version = item.Version, At = item.CreatedAt, Reason = item.Reason,
                By = item.CreatedBy == null ? null : item.CreatedBy.FirstName + " " + item.CreatedBy.LastName,
                ShiftsAdded = item.ShiftsAdded, ShiftsRemoved = item.ShiftsRemoved,
                Changes = item.Changes.OrderBy(change => change.ScheduleDate).ThenBy(change => change.Employee.FirstName)
                    .Select(change => new ShiftRosterChangeDto
                    {
                        Name = change.Employee.FirstName + " " + change.Employee.LastName, ScheduleDate = change.ScheduleDate,
                        ShiftName = change.ShiftType.ShiftName, Added = change.Added,
                    }).ToList(),
            }).ToListAsync();
        return new ShiftRosterStateDto
        {
            Status = schedule.RosterStatus, Version = schedule.RosterVersion, ApprovalRequired = rules.ApprovalRequired && await DirectApprovals.Configured(context, DirectApprovalTypes.Roster), Swaps = rules.Swaps,
            PublishBy = ShiftRoster.Utc(schedule.StartDate).AddDays(-rules.NoticeDays),
            ApprovalBlock = schedule.RosterStatus == RosterStatus.Submitted && await MustLeaveToOthers(id, planner.UserId) ? PreparedIt.Description : null,
            Conflicts = conflicts, HolidaysRostered = holidays, History = history, Gaps = await Gaps(schedule), StopShortRosters = rules.StopShortRosters,
        };
    }

    /// <summary>Sends the draft for approval, or publishes it when the rules do not ask for a second person or Settings has no roster workflow.</summary>
    public async Task<Result> SubmitRoster(Guid id, RosterDecisionRequest request)
    {
        if (TooLong(request?.Reason) is { } tooLong) return tooLong;
        await using var transaction = await context.Database.BeginTransactionAsync();
        var opened = await OpenSchedule(id);
        if (opened.IsFailure) return opened.Error;
        var schedule = opened.Value;
        if (schedule.RosterStatus != RosterStatus.Draft) return Error.Conflict("ShiftRoster.NotDraft", "This roster was already submitted.");
        if (await Unready(schedule) is { } unready) return unready;

        if ((await RosterHistory.Rules(context)).ApprovalRequired
            && !await DirectApprovals.Automatic(context, DirectApprovalTypes.Roster, id, currentUser.UserId))
        {
            schedule.RosterStatus = RosterStatus.Submitted;
            RosterHistory.Record(context, schedule, RosterEventKind.Submitted, request?.Reason);
            await context.SaveChangesAsync();
            await transaction.CommitAsync();
            var approvers = await ShiftPlanner.Holders(context, PermissionKeys.CanApproveShiftRoster, schedule.DepartmentId);
            Tell(schedule, approvers.Where(user => user.Id != currentUser.UserId).ToList(), $"The roster of {schedule.ScheduleName} is waiting for your approval.", NotificationType.ShiftRosterApproval);
            return Result.Success();
        }

        await Publish(transaction, schedule, request?.Reason);
        return Result.Success();
    }

    public async Task<Result> WithdrawRoster(Guid id)
    {
        await using var transaction = await context.Database.BeginTransactionAsync();
        var opened = await OpenSchedule(id);
        if (opened.IsFailure) return opened.Error;
        if (opened.Value.RosterStatus != RosterStatus.Submitted) return NotSubmitted;
        opened.Value.RosterStatus = RosterStatus.Draft;
        await DirectApprovals.Restart(context, DirectApprovalTypes.Roster, id);
        RosterHistory.Record(context, opened.Value, RosterEventKind.Withdrawn);
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        return Result.Success();
    }

    public async Task<Result> ApproveRoster(Guid id, RosterDecisionRequest request)
    {
        if (TooLong(request?.Reason) is { } tooLong) return tooLong;
        await using var transaction = await context.Database.BeginTransactionAsync();
        var opened = await OpenSchedule(id, deciding: true);
        if (opened.IsFailure) return opened.Error;
        var schedule = opened.Value;
        if (schedule.RosterStatus != RosterStatus.Submitted) return NotSubmitted;
        if (await MustLeaveToOthers(id, currentUser.UserId)) return PreparedIt;
        if (await Unready(schedule) is { } unready) return unready;
        var decided = await DirectApprovals.Decide(context, DirectApprovalTypes.Roster, id, currentUser.UserId.GetValueOrDefault(), ApprovalStatus.Approved, request?.Reason);
        if (decided.IsFailure) return decided.Error;
        if (!decided.Value)
        {
            await context.SaveChangesAsync();
            await transaction.CommitAsync();
            return Result.Success();
        }

        await Publish(transaction, schedule, request?.Reason);
        return Result.Success();
    }

    public async Task<Result> ReturnRoster(Guid id, RosterDecisionRequest request)
    {
        if (NeedsReason(request?.Reason, "Say what should change before it is approved.") is { } missing) return missing;
        await using var transaction = await context.Database.BeginTransactionAsync();
        var opened = await OpenSchedule(id, deciding: true);
        if (opened.IsFailure) return opened.Error;
        var schedule = opened.Value;
        if (schedule.RosterStatus != RosterStatus.Submitted) return NotSubmitted;
        var submitters = await context.ShiftRosterEvents.Where(item => item.ShiftScheduleId == id && item.Kind == RosterEventKind.Submitted)
            .OrderByDescending(item => item.CreatedAt).Select(item => item.CreatedBy).Take(1).ToListAsync();
        var decided = await DirectApprovals.Decide(context, DirectApprovalTypes.Roster, id, currentUser.UserId.GetValueOrDefault(), ApprovalStatus.Rejected, request.Reason);
        if (decided.IsFailure) return decided.Error;
        schedule.RosterStatus = RosterStatus.Draft;
        RosterHistory.Record(context, schedule, RosterEventKind.Returned, request.Reason);
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        Tell(schedule, submitters.Where(user => user is not null).ToList(), $"The roster of {schedule.ScheduleName} was returned to you: {request.Reason.Trim()}", NotificationType.ShiftRosterApproval);
        return Result.Success();
    }

    private static readonly Error NotSubmitted = Error.Conflict("ShiftRoster.NotSubmitted", "This roster is not waiting for approval.");
    private static readonly Error PreparedIt = Error.Forbidden("ShiftRoster.PreparedIt", "You helped prepare this roster, so someone else must approve it.");

    private static Error TooLong(string reason) => reason?.Trim().Length > LongestReason
        ? Error.Validation("ShiftRoster.Reason", $"Keep the reason under {LongestReason} characters.") : null;

    private static Error NeedsReason(string reason, string message) =>
        string.IsNullOrWhiteSpace(reason) ? Error.Validation("ShiftRoster.Reason", message) : TooLong(reason);

    private Task<ShiftPlanner> Planner() => ShiftPlanner.Load(context, currentUser.UserId);

    /// <summary>Anyone who put people on the draft, took them off or submitted it took part in preparing it.</summary>
    /// <summary>Whoever helped prepare a roster approves it only when the workflow's open stage is theirs.</summary>
    private async Task<bool> MustLeaveToOthers(Guid id, Guid? userId) => await Planned(id, userId)
        && !(userId is { } person && await DirectApprovals.Named(context, DirectApprovalTypes.Roster, id, person));

    private Task<bool> Planned(Guid id, Guid? userId) => context.ShiftRosterEvents.AnyAsync(item => item.ShiftScheduleId == id
        && (item.Kind == RosterEventKind.Planned || item.Kind == RosterEventKind.Submitted) && item.CreatedById == userId);

    /// <summary>The schedule under the department's lock, when the signed-in person may work on it and it is still open.</summary>
    private async Task<Result<ShiftSchedule>> OpenSchedule(Guid id, bool deciding = false)
    {
        var schedule = await LockSchedule(id);
        if (schedule is null) return ScheduleNotFound;
        if ((await Planner()).Outside(schedule.DepartmentId) is { } outside
            && !(deciding && currentUser.UserId is { } actor
                && await DirectApprovals.SharedStage(context, DirectApprovalTypes.Roster, id, actor))) return outside;
        return Closed(schedule) is { } closed ? closed : schedule;
    }

    /// <summary>The same, for changing who works it. A published roster takes another key and a reason.</summary>
    private async Task<Result<ShiftSchedule>> OpenRoster(Guid id, string reason)
    {
        var opened = await OpenSchedule(id);
        if (opened.IsFailure) return opened;
        return await Locked(opened.Value, reason) is { } locked ? locked : opened;
    }

    private async Task<Error> Locked(ShiftSchedule schedule, string reason)
    {
        if (schedule.RosterStatus == RosterStatus.Submitted)
            return Error.Conflict("ShiftRoster.Submitted", "This roster is waiting for approval. Withdraw it first, or ask the approver to return it.");
        if (schedule.RosterStatus != RosterStatus.Published) return TooLong(reason);
        if (!(await Planner()).Holds(PermissionKeys.CanChangePublishedShiftRoster))
            return Error.Forbidden("ShiftRoster.Published", "Staff are already working to this roster. Ask someone who may change published rosters.");
        return NeedsReason(reason, "Staff are already working to this roster. Give the reason for the change.");
    }

    /// <summary>Saves the changed shifts with their step in the history, and tells staff when they had already been told otherwise.</summary>
    private async Task SaveRoster(IDbContextTransaction transaction, ShiftSchedule schedule, string reason)
    {
        if (schedule.ScheduleStatus == ScheduleStatus.New) schedule.ScheduleStatus = ScheduleStatus.Assigned;
        var published = schedule.RosterStatus == RosterStatus.Published;
        var people = RosterHistory.Record(context, schedule, published ? RosterEventKind.Changed : RosterEventKind.Planned, reason);
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        if (published) await TellStaff(schedule, people, $"Your shifts on {schedule.ScheduleName} have changed. Check My shifts.");
    }

    private async Task Publish(IDbContextTransaction transaction, ShiftSchedule schedule, string reason)
    {
        schedule.RosterStatus = RosterStatus.Published;
        RosterHistory.Record(context, schedule, RosterEventKind.Published, reason);
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        var people = await context.ShiftAssignments.Where(item => item.ShiftScheduleId == schedule.Id).Select(item => item.EmployeeId).Distinct().ToListAsync();
        await TellStaff(schedule, people, $"Your shifts on {schedule.ScheduleName}, from {ShiftRules.Day(schedule.StartDate)} to {ShiftRules.Day(schedule.EndDate)}, are ready. Check My shifts.");
    }

    private async Task<Error> Unready(ShiftSchedule schedule)
    {
        if (!await context.ShiftAssignments.AnyAsync(item => item.ShiftScheduleId == schedule.Id))
            return Error.Validation("ShiftRoster.Empty", "Nobody is on this schedule yet.");
        var (conflicts, _) = await Conflicts(schedule);
        if (conflicts.Count == 0) return (await RosterHistory.Rules(context)).StopShortRosters ? TooShort(await Gaps(schedule)) : null;
        var more = conflicts.Count > ReasonsShown ? $" {conflicts.Count - ReasonsShown} more need attention." : "";
        return Error.Validation("ShiftRoster.Conflicts",
            $"Correct these first. {string.Join(" ", conflicts.Take(ReasonsShown).Select(item => $"{item.Name}: {item.Reason}"))}{more}");
    }

    private async Task<List<StaffingGapDto>> Gaps(ShiftSchedule schedule)
    {
        var (from, to) = OpenPeriod(schedule);
        return await StaffingCheck.Gaps(context, schedule, from, to);
    }

    private static Error TooShort(List<StaffingGapDto> gaps) => gaps.Count == 0 ? null : Error.Validation("ShiftRoster.Short",
        $"This roster is short of people. {string.Join(" ", gaps.Take(ReasonsShown).Select(gap => $"{gap.LineName}, {gap.ShiftName} on {ShiftRules.Day(gap.Days[0])}: {gap.Reason}"))}");

    /// <summary>
    /// Puts every shift still to come through the roster check again. It finds what changed since the shifts were given:
    /// leave approved, someone who left or moved department, or a stricter policy.
    /// </summary>
    private async Task<(List<RosterConflictDto> Conflicts, List<DateTime> Holidays)> Conflicts(ShiftSchedule schedule)
    {
        var (from, to) = OpenPeriod(schedule);
        var shifts = await context.ShiftAssignments.AsNoTracking().IgnoreAutoIncludes().Include(item => item.ShiftType).Include(item => item.Employee)
            .Where(item => item.ShiftScheduleId == schedule.Id && item.ScheduleDate >= from).ToListAsync();
        if (shifts.Count == 0) return ([], []);

        var roster = await ShiftRoster.Load(context, schedule.DepartmentId, shifts.Select(item => item.EmployeeId).Distinct().ToList(), from, to, shifts.Select(item => item.Id).ToList());
        var conflicts = new List<RosterConflictDto>();
        foreach (var person in shifts.GroupBy(item => item.EmployeeId))
        {
            var plan = roster.Plan(person.Key, person.Select(item => new ShiftOn(ShiftRoster.Utc(item.ScheduleDate), item.ShiftType)).OrderBy(item => item.Day).ToList());
            var reason = plan.Problem
                ?? (plan.DaysAway.Count > 0 ? $"On approved leave or suspended on {string.Join(", ", plan.DaysAway.Take(5).Select(ShiftRules.Day))}{(plan.DaysAway.Count > 5 ? " and later" : "")}." : null);
            if (reason is null) continue;
            var employee = person.First().Employee;
            conflicts.Add(new RosterConflictDto { EmployeeId = person.Key, Name = NameOf(employee), StaffNumber = employee?.StaffNumber, Reason = reason });
        }
        var holidays = shifts.Where(item => roster.IsHolidayOff(item.ShiftType, item.ScheduleDate.Date)).Select(item => ShiftRoster.Utc(item.ScheduleDate)).Distinct().Order().ToList();
        return (conflicts.OrderBy(item => item.Name).ToList(), holidays);
    }

    private async Task TellStaff(ShiftSchedule schedule, IReadOnlyCollection<Guid> employees, string message) =>
        Tell(schedule, await context.Users.Where(user => !user.IsDisabled
            && context.Employees.Any(employee => employees.Contains(employee.Id) && employee.UserId == user.Id)).ToListAsync(), message);

    private void Tell(ShiftSchedule schedule, List<User> people, string message, NotificationType type = NotificationType.ShiftAssigned)
    {
        if (people.Count == 0) return;
        backgroundWorkerService.EnqueueNotification(message, type, users: people,
            relatedEntityType: nameof(ShiftSchedule), relatedEntityId: schedule.Id, relatedEntityName: schedule.ScheduleName,
            relatedEntityStatus: schedule.RosterStatus.ToString());
    }
}
