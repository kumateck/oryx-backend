using APP.Repository;
using APP.Services.Hr;
using APP.Services.NotificationService;
using APP.Utils;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.ShiftAssignments;
using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.ShiftSchedules;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>A roster is submitted by one person, published by another, and changed after that only with a reason.</summary>
public sealed partial class ShiftRosterTests
{
    private static readonly RosterDecisionRequest NoComment = new();
    private static RosterDecisionRequest Because(string reason) => new() { Reason = reason };

    private static Task SetRules(World w, bool approval = true, ShiftSwapRule swaps = ShiftSwapRule.StaffAsk) =>
        new ShiftRosterRulesRepository(w.Db).UpdateRules(new ShiftRosterRulesDto { ApprovalRequired = approval, NoticeDays = 14, Swaps = swaps });

    /// <summary>A published roster with these people on mornings for a week. The planner stays signed in.</summary>
    private static async Task<Guid> Published(World w, params Employee[] people)
    {
        var schedule = await w.Schedule(ScheduleFrequency.Week, w.Morning, w.Night);
        Assert.True((await w.Assign(schedule, w.Morning, people)).IsSuccess);
        await SetRules(w, approval: false);
        Assert.True((await w.Repo.SubmitRoster(schedule, NoComment)).IsSuccess);
        await SetRules(w);
        return schedule;
    }

    [Fact]
    public async Task A_second_person_publishes_and_whoever_prepared_it_cannot()
    {
        await using var w = await World.Create();
        var staff = await w.Login(w.Ama);
        var approver = await w.User(w.Department.Id, PermissionKeys.CanApproveShiftRoster);
        await TestWorkflow.Set(w.Db, nameof(ShiftSchedule), approver);
        var schedule = await w.Schedule(ScheduleFrequency.Week, w.Morning);
        Assert.Equal("ShiftRoster.Empty", (await w.Repo.SubmitRoster(schedule, NoComment)).Error.Code);
        Assert.True((await w.Assign(schedule, w.Morning, w.Ama)).IsSuccess);
        Assert.Empty(w.Sent);

        Assert.True((await w.Repo.SubmitRoster(schedule, NoComment)).IsSuccess);
        Assert.Equal([approver], Assert.Single(w.Sent).To);
        Assert.Equal("ShiftRoster.Submitted", (await w.Assign(schedule, w.Morning, w.Kofi)).Error.Code);
        Assert.Equal("ShiftRoster.PreparedIt", (await w.Repo.ApproveRoster(schedule, NoComment)).Error.Code);
        Assert.NotNull((await w.Repo.GetRoster(schedule)).Value.ApprovalBlock);

        w.Actor.UserId = approver;
        Assert.Null((await w.Repo.GetRoster(schedule)).Value.ApprovalBlock);
        Assert.True((await w.Repo.ApproveRoster(schedule, NoComment)).IsSuccess);
        Assert.Equal([staff], w.Sent[^1].To);
        var roster = (await w.Repo.GetRoster(schedule)).Value;
        Assert.Equal((RosterStatus.Published, 1), (roster.Status, roster.Version));
        Assert.Equal([RosterEventKind.Planned, RosterEventKind.Submitted, RosterEventKind.Published], roster.History.Select(item => item.Kind).Order());
        Assert.Equal("ShiftRoster.NotSubmitted", (await w.Repo.ApproveRoster(schedule, NoComment)).Error.Code);
    }

    [Fact]
    public async Task Whoever_prepared_a_roster_publishes_it_when_the_workflow_names_them()
    {
        await using var w = await World.Create();
        await TestWorkflow.Set(w.Db, nameof(ShiftSchedule), w.Actor.UserId!.Value);
        var schedule = await w.Schedule(ScheduleFrequency.Week, w.Morning);
        Assert.True((await w.Assign(schedule, w.Morning, w.Ama)).IsSuccess);
        Assert.True((await w.Repo.SubmitRoster(schedule, NoComment)).IsSuccess);
        Assert.Null((await w.Repo.GetRoster(schedule)).Value.ApprovalBlock);
        // The stage is theirs, but the permission is still needed.
        var keys = await APP.Services.Authorization.CurrentPermissionSet.Load(w.Db, w.Actor.UserId.Value);
        if (!keys.Contains(PermissionKeys.CanApproveShiftRoster))
        {
            Assert.Equal("Approval.Permission", (await w.Repo.ApproveRoster(schedule, NoComment)).Error.Code);
            await SharedDensityTransferTests.Grant(w.Db, w.Actor.UserId.Value, PermissionKeys.CanApproveShiftRoster);
        }
        var approved = await w.Repo.ApproveRoster(schedule, NoComment);
        Assert.True(approved.IsSuccess, approved.IsSuccess ? "" : approved.Error.ToString());
        Assert.Equal(RosterStatus.Published, (await w.Repo.GetRoster(schedule)).Value.Status);
    }

    [Fact]
    public async Task With_no_approval_document_the_system_publishes_the_roster()
    {
        await using var w = await World.Create();
        var staff = await w.Login(w.Ama);
        var schedule = await w.Schedule(ScheduleFrequency.Week, w.Morning);
        Assert.True((await w.Assign(schedule, w.Morning, w.Ama)).IsSuccess);
        Assert.False((await w.Repo.GetRoster(schedule)).Value.ApprovalRequired);
        Assert.True((await w.Repo.SubmitRoster(schedule, NoComment)).IsSuccess);
        Assert.Equal(RosterStatus.Published, (await w.Repo.GetRoster(schedule)).Value.Status);
        Assert.Equal([staff], w.Sent[^1].To);
        Assert.Null((await w.Db.ApprovalActionLogs.SingleAsync()).UserId);
    }

    [Fact]
    public async Task A_returned_roster_goes_back_with_its_reason_and_can_be_sent_again()
    {
        await using var w = await World.Create();
        var approver = await w.User(w.Department.Id, PermissionKeys.CanApproveShiftRoster);
        await TestWorkflow.Set(w.Db, nameof(ShiftSchedule), approver);
        var schedule = await w.Schedule(ScheduleFrequency.Week, w.Morning);
        await w.Assign(schedule, w.Morning, w.Ama);
        await w.Repo.SubmitRoster(schedule, NoComment);

        w.Actor.UserId = approver;
        Assert.Equal("ShiftRoster.Reason", (await w.Repo.ReturnRoster(schedule, Because(" "))).Error.Code);
        Assert.True((await w.Repo.ReturnRoster(schedule, Because("Nobody covers Friday"))).IsSuccess);
        Assert.Contains("Nobody covers Friday", w.Sent[^1].Message);
        Assert.Equal([w.Planner], w.Sent[^1].To);

        w.Actor.UserId = w.Planner;
        Assert.True((await w.Assign(schedule, w.Morning, w.Kofi)).IsSuccess);
        Assert.True((await w.Repo.SubmitRoster(schedule, NoComment)).IsSuccess);
        Assert.True((await w.Repo.WithdrawRoster(schedule)).IsSuccess);
        Assert.Equal(RosterStatus.Draft, (await w.Repo.GetRoster(schedule)).Value.Status);
    }

    [Fact]
    public async Task A_published_roster_changes_only_with_the_key_and_a_reason_and_keeps_what_changed()
    {
        await using var w = await World.Create();
        var kofi = await w.Login(w.Kofi);
        var schedule = await Published(w, w.Ama);
        Assert.Equal("ShiftRoster.Published", (await w.Assign(schedule, w.Morning, w.Kofi)).Error.Code);
        Assert.Equal("ShiftRoster.Published", (await w.Swap(schedule, w.Morning, w.Ama, w.Kofi, w.Monday)).Error.Code);
        Assert.Equal("ShiftRoster.Published", (await w.Repo.DeleteShiftSchedule(schedule, w.Planner, "Not needed")).Error.Code);

        w.Actor.UserId = await w.User(w.Department.Id, PermissionKeys.CanChangePublishedShiftRoster);
        var request = new SwapShiftRequest { ShiftScheduleId = schedule, ShiftTypeId = w.Morning.Id, ShiftCategoryId = w.Category.Id, EmployeeId = w.Ama.Id, NewEmployeeId = w.Kofi.Id, ScheduleDate = w.Monday };
        Assert.Equal("ShiftRoster.Reason", (await w.Repo.SwapShift(request)).Error.Code);
        request.Reason = "Ama is at a hearing";
        Assert.True((await w.Repo.SwapShift(request)).IsSuccess);

        var roster = (await w.Repo.GetRoster(schedule)).Value;
        Assert.Equal((RosterStatus.Published, 2), (roster.Status, roster.Version));
        var change = roster.History.Single(item => item.Kind == RosterEventKind.Changed);
        Assert.Equal(("Ama is at a hearing", 1, 1), (change.Reason, change.ShiftsAdded, change.ShiftsRemoved));
        Assert.Equal([("Ama Test", false), ("Kofi Test", true)], change.Changes.Select(item => (item.Name, item.Added)).Order());
        Assert.Equal([kofi], w.Sent[^1].To);
    }

    [Fact]
    public async Task Leave_approved_after_rostering_stops_the_submission_and_is_named()
    {
        await using var w = await World.Create();
        var schedule = await w.Schedule(ScheduleFrequency.Week, w.Morning);
        await w.Assign(schedule, w.Morning, w.Ama, w.Kofi);
        await w.Leave(w.Ama, w.Monday.AddDays(1), w.Monday.AddDays(1));

        var conflict = Assert.Single((await w.Repo.GetRoster(schedule)).Value.Conflicts);
        Assert.Equal("Ama Test", conflict.Name);
        var refused = (await w.Repo.SubmitRoster(schedule, NoComment)).Error;
        Assert.Equal("ShiftRoster.Conflicts", refused.Code);
        Assert.Contains("Ama Test", refused.Description);
    }

    [Fact]
    public async Task A_planner_works_only_on_their_own_department_unless_the_role_covers_all()
    {
        await using var w = await World.Create();
        var schedule = await w.Schedule(ScheduleFrequency.Week, w.Morning);
        var (own, other) = (await w.User(w.Department.Id), await w.User(w.Other.Id));

        w.Actor.UserId = other;
        Assert.Equal("ShiftSchedule.OtherDepartment", (await w.Assign(schedule, w.Morning, w.Ama)).Error.Code);
        Assert.Equal("ShiftSchedule.OtherDepartment", (await w.Repo.GetShiftSchedule(schedule)).Error.Code);
        Assert.Equal("ShiftSchedule.OtherDepartment", (await w.Repo.GetRoster(schedule)).Error.Code);
        Assert.Empty((await w.Repo.GetShiftSchedules(1, 10, null, null, null)).Value.Data);

        w.Actor.UserId = own;
        Assert.True((await w.Assign(schedule, w.Morning, w.Ama)).IsSuccess);
        Assert.Single((await w.Repo.GetShiftSchedules(1, 10, null, null, null)).Value.Data);
    }

    [Fact]
    public async Task The_roster_rules_start_with_safe_defaults_and_refuse_impossible_notice()
    {
        await using var w = await World.Create();
        var repository = new ShiftRosterRulesRepository(w.Db);
        var rules = (await repository.GetRules()).Value;
        Assert.Equal((true, 14, ShiftSwapRule.StaffAsk), (rules.ApprovalRequired, rules.NoticeDays, rules.Swaps));
        rules.NoticeDays = -1;
        Assert.Equal("ShiftRosterRules.Notice", (await repository.UpdateRules(rules)).Error.Code);
        rules.NoticeDays = 7;
        Assert.True((await repository.UpdateRules(rules)).IsSuccess);
        Assert.True((await repository.UpdateRules(rules)).IsSuccess);
        Assert.Equal(7, (await w.Db.ShiftRosterRules.SingleAsync()).NoticeDays);
    }

    [Fact]
    public async Task An_unpublished_roster_is_reminded_once_a_week_as_its_notice_date_nears()
    {
        await using var w = await World.Create();
        var submitter = await w.User(w.Department.Id, PermissionKeys.CanSubmitShiftRoster);
        await w.Schedule(ScheduleFrequency.Week, w.Morning);
        var jobs = new HrDailyJobs(w.Db, new AlertRequestStager(w.Db));
        async Task<int> Run(DateTime day)
        {
            var sent = await jobs.RemindUnpublishedRosters(day);
            await w.Db.SaveChangesAsync();
            return sent;
        }

        Assert.Equal(0, await Run(w.Monday.AddDays(-18)));
        Assert.Equal(1, await Run(w.Monday.AddDays(-17)));
        Assert.Equal(0, await Run(w.Monday.AddDays(-16)));
        Assert.Equal(1, await Run(w.Monday.AddDays(-10)));
        Assert.All(await w.Db.Set<AlertDispatchRequest>().ToListAsync(), item => Assert.Equal([submitter], item.AssignedUserIds));
    }
}
