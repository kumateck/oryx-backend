using APP.Repository;
using APP.Services.Authorization;
using APP.Services.Employees;
using APP.Services.Leave;
using APP.Services.MedicalChecks;
using APP.Services.NotificationService;
using APP.Services.Shifts;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.EmploymentContracts;
using DOMAIN.Entities.Leavers;
using DOMAIN.Entities.LeaveRequests;
using DOMAIN.Entities.MedicalChecks;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.OvertimeRequests;
using DOMAIN.Entities.Payroll;
using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.ShiftSchedules;
using DOMAIN.Entities.ShiftSwaps;
using DOMAIN.Entities.StaffCases;
using DOMAIN.Entities.StaffRequisitions;
using DOMAIN.Entities.StaffTraining;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Hr;

/// <summary>
/// The HR changes that happen because a date has passed. Each takes the time as an argument and changes nothing the
/// second time it runs on the same day.
/// </summary>
public class HrDailyJobs(ApplicationDbContext context, AlertRequestStager alerts)
{
    /// <summary>
    /// Ends suspensions the day after their last day. Only people who still work here are touched: somebody who left keeps
    /// their status whatever old suspension dates remain.
    /// </summary>
    public async Task<int> EndSuspensions(DateTime now, CancellationToken token = default)
    {
        var today = now.Date;
        var ended = await context.Employees
            .Where(e => e.Status == EmployeeStatus.Active && e.ActiveStatus == EmployeeActiveStatus.Suspension && e.SuspensionEndDate < today)
            .ToListAsync(token);
        foreach (var employee in ended) employee.ActiveStatus = null;
        await context.SaveChangesAsync(token);
        return ended.Count;
    }

    /// <summary>Marks rostered schedules as in progress from their first day, and any open schedule as expired after its last.</summary>
    public async Task<int> UpdateShiftSchedules(DateTime now, CancellationToken token = default)
    {
        var today = now.Date;
        var tomorrow = today.AddDays(1);
        var due = await context.ShiftSchedules
            .Where(s => s.ScheduleStatus != ScheduleStatus.Cancelled && s.ScheduleStatus != ScheduleStatus.Expired
                && (s.EndDate < today || (s.ScheduleStatus == ScheduleStatus.Assigned && s.StartDate < tomorrow)))
            .ToListAsync(token);
        foreach (var schedule in due)
            schedule.ScheduleStatus = schedule.EndDate < today ? ScheduleStatus.Expired : ScheduleStatus.InProgress;
        await context.SaveChangesAsync(token);
        return due.Count;
    }

    /// <summary>Closes swap requests nobody decided before the day of either shift passed.</summary>
    public async Task<int> ExpireShiftSwaps(DateTime now, CancellationToken token = default)
    {
        var today = ShiftRoster.Utc(now);
        var late = await context.ShiftSwapRequests
            .Where(s => (s.Status == ShiftSwapStatus.AwaitingColleague || s.Status == ShiftSwapStatus.AwaitingApproval)
                && (s.ScheduleDate < today || s.ReturnDate < today))
            .ToListAsync(token);
        foreach (var swap in late) swap.Status = ShiftSwapStatus.Expired;
        await context.SaveChangesAsync(token);
        return late.Count;
    }

    /// <summary>
    /// Reminds planners, or approvers once it is submitted, of a roster that staff cannot see yet: from three days before the
    /// notice date, then weekly until it is published or over.
    /// </summary>
    public async Task<int> RemindUnpublishedRosters(DateTime now, CancellationToken token = default)
    {
        var today = ShiftRoster.Utc(now);
        var notice = (await RosterHistory.Rules(context, token)).NoticeDays;
        var lastStart = today.AddDays(notice + DaysBeforeNotice);
        var waiting = await context.ShiftSchedules.AsNoTracking()
            .Where(s => s.RosterStatus != RosterStatus.Published && s.ScheduleStatus != ScheduleStatus.Cancelled
                && s.EndDate >= today && s.StartDate <= lastStart)
            .Select(s => new { s.Id, s.ScheduleName, s.StartDate, s.DepartmentId, s.RosterStatus }).ToListAsync(token);
        var sent = 0;
        foreach (var roster in waiting)
        {
            var publishBy = ShiftRoster.Utc(roster.StartDate).AddDays(-notice);
            var week = (int)((today - publishBy.AddDays(-DaysBeforeNotice)).TotalDays / 7);
            var key = $"roster-notice:{roster.Id}:{roster.RosterStatus}:{week}";
            if (await context.Set<AlertDispatchRequest>().AnyAsync(a => a.SourceKey == key, token)) continue;

            var submitted = roster.RosterStatus == RosterStatus.Submitted;
            var people = await ShiftPlanner.Holders(context,
                submitted ? PermissionKeys.CanApproveShiftRoster : PermissionKeys.CanSubmitShiftRoster, roster.DepartmentId, token);
            if (people.Count == 0) continue;
            var due = publishBy < today ? $"was due on {ShiftRules.Day(publishBy)}" : $"is due by {ShiftRules.Day(publishBy)}";
            alerts.Stage($"The roster of {roster.ScheduleName} {due} and {(submitted ? "is waiting for approval" : "has not been submitted")}.",
                NotificationType.ShiftRosterApproval, users: people, sourceKey: key, relatedEntityType: nameof(ShiftSchedule),
                relatedEntityId: roster.Id, relatedEntityName: roster.ScheduleName, relatedEntityStatus: roster.RosterStatus.ToString());
            sent++;
        }
        return sent;
    }

    private const int DaysBeforeNotice = 3;

    /// <summary>
    /// Tells the people who record training what runs out within 30 days, and each person about their own. A safety certificate is also
    /// told to the EHS people who record those. Once per record, nobody twice, and never when they were already trained again.
    /// </summary>
    public async Task<int> RemindEndingTraining(DateTime now, CancellationToken token = default)
    {
        var today = ShiftRoster.Utc(now);
        var soon = today.AddDays(TrainingRepository.DaysWarned);
        var ending = await context.TrainingRecords.AsNoTracking()
            .Where(r => r.WithdrawnAt == null && r.ExpiresOn >= today && r.ExpiresOn <= soon && r.Employee.Status == EmployeeStatus.Active
                && !context.TrainingRecords.Any(later => later.EmployeeId == r.EmployeeId && later.SkillId == r.SkillId && later.WithdrawnAt == null
                    && later.CompletedOn > r.CompletedOn))
            .Select(r => new { r.Id, r.ExpiresOn, Skill = r.Skill.Name, r.Skill.IsSafetyCertificate, Person = r.Employee.FirstName + " " + r.Employee.LastName, r.Employee.UserId, r.Employee.DepartmentId })
            .ToListAsync(token);
        if (ending.Count == 0) return 0;

        var keepers = await PermissionHolders.Query(context, [PermissionKeys.CanCreateTrainingRecord]).ToListAsync(token);
        var safety = await PermissionHolders.Query(context, [PermissionKeys.CanRecordSafetyCertificate]).ToListAsync(token);
        var mayTell = await new AlertDepartments(context).MayTell(token);
        var sent = 0;
        foreach (var record in ending)
        {
            var key = $"training-ending:{record.Id}";
            if (await context.Set<AlertDispatchRequest>().AnyAsync(a => a.SourceKey == key, token)) continue;
            var own = await context.Users.Where(u => u.Id == record.UserId && !u.IsDisabled).ToListAsync(token);
            var people = keepers.Concat(record.IsSafetyCertificate ? safety : []).Where(user => mayTell(user, record.DepartmentId)).Concat(own).DistinctBy(u => u.Id).ToList();
            if (people.Count == 0) continue;
            alerts.Stage($"{record.Person}'s training in {record.Skill} runs out on {ShiftRules.Day(record.ExpiresOn!.Value)}.", NotificationType.StaffTraining,
                users: people, sourceKey: key, relatedEntityType: nameof(TrainingRecord), relatedEntityId: record.Id, relatedEntityName: record.Skill,
                relatedEntityStatus: record.IsSafetyCertificate ? "EndingCertificate" : "Ending");
            sent++;
        }
        return sent;
    }

    /// <summary>
    /// Ends warnings and suspensions from discipline cases after their last day, and puts back an earlier one that still
    /// counts. Runs after <see cref="EndSuspensions"/>, which clears suspensions set by hand.
    /// </summary>
    public async Task<int> EndWarnings(DateTime now, CancellationToken token = default)
    {
        var today = DateTime.SpecifyKind(now.Date, DateTimeKind.Utc);
        var over = await context.StaffCases.Include(item => item.Employee).Where(item => item.OutcomeUntil < today && item.OutcomeEndedAt == null).ToListAsync(token);
        foreach (var item in over) item.OutcomeEndedAt = now;
        foreach (var item in over.Where(item => item.Employee is not null))
            await StandingWarnings.Settle(context, item.Employee, StandingWarnings.Status(item.Outcome), now, token);
        await context.SaveChangesAsync(token);
        return over.Count;
    }

    /// <summary>
    /// Tells HR about contracts and probations that end soon or are over, and temporary staff close to the longest they may work
    /// as temporary. Once for each date and stage.
    /// </summary>
    public async Task<int> RemindContracts(DateTime now, CancellationToken token = default)
    {
        var rules = await ContractWatch.Rules(context, token);
        var people = await context.Employees.AsNoTracking().IgnoreAutoIncludes().Where(e => e.Status == EmployeeStatus.Active).ToListAsync(token);
        var contracts = (await context.EmploymentContracts.AsNoTracking().ToListAsync(token)).ToLookup(item => item.EmployeeId);
        var due = people.Select(person => (Person: person, Look: ContractWatch.Look(person, contracts[person.Id].ToList(), rules, now)))
            .Where(item => item.Look.Date is not null).ToList();
        if (due.Count == 0) return 0;

        var makers = await PermissionHolders.Query(context, [PermissionKeys.CanCreateEmploymentContract]).ToListAsync(token);
        var confirmers = await PermissionHolders.Query(context, [PermissionKeys.CanConfirmProbation]).ToListAsync(token);
        var mayTell = await new AlertDepartments(context).MayTell(token);
        // The monthly count covers the whole company, so it is not for people in one production department.
        var companyMakers = makers.Where(user => mayTell(user, null)).ToList();
        var sent = 0;

        // Casual staff from before contracts were recorded can be many, so they are one alert a month, not one each.
        var unrecorded = due.Where(item => item.Look.Attention == ContractAttention.TemporaryLimit && item.Look.Date < now.Date && !contracts[item.Person.Id].Any()).ToList();
        var monthKey = $"contract:unrecorded:{now:yyyyMM}";
        if (unrecorded.Count != 0 && companyMakers.Count != 0 && !await context.Set<AlertDispatchRequest>().AnyAsync(a => a.SourceKey == monthKey, token))
        {
            alerts.Stage($"{unrecorded.Count} casual staff {(unrecorded.Count == 1 ? "member has" : "have")} worked more than {rules.TemporaryLimitMonths} months with no contract recorded. The law may already count them as permanent staff.",
                NotificationType.EmploymentContract, users: companyMakers, sourceKey: monthKey);
            sent++;
        }

        foreach (var (person, (attention, date)) in due.Except(unrecorded))
        {
            var key = $"contract:{person.Id}:{attention}:{date:yyyyMMdd}";
            if (await context.Set<AlertDispatchRequest>().AnyAsync(a => a.SourceKey == key, token)) continue;
            // Nobody is told about their own contract here.
            var to = (attention is ContractAttention.ProbationEnding or ContractAttention.ProbationOver ? confirmers : makers).Where(user => user.Id != person.UserId && mayTell(user, person.DepartmentId)).ToList();
            if (to.Count == 0) continue;
            var name = $"{person.FirstName} {person.LastName}".Trim();
            var day = ShiftRules.Day(date!.Value);
            alerts.Stage(attention switch
            {
                ContractAttention.ContractOver => $"{name}'s contract ended on {day}. Record a new contract or the end of their employment.",
                ContractAttention.ContractEnding => $"{name}'s contract ends on {day}.",
                ContractAttention.ProbationOver => $"{name}'s probation ended on {day}. Confirm them or extend it.",
                ContractAttention.ProbationEnding => $"{name}'s probation ends on {day}.",
                _ when date < now.Date => $"{name} passed {rules.TemporaryLimitMonths} months of temporary work on {day}. The law may already count them as permanent staff.",
                _ => $"{name} reaches {rules.TemporaryLimitMonths} months of temporary work on {day}. After that they count as permanent staff by law.",
            }, NotificationType.EmploymentContract, users: to, sourceKey: key, relatedEntityType: nameof(EmploymentContract), relatedEntityId: person.Id,
                relatedEntityName: name, relatedEntityStatus: attention.ToString());
            sent++;
        }
        return sent;
    }

    /// <summary>
    /// Tells HR once a week how many medical checks are due, and each person once about their own. A first setup leaves
    /// everybody without a check, so HR gets one count instead of an alert for each person.
    /// </summary>
    public async Task<int> RemindMedicalChecks(DateTime now, CancellationToken token = default)
    {
        var due = await MedicalWatch.For(context, now, token);
        if (due.Count == 0) return 0;
        var sent = 0;
        var weekKey = $"medical-due:{System.Globalization.ISOWeek.GetYear(now)}-{System.Globalization.ISOWeek.GetWeekOfYear(now)}";
        if (!await context.Set<AlertDispatchRequest>().AnyAsync(a => a.SourceKey == weekKey, token))
        {
            var mayTell = await new AlertDepartments(context).MayTell(token);
            var people = (await PermissionHolders.Query(context, [PermissionKeys.CanRecordMedicalCheck]).ToListAsync(token)).Where(user => mayTell(user, null)).ToList();
            if (people.Count != 0)
            {
                int Count(MedicalDueState state) => due.Count(item => item.State == state);
                alerts.Stage($"Medical checks: {Count(MedicalDueState.Overdue)} overdue, {Count(MedicalDueState.DueSoon)} due soon and {Count(MedicalDueState.NeverDone)} never done.",
                    NotificationType.MedicalCheckDue, users: people, sourceKey: weekKey);
                sent++;
            }
        }
        foreach (var item in due.Where(item => item.Last is not null && item.Person.UserId is not null))
        {
            var key = $"medical-own:{item.Last.Id}:{item.Last.NextDueOn:yyyyMMdd}";
            if (await context.Set<AlertDispatchRequest>().AnyAsync(a => a.SourceKey == key, token)) continue;
            var own = await context.Users.Where(user => user.Id == item.Person.UserId && !user.IsDisabled).ToListAsync(token);
            if (own.Count == 0) continue;
            // The kind of check and the result stay with HR.
            alerts.Stage($"You have a medical check due on {ShiftRules.Day(item.Last.NextDueOn!.Value)}. Ask HR where and when to go.", NotificationType.OwnMedicalCheckDue, users: own, sourceKey: key);
            sent++;
        }
        return sent;
    }

    /// <summary>Reminds HR, weekly, of people whose last day has passed while their record and sign-in are still open.</summary>
    public async Task<int> RemindLeavers(DateTime now, CancellationToken token = default)
    {
        var today = DateTime.SpecifyKind(now.Date, DateTimeKind.Utc);
        var late = await context.LeaverCases.AsNoTracking().Where(item => item.Status == LeaverStatus.Open && item.LastDay < today)
            .Select(item => new { item.Id, item.LastDay, Name = item.Employee.FirstName + " " + item.Employee.LastName, item.Employee.UserId, item.Employee.DepartmentId }).ToListAsync(token);
        if (late.Count == 0) return 0;
        var people = await PermissionHolders.Query(context, [PermissionKeys.CanCompleteLeaver]).ToListAsync(token);
        var mayTell = await new AlertDepartments(context).MayTell(token);
        var sent = 0;
        foreach (var item in late)
        {
            var key = $"leaver-open:{item.Id}:{item.LastDay:yyyyMMdd}:{(int)(today - item.LastDay).TotalDays / 7}";
            if (await context.Set<AlertDispatchRequest>().AnyAsync(a => a.SourceKey == key, token)) continue;
            var to = people.Where(user => user.Id != item.UserId && mayTell(user, item.DepartmentId)).ToList();
            if (to.Count == 0) continue;
            alerts.Stage($"{item.Name}'s last day was {ShiftRules.Day(item.LastDay)}, and they can still sign in. Complete the leaver record.", NotificationType.Leaver,
                users: to, sourceKey: key, relatedEntityType: nameof(LeaverCase), relatedEntityId: item.Id, relatedEntityName: item.Name, relatedEntityStatus: "Late");
            sent++;
        }
        return sent;
    }

    private const int DaysToDecideLeave = 30;

    /// <summary>
    /// Closes leave requests nobody decided within 30 days after the leave ended, and gives the days back. Leave may be recorded
    /// after the fact, so the time also runs from the day it was requested. Decided requests keep their status.
    /// </summary>
    public async Task<int> ExpireLeaveRequests(DateTime now, CancellationToken token = default)
    {
        var limit = DateTime.SpecifyKind(now.Date.AddDays(-DaysToDecideLeave), DateTimeKind.Utc);
        var late = await context.LeaveRequests
            .Where(l => (l.LeaveStatus == LeaveStatus.Pending || l.LeaveStatus == LeaveStatus.Reapplied) && l.EndDate < limit
                && l.CreatedAt < limit && (l.UpdatedAt == null || l.UpdatedAt < limit))
            .ToListAsync(token);
        var ledger = new LeaveLedger(context);
        foreach (var request in late)
        {
            request.LeaveStatus = LeaveStatus.Expired;
            await ledger.Settle(request, "Not decided in time", now, token);
        }
        await context.SaveChangesAsync(token);
        return late.Count;
    }

    /// <summary>
    /// Counts the days of current and coming leave again, so a public holiday announced after the request, or a change to the
    /// company's working days, gives back or takes the right days.
    /// </summary>
    public async Task<int> RecountLeave(DateTime now, CancellationToken token = default)
    {
        var today = DateTime.SpecifyKind(now.Date, DateTimeKind.Utc);
        var open = await context.LeaveRequests
            .Where(l => l.EndDate >= today && (l.RequestCategory == RequestCategory.LeaveRequest || l.RequestCategory == RequestCategory.AbsenceRequest)
                && (l.LeaveStatus == LeaveStatus.Pending || l.LeaveStatus == LeaveStatus.Reapplied || l.LeaveStatus == LeaveStatus.Approved))
            .ToListAsync(token);
        if (open.Count == 0) return 0;

        var (policy, calendar, ledger) = (await LeavePolicy.Load(context, token), await LeaveCalendar.Load(context, token), new LeaveLedger(context));
        var changed = 0;
        foreach (var request in open.Where(l => (l.PaidDays ?? 0) + (l.UnpaidDays ?? 0) != calendar.Days(l.StartDate, l.EndDate).Count()))
        {
            await ledger.Settle(request, "Holidays or working days changed", policy, calendar, now, token);
            changed++;
        }
        return changed;
    }

    /// <summary>Starts a new leave year, gives the days that are due and ends carried days whose time is up.</summary>
    public async Task<int> GiveLeave(DateTime now, CancellationToken token = default) =>
        await new LeaveLedger(context).Give(await context.Employees.Where(e => e.Status == EmployeeStatus.Active).ToListAsync(token), now, token);

    /// <summary>Expires approved staff requisitions once the date the people were needed by has passed.</summary>
    public async Task<int> ExpireStaffRequisitions(DateTime now, CancellationToken token = default)
    {
        var today = now.Date;
        var expired = await context.StaffRequisitions
            .Where(r => r.StaffRequisitionStatus == StaffRequisitionStatus.Approved && r.RequestUrgency < today)
            .ToListAsync(token);
        foreach (var requisition in expired) requisition.StaffRequisitionStatus = StaffRequisitionStatus.Expired;
        await context.SaveChangesAsync(token);
        return expired.Count;
    }

    /// <summary>
    /// Reminds the people holding a leave, overtime, staff requisition or payroll approval past the workflow's escalation time,
    /// once when it becomes late and weekly after that. It never approves anything: an approval is a person's decision.
    /// </summary>
    public async Task<int> RemindLateApprovals(DateTime now, CancellationToken token = default)
    {
        var leave = await context.LeaveRequestApprovals.AsNoTracking()
            .Where(a => a.Status == ApprovalStatus.Pending && a.ActivatedAt != null
                && (a.LeaveRequest.LeaveStatus == LeaveStatus.Pending || a.LeaveRequest.LeaveStatus == LeaveStatus.Reapplied))
            .Select(a => new Waiting(a.Id, a.UserId, a.RoleId, a.ActivatedAt!.Value, a.Approval.EscalationDuration,
                a.LeaveRequestId, null, a.LeaveRequest.Employee.DepartmentId))
            .ToListAsync(token);
        var overtime = await context.OvertimeRequestApprovals.AsNoTracking()
            .Where(a => a.Status == ApprovalStatus.Pending && a.ActivatedAt != null && a.LeaveRequest.Status == OvertimeStatus.Pending)
            .Select(a => new Waiting(a.Id, a.UserId, a.RoleId, a.ActivatedAt!.Value, a.Approval.EscalationDuration,
                a.OvertimeRequestId, a.LeaveRequest.Code, a.LeaveRequest.DepartmentId))
            .ToListAsync(token);
        var staff = await context.StaffRequisitionApprovals.AsNoTracking()
            .Where(a => a.Status == ApprovalStatus.Pending && a.ActivatedAt != null
                && (a.StaffRequisition.StaffRequisitionStatus == StaffRequisitionStatus.New
                    || a.StaffRequisition.StaffRequisitionStatus == StaffRequisitionStatus.Pending))
            .Select(a => new Waiting(a.Id, a.UserId, a.RoleId, a.ActivatedAt!.Value, a.Approval.EscalationDuration,
                a.StaffRequisitionId, null, a.StaffRequisition.DepartmentId))
            .ToListAsync(token);

        var payroll = await context.PayrollRunApprovals.AsNoTracking()
            .Where(a => a.Status == ApprovalStatus.Pending && a.ActivatedAt != null && a.PayrollRun.Status == PayrollRunStatus.PendingApproval)
            .Select(a => new Waiting(a.Id, a.UserId, a.RoleId, a.ActivatedAt!.Value, a.Approval.EscalationDuration, a.PayrollRunId, null, null))
            .ToListAsync(token);

        return await Remind(leave, nameof(LeaveRequest), "A leave request", NotificationType.LeaveRequest, now, token)
            + await Remind(overtime, nameof(OvertimeRequest), "An overtime request", NotificationType.OvertimeRequest, now, token)
            + await Remind(staff, nameof(StaffRequisition), "A staff requisition", NotificationType.StaffRequest, now, token)
            + await Remind(payroll, nameof(PayrollRun), "A payroll run", NotificationType.PayrollApproval, now, token);
    }

    private async Task<int> Remind(List<Waiting> waiting, string modelType, string label, NotificationType type, DateTime now,
        CancellationToken token)
    {
        var sent = 0;
        foreach (var item in waiting.Where(w => w.Allowed > TimeSpan.Zero && w.Since + w.Allowed <= now))
        {
            var week = (int)((now - item.Since - item.Allowed).TotalDays / 7);
            var key = $"late-approval:{item.Id}:{week}";
            if (await context.Set<AlertDispatchRequest>().AnyAsync(a => a.SourceKey == key, token)) continue;

            var holders = await Holders(item, token);
            if (holders.Count == 0) continue;

            var days = (int)(now - item.Since).TotalDays;
            var code = string.IsNullOrWhiteSpace(item.Code) ? "" : $" {item.Code}";
            alerts.Stage($"{label}{code} has waited {(days < 1 ? "less than a day" : days == 1 ? "1 day" : $"{days} days")} for your approval.",
                type, users: holders, sourceKey: key, relatedEntityType: modelType, relatedEntityId: item.ModelId,
                relatedEntityCode: item.Code, relatedEntityStatus: "Late");
            sent++;
        }
        return sent;
    }

    /// <summary>Who may decide the stage: the named person, or the role's members. Production members act only in their own department.</summary>
    private Task<List<User>> Holders(Waiting item, CancellationToken token) =>
        item.UserId is { } userId
            ? context.Users.Where(u => u.Id == userId && !u.IsDisabled).ToListAsync(token)
            : context.Users
                .Where(u => !u.IsDisabled && context.UserRoles.Any(r => r.UserId == u.Id && r.RoleId == item.RoleId)
                    && (item.DepartmentId == null || u.DepartmentId == item.DepartmentId
                        || !context.Departments.Any(d => d.Id == u.DepartmentId && d.Type == DepartmentType.Production)))
                .ToListAsync(token);

    private sealed record Waiting(Guid Id, Guid? UserId, Guid? RoleId, DateTime Since, TimeSpan Allowed, Guid ModelId, string Code, Guid? DepartmentId);
}
