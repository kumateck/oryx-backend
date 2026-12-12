using APP.Services.Leave;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.LeaveRequests;
using DOMAIN.Entities.LeaveTypes;
using DOMAIN.Entities.OvertimeRequests;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;

namespace APP.Tests.Repository;

public sealed class LeaveAndOvertimeRuleTests
{
    private static readonly DateTime Monday = new(2026, 11, 2, 0, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("1:30 PM", "3:00 PM", 1.5)]
    [InlineData("10:00 PM", "2:00 AM", 4)]
    [InlineData("6:00 PM", "6:00 AM", 12)]
    [InlineData("8:00 AM", "8:20 AM", 0.33)]
    [InlineData("8:00 AM", "8:00 AM", 0)]
    [InlineData("late", "8:00 AM", 0)]
    public void Overtime_counts_part_hours_and_runs_past_midnight(string start, string end, double hours) =>
        Assert.Equal((decimal)hours, OvertimeHours.Between(start, end));

    private static CreateOvertimeRequest Overtime(HrTestWorld w, string start, string end, int day, params Employee[] people) => new()
    {
        Code = Guid.NewGuid().ToString("N")[..8], DepartmentId = w.Department.Id, OvertimeDate = Monday.AddDays(day), StartTime = start, EndTime = end,
        EmployeeIds = people.Select(p => p.Id).ToList(),
    };

    [Fact]
    public async Task Overtime_that_is_empty_or_too_long_or_for_someone_who_left_is_refused()
    {
        await using var w = new HrTestWorld();
        var (ama, kofi) = (w.Person("Ama"), w.Person("Kofi"));
        kofi.Status = EmployeeStatus.Inactive;
        await w.Db.SaveChangesAsync();

        async Task<string> Code(CreateOvertimeRequest request) => (await w.Overtime.CreateOvertimeRequest(request)).Error.Code;
        Assert.Equal("OvertimeRequest.NoDuration", await Code(Overtime(w, "6:00 PM", "6:00 PM", 0, ama)));
        Assert.Equal("OvertimeRequest.TooLong", await Code(Overtime(w, "6:00 AM", "7:00 PM", 0, ama)));
        Assert.Equal("OvertimeRequest.InactiveEmployee", await Code(Overtime(w, "6:00 PM", "8:00 PM", 0, ama, kofi)));
        Assert.Equal("OvertimeRequest.NoEmployees", await Code(Overtime(w, "6:00 PM", "8:00 PM", 0)));
        Assert.Empty(w.Db.OvertimeRequests);
    }

    [Fact]
    public async Task A_second_overtime_request_may_not_share_the_date_or_run_into_the_next_one()
    {
        await using var w = new HrTestWorld();
        var ama = w.Person("Ama");
        await w.Db.SaveChangesAsync();
        var first = await w.Overtime.CreateOvertimeRequest(Overtime(w, "10:00 PM", "4:00 AM", 0, ama));
        Assert.True(first.IsSuccess);

        Assert.Equal("OvertimeRequest.DuplicateEntries", (await w.Overtime.CreateOvertimeRequest(Overtime(w, "6:00 AM", "8:00 AM", 0, ama))).Error.Code);
        Assert.Equal("OvertimeRequest.DuplicateEntries", (await w.Overtime.CreateOvertimeRequest(Overtime(w, "3:00 AM", "6:00 AM", 1, ama))).Error.Code);
        Assert.True((await w.Overtime.CreateOvertimeRequest(Overtime(w, "6:00 PM", "8:00 PM", 1, ama))).IsSuccess);

        (await w.Db.OvertimeRequests.SingleAsync(o => o.Id == first.Value)).Status = OvertimeStatus.Rejected;
        await w.Db.SaveChangesAsync();
        Assert.True((await w.Overtime.CreateOvertimeRequest(Overtime(w, "6:00 AM", "8:00 AM", 0, ama))).IsSuccess);
    }

    [Fact]
    public async Task Overtime_is_edited_only_while_pending_and_before_anyone_approved_it()
    {
        await using var w = new HrTestWorld();
        var ama = w.Person("Ama");
        await w.Db.SaveChangesAsync();
        var id = (await w.Overtime.CreateOvertimeRequest(Overtime(w, "6:00 PM", "8:00 PM", 0, ama))).Value;
        Assert.True((await w.Overtime.UpdateOvertimeRequest(id, Overtime(w, "6:00 PM", "9:30 PM", 0, ama))).IsSuccess);
        Assert.Equal(3.5m, (await w.Db.OvertimeRequests.SingleAsync()).TotalHours);

        var stage = new OvertimeRequestApproval { Id = Guid.NewGuid(), OvertimeRequestId = id, ApprovalId = Guid.NewGuid(), Status = ApprovalStatus.Approved };
        w.Db.Add(stage);
        await w.Db.SaveChangesAsync();
        Assert.Equal("OvertimeRequest.PartlyApproved", (await w.Overtime.UpdateOvertimeRequest(id, Overtime(w, "6:00 PM", "7:00 PM", 0, ama))).Error.Code);

        (await w.Db.OvertimeRequests.SingleAsync()).Status = OvertimeStatus.Approved;
        await w.Db.SaveChangesAsync();
        Assert.Equal("OvertimeRequest.InvalidStatus", (await w.Overtime.UpdateOvertimeRequest(id, Overtime(w, "6:00 PM", "7:00 PM", 0, ama))).Error.Code);
    }

    [Fact]
    public async Task A_person_stays_on_every_overtime_request_that_names_them()
    {
        await using var w = new HrTestWorld();
        var (ama, kofi) = (w.Person("Ama"), w.Person("Kofi"));
        await w.Db.SaveChangesAsync();
        var first = (await w.Overtime.CreateOvertimeRequest(Overtime(w, "6:00 PM", "8:00 PM", 0, ama, kofi))).Value;
        var second = (await w.Overtime.CreateOvertimeRequest(Overtime(w, "6:00 PM", "8:00 PM", 1, ama))).Value;
        Assert.True((await w.Overtime.UpdateOvertimeRequest(second, Overtime(w, "6:00 PM", "9:00 PM", 1, ama, kofi))).IsSuccess);
        w.Db.ChangeTracker.Clear();
        var people = await w.Db.OvertimeRequests.OrderBy(o => o.OvertimeDate).Select(o => new { o.Id, Count = o.Employees.Count }).ToListAsync();
        Assert.Equal([(first, 2), (second, 2)], people.Select(o => (o.Id, o.Count)));
    }

    private static async Task<(Employee Ama, LeaveType Annual)> Annual(HrTestWorld w)
    {
        var type = new LeaveType { Id = Guid.NewGuid(), Name = "Annual", IsPaid = true, DeductFromBalance = true, IsActive = true };
        w.Db.Add(type);
        var ama = w.Person("Ama");
        await w.Db.SaveChangesAsync();
        return (ama, type);
    }

    private static CreateLeaveRequest Leave(Employee person, LeaveType type, int from, int to) => new()
    {
        EmployeeId = person.Id, LeaveTypeId = type.Id, StartDate = Monday.AddDays(from), EndDate = Monday.AddDays(to),
        RequestCategory = RequestCategory.LeaveRequest, ContactPerson = "Esi", ContactPersonNumber = "0200000000",
    };

    private static async Task Set(HrTestWorld w, Guid id, LeaveStatus status, bool approved = false, DateTime? recalled = null)
    {
        var row = await w.Db.LeaveRequests.SingleAsync(l => l.Id == id);
        (row.LeaveStatus, row.Approved, row.RecallDate) = (status, approved, recalled);
        await w.Db.SaveChangesAsync();
    }

    [Theory]
    [InlineData(LeaveStatus.Pending, false, true)]
    [InlineData(LeaveStatus.Approved, true, true)]
    [InlineData(LeaveStatus.Reapplied, false, true)]
    [InlineData(LeaveStatus.Expired, true, true)]
    [InlineData(LeaveStatus.Expired, false, false)]
    [InlineData(LeaveStatus.Rejected, false, false)]
    [InlineData(LeaveStatus.Cancelled, false, false)]
    public async Task Only_leave_that_still_stands_holds_its_dates(LeaveStatus status, bool approved, bool holds)
    {
        await using var w = new HrTestWorld();
        var (ama, type) = await Annual(w);
        var first = await w.Leave.CreateLeaveOrAbsenceRequest(Leave(ama, type, 0, 4));
        await Set(w, first.Value, status, approved);

        var second = await w.Leave.CreateLeaveOrAbsenceRequest(Leave(ama, type, 2, 8));
        Assert.Equal(!holds, second.IsSuccess);
        if (holds) Assert.Equal("Request.OverlapsLeave", second.Error.Code);
    }

    [Fact]
    public async Task A_recall_frees_the_days_from_the_recall_date()
    {
        await using var w = new HrTestWorld();
        var (ama, type) = await Annual(w);
        var first = await w.Leave.CreateLeaveOrAbsenceRequest(Leave(ama, type, 0, 11));
        await Set(w, first.Value, LeaveStatus.Recalled, true, Monday.AddDays(7));

        Assert.False((await w.Leave.CreateLeaveOrAbsenceRequest(Leave(ama, type, 4, 8))).IsSuccess);
        Assert.True((await w.Leave.CreateLeaveOrAbsenceRequest(Leave(ama, type, 7, 9))).IsSuccess);
    }

    [Fact]
    public async Task Applying_again_checks_the_new_dates_charges_the_balance_and_restarts_the_approval()
    {
        await using var w = new HrTestWorld();
        var (ama, type) = await Annual(w);
        var other = await w.Leave.CreateLeaveOrAbsenceRequest(Leave(ama, type, 14, 16));
        var id = (await w.Leave.CreateLeaveOrAbsenceRequest(Leave(ama, type, 0, 4))).Value;
        Assert.Equal(12, ama.AnnualLeaveDays);
        Task<Result> Again(int from, int to) =>
            w.Leave.ReapplyLeaveRequest(id, new ReapplyLeaveRequest { NewStartDate = Monday.AddDays(from), NewEndDate = Monday.AddDays(to), Justification = "New dates" });

        Assert.False((await Again(7, 9)).IsSuccess);
        await Set(w, id, LeaveStatus.Rejected);
        w.Db.Add(new LeaveRequestApproval { Id = Guid.NewGuid(), LeaveRequestId = id, ApprovalId = Guid.NewGuid(), Status = ApprovalStatus.Rejected });
        await w.Db.SaveChangesAsync();
        var ledger = new LeaveLedger(w.Db);
        await ledger.Settle(await w.Db.LeaveRequests.SingleAsync(l => l.Id == id), "Request rejected", DateTime.UtcNow);
        Assert.Equal(17, ama.AnnualLeaveDays);
        await ledger.Adjust(ama, -13, "Leaves four days", DateTime.UtcNow);

        Assert.Equal("Request.InvalidDates", (await Again(9, 7)).Error.Code);
        Assert.Equal("Request.OverlapsLeave", (await Again(14, 18)).Error.Code);
        Assert.EndsWith("InsufficientBalance", (await Again(7, 11)).Error.Code);
        Assert.Equal(4, ama.AnnualLeaveDays);

        Assert.True((await Again(7, 9)).IsSuccess);
        var row = await w.Db.LeaveRequests.SingleAsync(l => l.Id == id);
        Assert.Equal((LeaveStatus.Reapplied, 3, Monday.AddDays(7)), (row.LeaveStatus, row.PaidDays, row.StartDate));
        Assert.Equal(1, ama.AnnualLeaveDays);
        Assert.Empty(w.Db.LeaveRequestApprovals);
        Assert.NotEqual(other.Value, id);
    }
}
