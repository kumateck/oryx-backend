using APP.IRepository;
using APP.Repository;
using APP.Services;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Holidays;
using DOMAIN.Entities.OvertimeRequests;
using DOMAIN.Entities.Payroll;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>Approved overtime is paid once, at the configured rate, by the first payroll that can pay it.</summary>
public sealed class OvertimePayTests
{
    private static readonly DateTime October = new(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Preparer = Guid.NewGuid();

    private static PayrollRepository Payroll(HrTestWorld w) =>
        new(w.Db, HrTestWorld.Mapper, HrTestWorld.Stub<IApprovalRepository>(), new PayrollCalculationService(w.Db));

    private static async Task<Employee> Setup(HrTestWorld w, EmployeeLevel? level = EmployeeLevel.JuniorStaff, bool rate = true)
    {
        var ama = w.Person("Ama");
        ama.Level = level;
        w.Db.AddRange(
            new Approval { Id = Guid.NewGuid(), ItemType = nameof(PayrollRun), ApprovalStages = [new ApprovalStage { Id = Guid.NewGuid(), Required = true, UserId = Guid.NewGuid(), Order = 1 }] },
            new PayeTaxBand { Id = Guid.NewGuid(), LowerBound = 0, Rate = 10, EffectiveFrom = October.AddYears(-1) },
            new SsnitRate { Id = Guid.NewGuid(), EmployeeRate = 5.5m, EmployerRate = 13, Tier2Rate = 5, InsurableEarningsCeiling = 100000, EffectiveFrom = October.AddYears(-1) },
            new EmployeeCompensation { Id = Guid.NewGuid(), EmployeeId = ama.Id, BasicSalary = 1600, EffectiveFrom = October.AddYears(-1) });
        await w.Db.SaveChangesAsync();
        if (rate) Assert.True((await Payroll(w).CreateOvertimeRate(Rate(October.AddMonths(-1)))).IsSuccess);
        return ama;
    }

    private static CreateOvertimeRateRequest Rate(DateTime from) => new()
    {
        EffectiveFrom = from, MonthlyHours = 160, WorkingDayRate = 1.5m, RestDayRate = 2, HolidayRate = 3, JuniorStaff = true,
    };

    private static async Task Overtime(HrTestWorld w, string code, DateTime date, Employee person, OvertimeStatus status = OvertimeStatus.Approved)
    {
        w.Db.Add(new OvertimeRequest
        {
            Id = Guid.NewGuid(), Code = code, DepartmentId = w.Department.Id, OvertimeDate = date, StartTime = "6:00 PM", EndTime = "8:00 PM", Status = status, Employees = [person],
        });
        await w.Db.SaveChangesAsync();
    }

    private static async Task<(PayrollRun Run, Result Result)> Submit(HrTestWorld w, DateTime month)
    {
        var run = new PayrollRun { Id = Guid.NewGuid(), PeriodStart = month, PeriodEnd = month.AddMonths(1).AddDays(-1) };
        w.Db.Add(run);
        await w.Db.SaveChangesAsync();
        return (run, await Payroll(w).SubmitPayrollRunForApproval(run.Id, Preparer));
    }

    private static Task<List<PayslipLineItem>> Lines(HrTestWorld w, PayrollRun run) => w.Db.PayslipLineItems.AsNoTracking()
        .Where(l => l.Payslip.PayrollRunId == run.Id && l.OvertimeRequestId != null).OrderBy(l => l.Description).ToListAsync();

    [Fact]
    public async Task Each_kind_of_day_is_paid_at_its_own_rate_and_only_approved_overtime_counts()
    {
        await using var w = new HrTestWorld();
        var ama = await Setup(w);
        w.Db.Add(new Holiday { Id = Guid.NewGuid(), Name = "Holiday", Date = October.AddDays(6) });
        await Overtime(w, "A", October.AddDays(4), ama);   // Monday 5 October
        await Overtime(w, "B", October.AddDays(9), ama);   // Saturday 10 October
        await Overtime(w, "C", October.AddDays(6), ama);   // the holiday
        await Overtime(w, "D", October.AddDays(7), ama, OvertimeStatus.Pending);
        await Overtime(w, "E", October.AddDays(30), ama);  // Saturday 31 October, the last day

        var (run, result) = await Submit(w, October);
        Assert.True(result.IsSuccess, result.Error?.Description);
        // 1600 / 160 is 10 an hour, for two hours each.
        Assert.Equal([30m, 40m, 60m, 40m], (await Lines(w, run)).Select(l => l.Amount));
        var slip = await w.Db.Payslips.AsNoTracking().SingleAsync();
        Assert.Equal((170m, 1770m), (slip.TotalAdditions, slip.GrossPay));
    }

    [Fact]
    public async Task Overtime_approved_late_is_paid_by_the_next_run_and_never_twice()
    {
        await using var w = new HrTestWorld();
        var ama = await Setup(w);
        await Overtime(w, "A", October.AddDays(4), ama);
        var (october, _) = await Submit(w, October);
        await Overtime(w, "B", October.AddDays(5), ama);

        var (november, _) = await Submit(w, October.AddMonths(1));
        Assert.StartsWith("Overtime B", Assert.Single(await Lines(w, november)).Description);

        // A rejected run keeps its own overtime when it is submitted again.
        october.Status = PayrollRunStatus.Draft;
        await w.Db.SaveChangesAsync();
        Assert.True((await Payroll(w).SubmitPayrollRunForApproval(october.Id, Preparer)).IsSuccess);
        Assert.StartsWith("Overtime A", Assert.Single(await Lines(w, october)).Description);

        // A cancelled run paid nobody, so the next one does.
        october.Status = PayrollRunStatus.Cancelled;
        november.Status = PayrollRunStatus.Draft;
        await w.Db.SaveChangesAsync();
        Assert.True((await Payroll(w).SubmitPayrollRunForApproval(november.Id, Preparer)).IsSuccess);
        Assert.Equal(2, (await Lines(w, november)).Count);
    }

    [Fact]
    public async Task Approved_overtime_without_a_rate_stops_the_run_but_older_overtime_is_left_alone()
    {
        await using var w = new HrTestWorld();
        var ama = await Setup(w, rate: false);
        await Overtime(w, "OLD", October.AddMonths(-3), ama);
        Assert.True((await Submit(w, October.AddMonths(-1))).Result.IsSuccess);

        await Overtime(w, "NEW", October.AddDays(4), ama);
        var refused = (await Submit(w, October)).Result;
        Assert.Equal("PayrollRun.NoOvertimeRate", refused.Error.Code);
        Assert.Contains("NEW", refused.Error.Description);
    }

    [Fact]
    public async Task A_grade_that_does_not_qualify_is_shown_unpaid_and_a_missing_grade_is_asked_for()
    {
        await using var w = new HrTestWorld();
        var ama = await Setup(w, EmployeeLevel.SeniorManagement);
        await Overtime(w, "A", October.AddDays(4), ama);
        var (run, _) = await Submit(w, October);
        var line = Assert.Single(await Lines(w, run));
        Assert.Equal(0, line.Amount);
        Assert.Contains("does not qualify", line.Description);

        ama.Level = null;
        run.Status = PayrollRunStatus.Draft;
        await w.Db.SaveChangesAsync();
        Assert.Equal("PayrollRun.NoGrade", (await Payroll(w).SubmitPayrollRunForApproval(run.Id, Preparer)).Error.Code);
    }

    [Fact]
    public async Task Overtime_also_entered_by_hand_is_refused()
    {
        await using var w = new HrTestWorld();
        var ama = await Setup(w);
        await Overtime(w, "A", October.AddDays(4), ama);
        w.Db.Add(new PayrollAddition { Id = Guid.NewGuid(), EmployeeId = ama.Id, Type = PayrollAdditionType.Overtime, Amount = 50, EffectiveFrom = October });
        await w.Db.SaveChangesAsync();
        Assert.Equal("PayrollRun.OvertimeTwice", (await Submit(w, October)).Result.Error.Code);
    }

    [Fact]
    public void Shift_staff_rest_on_the_days_they_are_not_rostered()
    {
        var saturday = October.AddDays(9);
        HashSet<DateTime> rostered = [saturday, saturday.AddDays(-1)];
        Assert.False(PayrollOvertime.IsRestDay(saturday, rostered.Contains));
        Assert.True(PayrollOvertime.IsRestDay(saturday.AddDays(-3), rostered.Contains));
        Assert.True(PayrollOvertime.IsRestDay(saturday, _ => false));
        Assert.False(PayrollOvertime.IsRestDay(saturday.AddDays(-3), _ => false));
    }

    [Fact]
    public async Task Rates_are_checked_and_start_on_different_days()
    {
        await using var w = new HrTestWorld();
        CreateOvertimeRateRequest With(Action<CreateOvertimeRateRequest> change) { var rate = Rate(October); change(rate); return rate; }
        async Task<string> Code(CreateOvertimeRateRequest rate) => (await Payroll(w).CreateOvertimeRate(rate)).Error.Code;

        Assert.Equal("OvertimeRate.MonthlyHours", await Code(With(r => r.MonthlyHours = 0)));
        Assert.Equal("OvertimeRate.Rate", await Code(With(r => r.HolidayRate = 150)));
        Assert.Equal("OvertimeRate.Grades", await Code(With(r => r.JuniorStaff = false)));
        var saved = await Payroll(w).CreateOvertimeRate(Rate(October));
        Assert.True(saved.IsSuccess);
        Assert.Equal("OvertimeRate.Exists", await Code(Rate(October.AddHours(5))));
        Assert.True((await Payroll(w).DeleteOvertimeRate(saved.Value, Preparer)).IsSuccess);
        Assert.Empty((await Payroll(w).GetOvertimeRates()).Value);
    }
}
