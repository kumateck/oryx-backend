using APP.Services.Hr;
using APP.Services.NotificationService;
using APP.Utils;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.ShiftAssignments;
using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.ShiftSchedules;
using DOMAIN.Entities.ShiftSwaps;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>Staff see only their own published shifts, and a swap needs the colleague and then a supervisor.</summary>
public sealed partial class ShiftRosterTests
{
    private static Task<ShiftAssignment> ShiftOf(World w, Employee person, DateTime day) =>
        w.Db.ShiftAssignments.AsNoTracking().SingleAsync(item => item.EmployeeId == person.Id && item.ScheduleDate == day);

    private static CreateShiftSwapRequest Ask(ShiftAssignment shift, Employee colleague, ShiftAssignment? back = null) =>
        new() { ShiftAssignmentId = shift.Id, ColleagueId = colleague.Id, ReturnAssignmentId = back?.Id, Reason = "Family event" };

    private static async Task<(Guid Ama, Guid Kofi, Guid Supervisor)> Logins(World w)
    {
        var supervisor = await w.User(w.Department.Id, PermissionKeys.CanApproveShiftSwap);
        await TestWorkflow.Set(w.Db, nameof(ShiftSwapRequest), supervisor);
        return (await w.Login(w.Ama), await w.Login(w.Kofi), supervisor);
    }

    [Fact]
    public async Task Staff_see_their_own_shifts_once_published_and_nobody_elses()
    {
        await using var w = await World.Create();
        var (ama, _, _) = await Logins(w);
        var draft = await w.Schedule(ScheduleFrequency.Week, w.Morning);
        await w.Assign(draft, w.Morning, w.Ama, w.Kofi);

        w.Actor.UserId = ama;
        Assert.Empty((await w.Swaps.GetMyShifts(w.Monday, w.Monday.AddDays(6))).Value.Shifts);
        w.Actor.UserId = w.Planner;
        await SetRules(w, approval: false);
        Assert.True((await w.Repo.SubmitRoster(draft, NoComment)).IsSuccess);

        w.Actor.UserId = ama;
        var mine = (await w.Swaps.GetMyShifts(w.Monday, w.Monday.AddDays(6))).Value;
        Assert.Equal((true, 5), (mine.IsEmployee, mine.Shifts.Count));
        var ids = await w.Db.ShiftAssignments.Where(item => item.EmployeeId == w.Ama.Id).Select(item => item.Id).ToListAsync();
        Assert.All(mine.Shifts, shift => Assert.Contains(shift.Id, ids));

        w.Actor.UserId = w.Planner;
        Assert.False((await w.Swaps.GetMyShifts(null, null)).Value.IsEmployee);
        Assert.Equal("MyShifts.Dates", (await w.Swaps.GetMyShifts(w.Monday, w.Monday.AddDays(200))).Error.Code);
    }

    [Fact]
    public async Task A_colleague_agrees_a_supervisor_approves_and_the_roster_changes()
    {
        await using var w = await World.Create();
        var (ama, kofi, supervisor) = await Logins(w);
        var schedule = await Published(w, w.Ama);
        var shift = await ShiftOf(w, w.Ama, w.Monday);

        w.Actor.UserId = ama;
        var id = (await w.Swaps.RequestSwap(Ask(shift, w.Kofi))).Value;
        Assert.Equal([kofi], w.Sent[^1].To);
        Assert.Equal("ShiftSwap.Pending", (await w.Swaps.RequestSwap(Ask(shift, w.Kofi))).Error.Code);
        Assert.Equal("ShiftSwap.NotFound", (await w.Swaps.AcceptSwap(id)).Error.Code);
        Assert.True((await w.Swaps.GetMyShifts(w.Monday, w.Monday)).Value.Shifts.Single().SwapPending);

        w.Actor.UserId = supervisor;
        Assert.Equal("ShiftSwap.AwaitingColleague", (await w.Swaps.ApproveSwap(id, null)).Error.Code);
        w.Actor.UserId = kofi;
        Assert.True((await w.Swaps.AcceptSwap(id)).IsSuccess);
        Assert.Equal([supervisor], w.Sent[^1].To);
        Assert.Equal("ShiftSwap.Own", (await w.Swaps.ApproveSwap(id, null)).Error.Code);

        w.Actor.UserId = await w.User(w.Other.Id, PermissionKeys.CanApproveShiftSwap);
        Assert.Equal("ShiftSwap.OtherDepartment", (await w.Swaps.ApproveSwap(id, null)).Error.Code);
        Assert.Empty((await w.Swaps.GetSwaps(1, 10, null)).Value.Data);

        w.Actor.UserId = supervisor;
        Assert.Equal(id, Assert.Single((await w.Swaps.GetSwaps(1, 10, ShiftSwapStatus.AwaitingApproval)).Value.Data).Id);
        Assert.True((await w.Swaps.ApproveSwap(id, "Fine")).IsSuccess);
        Assert.Equal(w.Monday, Assert.Single(await w.DaysOf(w.Kofi)));
        var swapped = (await w.Repo.GetRoster(schedule)).Value.History.Single(item => item.Kind == RosterEventKind.Swapped);
        Assert.Equal((2, 1, 1), (swapped.Version, swapped.ShiftsAdded, swapped.ShiftsRemoved));
        Assert.Equal("ShiftSwap.Decided", (await w.Swaps.RejectSwap(id, "Late")).Error.Code);
    }

    [Fact]
    public async Task With_no_approval_document_the_swap_happens_when_the_colleague_agrees()
    {
        await using var w = await World.Create();
        var (ama, kofi) = (await w.Login(w.Ama), await w.Login(w.Kofi));
        await Published(w, w.Ama);
        w.Actor.UserId = ama;
        var id = (await w.Swaps.RequestSwap(Ask(await ShiftOf(w, w.Ama, w.Monday), w.Kofi))).Value;
        w.Actor.UserId = kofi;
        Assert.True((await w.Swaps.AcceptSwap(id)).IsSuccess);
        Assert.Equal(w.Monday, Assert.Single(await w.DaysOf(w.Kofi)));
        var swap = await w.Db.ShiftSwapRequests.SingleAsync();
        Assert.Equal((ShiftSwapStatus.Approved, null), (swap.Status, swap.DecidedById));
    }

    [Fact]
    public async Task An_exchange_moves_both_shifts_and_is_checked_without_them()
    {
        await using var w = await World.Create();
        var (ama, kofi, supervisor) = await Logins(w);
        var schedule = await Published(w, w.Ama);
        // Kofi works Saturday, which Ama can take only because her Monday is given up in the same step.
        await w.Save(schedule, w.EveryDay, w.Kofi, w.Monday.AddDays(5));
        var (shift, back) = (await ShiftOf(w, w.Ama, w.Monday), await ShiftOf(w, w.Kofi, w.Monday.AddDays(5)));

        w.Actor.UserId = ama;
        Assert.Equal(back.Id, Assert.Single((await w.Swaps.GetColleagueShifts(shift.Id, w.Kofi.Id)).Value).Id);
        var asked = await w.Swaps.RequestSwap(Ask(shift, w.Kofi, back));
        Assert.True(asked.IsSuccess, asked.Error?.Description);
        w.Actor.UserId = kofi;
        Assert.True((await w.Swaps.AcceptSwap(asked.Value)).IsSuccess);
        w.Actor.UserId = supervisor;
        Assert.True((await w.Swaps.ApproveSwap(asked.Value, null)).IsSuccess);
        Assert.Contains(w.Monday.AddDays(5), await w.DaysOf(w.Ama));
        Assert.Equal([w.Monday], await w.DaysOf(w.Kofi));
    }

    [Fact]
    public async Task A_colleague_who_cannot_work_it_is_refused_without_saying_why()
    {
        await using var w = await World.Create();
        var (ama, _, _) = await Logins(w);
        await Published(w, w.Ama);
        await w.Leave(w.Kofi, w.Monday, w.Monday);
        var shift = await ShiftOf(w, w.Ama, w.Monday);

        w.Actor.UserId = ama;
        var colleague = Assert.Single((await w.Swaps.GetColleagues(shift.Id)).Value);
        Assert.Equal((w.Kofi.Id, false), (colleague.EmployeeId, colleague.Available));
        Assert.Equal("ShiftSwap.ColleagueUnavailable", (await w.Swaps.RequestSwap(Ask(shift, w.Kofi))).Error.Code);
        var tuesday = await ShiftOf(w, w.Ama, w.Monday.AddDays(1));
        Assert.True((await w.Swaps.RequestSwap(Ask(tuesday, w.Kofi))).IsSuccess);
    }

    [Fact]
    public async Task A_shift_that_changed_since_the_request_is_not_swapped()
    {
        await using var w = await World.Create();
        var (ama, kofi, supervisor) = await Logins(w);
        await Published(w, w.Ama);
        var shift = await ShiftOf(w, w.Ama, w.Monday);
        w.Actor.UserId = ama;
        var id = (await w.Swaps.RequestSwap(Ask(shift, w.Kofi))).Value;
        w.Actor.UserId = kofi;
        Assert.True((await w.Swaps.AcceptSwap(id)).IsSuccess);

        (await w.Db.ShiftAssignments.SingleAsync(item => item.Id == shift.Id)).ShiftTypeId = w.Night.Id;
        await w.Db.SaveChangesAsync();
        w.Actor.UserId = supervisor;
        Assert.Equal("ShiftSwap.Changed", (await w.Swaps.ApproveSwap(id, null)).Error.Code);
        Assert.Equal("ShiftSwap.Comment", (await w.Swaps.RejectSwap(id, "")).Error.Code);
        Assert.True((await w.Swaps.RejectSwap(id, "The shift moved to nights")).IsSuccess);
    }

    [Fact]
    public async Task Requests_can_be_declined_or_cancelled_and_expire_with_the_shift()
    {
        await using var w = await World.Create();
        var (ama, kofi, _) = await Logins(w);
        await Published(w, w.Ama);
        var shift = await ShiftOf(w, w.Ama, w.Monday);
        async Task<Guid> Request()
        {
            w.Actor.UserId = ama;
            return (await w.Swaps.RequestSwap(Ask(shift, w.Kofi))).Value;
        }

        var declined = await Request();
        w.Actor.UserId = kofi;
        Assert.Equal("ShiftSwap.NotFound", (await w.Swaps.CancelSwap(declined)).Error.Code);
        Assert.True((await w.Swaps.DeclineSwap(declined)).IsSuccess);
        Assert.True((await w.Swaps.CancelSwap(await Request())).IsSuccess);
        var left = await Request();
        var jobs = new HrDailyJobs(w.Db, new AlertRequestStager(w.Db));
        Assert.Equal(0, await jobs.ExpireShiftSwaps(w.Monday.AddHours(5)));
        Assert.Equal(1, await jobs.ExpireShiftSwaps(w.Monday.AddDays(1)));
        Assert.Equal(ShiftSwapStatus.Expired, (await w.Db.ShiftSwapRequests.SingleAsync(item => item.Id == left)).Status);
    }

    [Fact]
    public async Task A_planner_exchanges_two_peoples_shifts_whether_or_not_they_have_accounts()
    {
        await using var w = await World.Create();
        var schedule = await w.Schedule(ScheduleFrequency.Week, w.Morning);
        await w.Save(schedule, w.Morning, w.Ama, w.Monday);
        await w.Save(schedule, w.Morning, w.Kofi, w.Monday.AddDays(1));
        SwapShiftRequest Exchange(DateTime back) => new()
        {
            ShiftScheduleId = schedule, ShiftTypeId = w.Morning.Id, ShiftCategoryId = w.Category.Id, EmployeeId = w.Ama.Id, NewEmployeeId = w.Kofi.Id, ScheduleDate = w.Monday,
            Return = new ReturnShift { ShiftTypeId = w.Morning.Id, ShiftCategoryId = w.Category.Id, ScheduleDate = back }, Reason = "Asked for by both",
        };
        Assert.Equal("ShiftAssignment.ReturnNotFound", (await w.Repo.SwapShift(Exchange(w.Monday.AddDays(2)))).Error.Code);
        Assert.True((await w.Repo.SwapShift(Exchange(w.Monday.AddDays(1)))).IsSuccess);
        Assert.Equal([w.Monday.AddDays(1)], await w.DaysOf(w.Ama));
        Assert.Equal([w.Monday], await w.DaysOf(w.Kofi));

        // Both are still checked: Kofi now has Monday and cannot take a second shift that day.
        await w.Save(schedule, w.Morning, w.Ama, w.Monday);
        Assert.Equal("ShiftAssignment.SameShift", (await w.Repo.SwapShift(Exchange(w.Monday))).Error.Code);
    }

    [Theory]
    [InlineData(ShiftSwapRule.SupervisorOnly, true)]
    [InlineData(ShiftSwapRule.NotAllowed, false)]
    public async Task The_rules_decide_who_may_swap(ShiftSwapRule rule, bool supervisorMay)
    {
        await using var w = await World.Create();
        var (ama, _, _) = await Logins(w);
        var published = await Published(w, w.Ama);
        await SetRules(w, swaps: rule);
        w.Actor.UserId = ama;
        Assert.Equal("ShiftSwap.NotAllowed", (await w.Swaps.RequestSwap(Ask(await ShiftOf(w, w.Ama, w.Monday), w.Kofi))).Error.Code);

        w.Actor.UserId = await w.User(w.Department.Id, PermissionKeys.CanChangePublishedShiftRoster);
        Assert.Equal(supervisorMay, (await w.Repo.SwapShift(new SwapShiftRequest
        {
            ShiftScheduleId = published, ShiftTypeId = w.Morning.Id, ShiftCategoryId = w.Category.Id, EmployeeId = w.Ama.Id, NewEmployeeId = w.Kofi.Id, ScheduleDate = w.Monday, Reason = "Cover",
        })).IsSuccess);
    }
}
