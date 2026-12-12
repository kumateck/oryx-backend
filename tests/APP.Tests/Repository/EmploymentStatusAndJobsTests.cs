using APP.Repository;
using APP.Services.Employees;
using APP.Services.Hr;
using APP.Services.NotificationService;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.OvertimeRequests;
using DOMAIN.Entities.Payroll;
using DOMAIN.Entities.Reports;
using DOMAIN.Entities.ShiftSchedules;
using DOMAIN.Entities.StaffRequisitions;
using DOMAIN.Entities.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace APP.Tests.Repository;

public sealed class EmploymentStatusAndJobsTests
{
    private static readonly DateTime Today = HrTestWorld.Today;

    private static Employee Working() => new()
    {
        Status = EmployeeStatus.Active, DateEmployed = Today.AddYears(-2), ActiveStatus = EmployeeActiveStatus.Suspension,
        SuspensionStartDate = Today.AddDays(-5), SuspensionEndDate = Today.AddDays(5),
    };

    private static UpdateEmployeeStatus Leaving(DateTime? exit, EmployeeInactiveStatus? reason = EmployeeInactiveStatus.Resignation) =>
        new() { Status = EmployeeStatus.Inactive, InactiveStatus = reason, ExitDate = exit };

    [Fact]
    public void Leaving_needs_a_reason_and_a_date_that_fits()
    {
        Assert.Equal("Employee.ExitReason", EmploymentStatus.Apply(Working(), Leaving(Today, null), Today).Code);
        Assert.Equal("Employee.ExitDate", EmploymentStatus.Apply(Working(), Leaving(Today.AddDays(1)), Today).Code);
        Assert.Equal("Employee.ExitDate", EmploymentStatus.Apply(Working(), Leaving(Today.AddYears(-3)), Today).Code);

        var person = Working();
        Assert.Null(EmploymentStatus.Apply(person, Leaving(null), Today));
        Assert.Equal((EmployeeStatus.Inactive, Today, null, null), (person.Status, person.ExitDate, person.ActiveStatus, person.SuspensionEndDate));
    }

    [Fact]
    public void Saving_someone_who_left_keeps_the_exit_and_coming_back_clears_it()
    {
        var person = Working();
        EmploymentStatus.Apply(person, Leaving(Today.AddDays(-30)), Today);
        Assert.Null(EmploymentStatus.Apply(person, Leaving(null, null), Today));
        Assert.Equal((Today.AddDays(-30), EmployeeInactiveStatus.Resignation), (person.ExitDate, person.InactiveStatus));

        Assert.Null(EmploymentStatus.Apply(person, new UpdateEmployeeStatus { Status = EmployeeStatus.Active }, Today));
        Assert.Null(person.ExitDate);
        Assert.Null(person.InactiveStatus);
    }

    [Fact]
    public void A_suspension_needs_both_dates_in_order()
    {
        UpdateEmployeeStatus Suspend(DateTime? from, DateTime? to) => new()
            { Status = EmployeeStatus.Active, ActiveStatus = EmployeeActiveStatus.Suspension, SuspensionStartDate = from, SuspensionEndDate = to };
        Assert.NotNull(EmploymentStatus.Apply(Working(), Suspend(Today, null), Today));
        Assert.NotNull(EmploymentStatus.Apply(Working(), Suspend(Today, Today.AddDays(-1)), Today));
        Assert.Null(EmploymentStatus.Apply(Working(), Suspend(Today, Today), Today));
    }

    [Fact]
    public async Task Someone_hired_and_gone_in_the_same_period_counts_as_both_and_a_deleted_record_as_neither()
    {
        await using var w = new HrTestWorld();
        var (gone, deleted) = (w.Person("Ama", Today.AddDays(-20)), w.Person("Kofi", Today.AddDays(-20)));
        foreach (var person in new[] { gone, deleted }) EmploymentStatus.Apply(person, Leaving(Today.AddDays(-5)), Today);
        deleted.DeletedAt = Today;
        await w.Db.SaveChangesAsync();

        var reports = new ReportRepository(w.Db, HrTestWorld.Mapper, null!, NullLogger<ReportRepository>.Instance);
        var totals = (await reports.GetEmployeeMovementReport(new MovementReportFilter { StartDate = Today.AddDays(-30), EndDate = Today })).Value.Totals;
        Assert.Equal((1, 1), (totals.PermanentNew, totals.PermanentResignation));
        Assert.Equal(1, (await reports.GetStaffTurnoverReport(new ReportFilter { StartDate = Today.AddDays(-30), EndDate = Today })).Value.GrandTotalLeavers);
    }

    private static HrDailyJobs Jobs(HrTestWorld w) => new(w.Db, new AlertRequestStager(w.Db));

    [Fact]
    public async Task A_suspension_ends_the_day_after_its_last_day_and_never_for_someone_who_left()
    {
        await using var w = new HrTestWorld();
        Employee Suspended(string name, int lastDay, EmployeeStatus status = EmployeeStatus.Active)
        {
            var person = w.Person(name);
            (person.Status, person.ActiveStatus, person.SuspensionStartDate, person.SuspensionEndDate) = (status, EmployeeActiveStatus.Suspension, Today.AddDays(-9), Today.AddDays(lastDay));
            return person;
        }
        var (over, lastDay, left) = (Suspended("Over", -1), Suspended("Last", 0), Suspended("Left", -1, EmployeeStatus.Inactive));
        await w.Db.SaveChangesAsync();

        Assert.Equal(1, await Jobs(w).EndSuspensions(Today.AddHours(10)));
        Assert.Equal((null, EmployeeStatus.Active), (over.ActiveStatus, over.Status));
        Assert.Equal(EmployeeActiveStatus.Suspension, lastDay.ActiveStatus);
        Assert.Equal(EmployeeStatus.Inactive, left.Status);
        Assert.Equal(0, await Jobs(w).EndSuspensions(Today.AddHours(11)));
    }

    [Fact]
    public async Task Schedules_start_on_their_first_day_and_end_after_their_last()
    {
        await using var w = new HrTestWorld();
        ShiftSchedule Schedule(ScheduleStatus status, int from, int to)
        {
            var row = new ShiftSchedule { Id = Guid.NewGuid(), ScheduleName = "S", DepartmentId = w.Department.Id, ScheduleStatus = status, StartDate = Today.AddDays(from), EndDate = Today.AddDays(to) };
            w.Db.Add(row);
            return row;
        }
        var (starts, later, empty) = (Schedule(ScheduleStatus.Assigned, 0, 6), Schedule(ScheduleStatus.Assigned, 1, 7), Schedule(ScheduleStatus.New, 0, 6));
        var (over, cancelled) = (Schedule(ScheduleStatus.InProgress, -7, -1), Schedule(ScheduleStatus.Cancelled, -7, -1));
        await w.Db.SaveChangesAsync();

        Assert.Equal(2, await Jobs(w).UpdateShiftSchedules(Today.AddHours(1)));
        Assert.Equal([ScheduleStatus.InProgress, ScheduleStatus.Assigned, ScheduleStatus.New, ScheduleStatus.Expired, ScheduleStatus.Cancelled],
            new[] { starts, later, empty, over, cancelled }.Select(s => s.ScheduleStatus));
    }

    [Fact]
    public async Task Only_approved_requisitions_past_their_date_expire()
    {
        await using var w = new HrTestWorld();
        StaffRequisition Requisition(StaffRequisitionStatus status, int neededBy)
        {
            var row = new StaffRequisition { Id = Guid.NewGuid(), DepartmentId = w.Department.Id, DesignationId = Guid.NewGuid(), StaffRequisitionStatus = status, RequestUrgency = Today.AddDays(neededBy) };
            w.Db.Add(row);
            return row;
        }
        var (past, due, waiting) = (Requisition(StaffRequisitionStatus.Approved, -1), Requisition(StaffRequisitionStatus.Approved, 0), Requisition(StaffRequisitionStatus.Pending, -1));
        await w.Db.SaveChangesAsync();

        Assert.Equal(1, await Jobs(w).ExpireStaffRequisitions(Today.AddHours(1)));
        Assert.Equal([StaffRequisitionStatus.Expired, StaffRequisitionStatus.Approved, StaffRequisitionStatus.Pending], new[] { past, due, waiting }.Select(r => r.StaffRequisitionStatus));
    }

    [Fact]
    public async Task A_late_approval_is_reminded_once_then_weekly_and_is_never_approved()
    {
        await using var w = new HrTestWorld();
        var approver = new User { Id = Guid.NewGuid(), FirstName = "Esi", LastName = "Test", UserName = "esi" };
        var workflow = new Approval { Id = Guid.NewGuid(), ItemType = nameof(OvertimeRequest), EscalationDuration = TimeSpan.FromDays(1) };
        var request = new OvertimeRequest { Id = Guid.NewGuid(), Code = "OT1", DepartmentId = w.Department.Id, OvertimeDate = Today, StartTime = "6:00 PM", EndTime = "8:00 PM" };
        w.Db.AddRange(approver, workflow, request, new OvertimeRequestApproval
        {
            Id = Guid.NewGuid(), OvertimeRequestId = request.Id, ApprovalId = workflow.Id, UserId = approver.Id, Required = true, Status = ApprovalStatus.Pending, ActivatedAt = Today,
        });
        await w.Db.SaveChangesAsync();

        Assert.Equal(0, await Jobs(w).RemindLateApprovals(Today.AddHours(23)));
        Assert.Equal(1, await Jobs(w).RemindLateApprovals(Today.AddDays(2)));
        Assert.Equal(0, await Jobs(w).RemindLateApprovals(Today.AddDays(3)));
        Assert.Equal(1, await Jobs(w).RemindLateApprovals(Today.AddDays(9)));

        var alerts = await w.Db.Set<AlertDispatchRequest>().ToListAsync();
        Assert.All(alerts, alert => Assert.Equal([approver.Id], alert.AssignedUserIds));
        Assert.Contains(alerts, alert => alert.Message == "An overtime request OT1 has waited 2 days for your approval.");
        Assert.Equal(OvertimeStatus.Pending, (await w.Db.OvertimeRequests.SingleAsync()).Status);
    }

    [Fact]
    public async Task A_late_payroll_approval_reminds_everyone_in_the_approving_role()
    {
        await using var w = new HrTestWorld();
        var role = Guid.NewGuid();
        var (member, outsider) = (new User { Id = Guid.NewGuid(), UserName = "a", DepartmentId = w.Department.Id }, new User { Id = Guid.NewGuid(), UserName = "b" });
        var workflow = new Approval { Id = Guid.NewGuid(), ItemType = nameof(PayrollRun), EscalationDuration = TimeSpan.FromDays(1) };
        var run = new PayrollRun { Id = Guid.NewGuid(), PeriodStart = Today.AddDays(-30), PeriodEnd = Today, Status = PayrollRunStatus.PendingApproval };
        w.Db.AddRange(member, outsider, workflow, run, new Microsoft.AspNetCore.Identity.IdentityUserRole<Guid> { UserId = member.Id, RoleId = role },
            new PayrollRunApproval { Id = Guid.NewGuid(), PayrollRunId = run.Id, ApprovalId = workflow.Id, RoleId = role, Required = true, Status = ApprovalStatus.Pending, ActivatedAt = Today });
        await w.Db.SaveChangesAsync();

        Assert.Equal(1, await Jobs(w).RemindLateApprovals(Today.AddDays(2)));
        var alert = await w.Db.Set<AlertDispatchRequest>().SingleAsync();
        Assert.Equal((NotificationType.PayrollApproval, "A payroll run has waited 2 days for your approval."), (alert.Type, alert.Message));
        Assert.Equal([member.Id], alert.AssignedUserIds);
        Assert.Equal(PayrollRunStatus.PendingApproval, (await w.Db.PayrollRuns.SingleAsync()).Status);

        run.Status = PayrollRunStatus.Cancelled;
        await w.Db.SaveChangesAsync();
        Assert.Equal(0, await Jobs(w).RemindLateApprovals(Today.AddDays(9)));
    }
}
