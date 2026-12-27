using System.Text;
using APP.IRepository;
using APP.Repository;
using APP.Services;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.AttendanceRecords;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.LeaveRequests;
using DOMAIN.Entities.OvertimeRequests;
using DOMAIN.Entities.Payroll;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>What a person is paid, taxed and has paid to their pension, checked against amounts worked out by hand.</summary>
public sealed class PayrollCalculationTests
{
    private static readonly DateTime October = new(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Preparer = Guid.NewGuid();
    private static readonly FileFormat Csv = new() { FileType = "csv" };

    private static PayrollRepository Payroll(HrTestWorld w) =>
        new(w.Db, HrTestWorld.Mapper, HrTestWorld.Stub<IApprovalRepository>(), new PayrollCalculationService(w.Db));

    /// <summary>The yearly bands of Act 1178.</summary>
    private static CreatePayeTaxScheduleRequest Act1178 => new()
    {
        EffectiveFrom = new DateTime(2026, 9, 1), Bands =
        [
            new() { UpTo = 7_056, Rate = 0 }, new() { UpTo = 8_016, Rate = 5 }, new() { UpTo = 9_216, Rate = 10 }, new() { UpTo = 44_016, Rate = 17.5m },
            new() { UpTo = 236_016, Rate = 25 }, new() { UpTo = 600_000, Rate = 30 }, new() { Rate = 35 },
        ],
    };

    private static async Task Setup(HrTestWorld w, bool bands = true)
    {
        w.Db.AddRange(
            new Approval { Id = Guid.NewGuid(), ItemType = nameof(PayrollRun), ApprovalStages = [new ApprovalStage { Id = Guid.NewGuid(), Required = true, UserId = Guid.NewGuid(), Order = 1 }] },
            new SsnitRate { Id = Guid.NewGuid(), EmployeeRate = 5.5m, EmployerRate = 13, Tier2Rate = 5, InsurableEarningsCeiling = 69_000, EffectiveFrom = October.AddYears(-1) });
        await w.Db.SaveChangesAsync();
        if (bands) Assert.True((await Payroll(w).CreateTaxSchedule(Act1178)).IsSuccess);
    }

    private static EmployeeCompensation Salary(HrTestWorld w, Employee person, decimal basic, DateTime? from = null, decimal housing = 0)
    {
        var salary = new EmployeeCompensation
        {
            Id = Guid.NewGuid(), EmployeeId = person.Id, BasicSalary = basic, EffectiveFrom = from ?? October.AddYears(-1),
            Allowances = housing == 0 ? [] : [new CompensationAllowance { Id = Guid.NewGuid(), Type = AllowanceType.Housing, Amount = housing }],
        };
        w.Db.Add(salary);
        return salary;
    }

    private static async Task<(PayrollRun Run, Result Result)> Submit(HrTestWorld w, DateTime? month = null, PayrollRunStatus? then = null)
    {
        var start = month ?? October;
        var run = new PayrollRun { Id = Guid.NewGuid(), PeriodStart = start, PeriodEnd = start.AddMonths(1).AddDays(-1) };
        w.Db.Add(run);
        await w.Db.SaveChangesAsync();
        var result = await Payroll(w).SubmitPayrollRunForApproval(run.Id, Preparer);
        if (then is { } status)
        {
            run.Status = status;
            await w.Db.SaveChangesAsync();
        }
        return (run, result);
    }

    private static async Task<Payslip> Slip(HrTestWorld w, Employee person, DateTime? month = null, PayrollRunStatus? then = null)
    {
        var (run, result) = await Submit(w, month, then);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        return await w.Db.Payslips.AsNoTracking().Include(p => p.LineItems).SingleAsync(p => p.PayrollRunId == run.Id && p.EmployeeId == person.Id);
    }

    [Fact]
    public async Task Pension_is_charged_on_basic_salary_and_tax_on_everything_else_too()
    {
        await using var w = new HrTestWorld();
        await Setup(w);
        var ama = w.Person("Ama");
        Salary(w, ama, 5_000, housing: 2_000);

        var slip = await Slip(w, ama);
        Assert.Equal((275m, 650m, 250m), (slip.SsnitEmployeeContribution, slip.SsnitEmployerContribution, slip.Tier2Contribution));
        // 6,725 a month is 80,700 a year: 48 + 120 + 6,090 + 25% of 36,684 = 15,429, or 1,285.75 a month.
        Assert.Equal((6_725m, 1_285.75m, 5_439.25m), (slip.TaxableIncome, slip.PayeTax, slip.NetPay));
        Assert.Equal((31, 31), (slip.PaidDays, slip.PeriodDays));
    }

    [Fact]
    public async Task Pension_stops_at_the_ceiling_and_is_not_charged_to_someone_exempt()
    {
        await using var w = new HrTestWorld();
        await Setup(w);
        var (ama, kofi) = (w.Person("Ama"), w.Person("Kofi"));
        Salary(w, ama, 80_000);
        Salary(w, kofi, 5_000).SsnitExempt = true;
        var (run, _) = await Submit(w);
        var slips = await w.Db.Payslips.AsNoTracking().Where(p => p.PayrollRunId == run.Id).ToDictionaryAsync(p => p.EmployeeId);
        Assert.Equal(3_795m, slips[ama.Id].SsnitEmployeeContribution);
        Assert.Equal((0m, 0m, 5_000m), (slips[kofi.Id].SsnitEmployeeContribution, slips[kofi.Id].PensionablePay, slips[kofi.Id].TaxableIncome));
    }

    [Fact]
    public async Task Tier_three_is_taken_before_tax()
    {
        await using var w = new HrTestWorld();
        await Setup(w);
        var ama = w.Person("Ama");
        var salary = Salary(w, ama, 5_000);
        (salary.Tier3VoluntaryEnrolled, salary.Tier3Rate) = (true, 10);
        var slip = await Slip(w, ama);
        Assert.Equal((500m, 4_225m), (slip.Tier3Contribution, slip.TaxableIncome));
        Assert.Equal(slip.GrossPay - 275 - 500 - slip.PayeTax, slip.NetPay);
    }

    [Fact]
    public async Task Only_the_latest_tax_schedule_counts_and_a_broken_one_stops_the_run()
    {
        await using var w = new HrTestWorld();
        await Setup(w);
        Assert.True((await Payroll(w).CreateTaxSchedule(new() { EffectiveFrom = new DateTime(2026, 1, 1), Bands = [new() { Rate = 50 }] })).IsSuccess);
        var ama = w.Person("Ama");
        Salary(w, ama, 5_000, housing: 2_000);
        Assert.Equal(1_285.75m, (await Slip(w, ama)).PayeTax);
        // August still uses the schedule that was in force then.
        Assert.Equal(3_362.50m, (await Slip(w, ama, October.AddMonths(-2))).PayeTax);

        w.Db.Add(new PayeTaxBand { Id = Guid.NewGuid(), LowerBound = 100, Rate = 5, EffectiveFrom = October.AddMonths(1) });
        var refused = (await Submit(w, October.AddMonths(1))).Result;
        Assert.Equal("PayrollRun.CannotCalculate", refused.Error.Code);
        Assert.Contains("do not begin at 0", refused.Error.Description);
    }

    [Fact]
    public async Task A_tax_schedule_is_saved_whole_or_not_at_all()
    {
        await using var w = new HrTestWorld();
        async Task<string> Code(params PayeTaxScheduleBandDto[] bands) =>
            (await Payroll(w).CreateTaxSchedule(new() { EffectiveFrom = October, Bands = [.. bands] })).Error.Code;
        Assert.Equal("TaxSchedule.Bands", await Code());
        Assert.Equal("TaxSchedule.LastBand", await Code(new PayeTaxScheduleBandDto { UpTo = 100, Rate = 5 }));
        Assert.Equal("TaxSchedule.Order", await Code(new() { UpTo = 100, Rate = 5 }, new() { UpTo = 90, Rate = 6 }, new() { Rate = 7 }));
        Assert.Equal("TaxSchedule.Rate", await Code(new PayeTaxScheduleBandDto { Rate = 101 }));
        Assert.Empty(w.Db.PayeTaxBands);

        Assert.True((await Payroll(w).CreateTaxSchedule(Act1178)).IsSuccess);
        Assert.Equal("TaxSchedule.Exists", (await Payroll(w).CreateTaxSchedule(Act1178)).Error.Code);
        var saved = Assert.Single((await Payroll(w).GetTaxSchedules()).Value);
        Assert.Equal((7, (string)null!), (saved.Bands.Count, saved.Problem));
        Assert.True((await Payroll(w).DeleteTaxSchedule(new DateTime(2026, 9, 1), Preparer)).IsSuccess);
        Assert.Empty((await Payroll(w).GetTaxSchedules()).Value);
    }

    [Theory]
    [InlineData(PartMonthRule.CalendarDays, 16, 31, 1_600)]
    [InlineData(PartMonthRule.WorkingDays, 11, 22, 1_550)]
    [InlineData(PartMonthRule.FullMonth, 22, 22, 3_100)]
    public async Task A_joiner_is_paid_from_the_day_they_start(PartMonthRule rule, int paid, int month, int basic)
    {
        await using var w = new HrTestWorld();
        await Setup(w);
        w.Db.Add(new PayrollRules { Id = Guid.NewGuid(), PartMonth = rule });
        // 16 October 2026 is a Friday.
        var ama = w.Person("Ama", October.AddDays(15));
        Salary(w, ama, 3_100, October.AddDays(15));
        var slip = await Slip(w, ama);
        Assert.Equal((paid, month, (decimal)basic), (slip.PaidDays, slip.PeriodDays, slip.BasicSalary));
        Assert.Equal(3_100, slip.MonthlySalary);
    }

    [Theory]
    // October 2026 has 22 working days, November 21 and December 23. Pay is 2,200, so a day is worth 100.
    [InlineData(0, 0, 0, 22, 2_200)]
    [InlineData(1, 0, 0, 22, 2_200)]
    [InlineData(2, 0, 0, 22, 2_200)]
    [InlineData(2, 0, 1, 21, 2_100)]
    [InlineData(1, 0, 3, 19, 1_900)]
    [InlineData(0, 15, 0, 11, 1_100)]
    [InlineData(2, 1, 0, 22, 2_200)]
    public async Task A_fixed_number_of_days_makes_every_day_worth_the_same(int month, int joinedAfter, int unpaid, int paid, int basic)
    {
        await using var w = new HrTestWorld();
        await Setup(w);
        w.Db.Add(new PayrollRules { Id = Guid.NewGuid(), PartMonth = PartMonthRule.FixedDays });
        var start = October.AddMonths(month);
        var ama = joinedAfter == 0 ? w.Person("Ama") : w.Person("Ama", start.AddDays(joinedAfter));
        Salary(w, ama, 2_200, joinedAfter == 0 ? null : start.AddDays(joinedAfter));
        if (unpaid > 0)
        {
            // The first Monday of the month and the days after it.
            var monday = Enumerable.Range(0, 7).Select(day => start.AddDays(day)).Single(day => day.DayOfWeek == DayOfWeek.Monday);
            w.Db.Add(new DOMAIN.Entities.LeaveRequests.LeaveRequest
            {
                Id = Guid.NewGuid(), EmployeeId = ama.Id, StartDate = monday, EndDate = monday.AddDays(unpaid - 1), UnpaidDays = unpaid, Approved = true,
                LeaveStatus = DOMAIN.Entities.LeaveRequests.LeaveStatus.Approved, RequestCategory = DOMAIN.Entities.LeaveRequests.RequestCategory.LeaveRequest,
            });
        }
        var slip = await Slip(w, ama, start);
        Assert.Equal((paid, 22, unpaid, (decimal)basic), (slip.PaidDays, slip.PeriodDays, slip.UnpaidLeaveDays, slip.BasicSalary));
    }

    [Fact]
    public async Task A_raise_with_a_fixed_number_of_days_still_pays_a_whole_month()
    {
        await using var w = new HrTestWorld();
        await Setup(w);
        w.Db.Add(new PayrollRules { Id = Guid.NewGuid(), PartMonth = PartMonthRule.FixedDays, PartMonthDays = 20 });
        var ama = w.Person("Ama");
        Salary(w, ama, 2_200).EffectiveTo = October.AddDays(15);
        Salary(w, ama, 4_400, October.AddDays(15));
        // Half of the 22 working days are before the raise.
        Assert.Equal(3_300m, (await Slip(w, ama)).BasicSalary);
    }

    [Fact]
    public async Task The_fixed_number_of_days_is_checked_and_kept_when_left_out()
    {
        await using var w = new HrTestWorld();
        var rules = (await Payroll(w).GetPayrollRules()).Value;
        Assert.Equal(22, rules.PartMonthDays);
        rules.PartMonthDays = 0;
        Assert.Equal("PayrollRules.PartMonthDays", (await Payroll(w).UpdatePayrollRules(rules)).Error.Code);
        rules.PartMonthDays = 26;
        Assert.True((await Payroll(w).UpdatePayrollRules(rules)).IsSuccess);
        rules.PartMonthDays = null;
        Assert.True((await Payroll(w).UpdatePayrollRules(rules)).IsSuccess);
        Assert.Equal(26, (await Payroll(w).GetPayrollRules()).Value.PartMonthDays);
    }

    [Fact]
    public async Task A_raise_part_way_pays_each_salary_for_its_own_days()
    {
        await using var w = new HrTestWorld();
        await Setup(w);
        var ama = w.Person("Ama");
        Salary(w, ama, 3_100).EffectiveTo = October.AddDays(10);
        Salary(w, ama, 6_200, October.AddDays(10));
        // 10 days at 100 and 21 days at 200.
        Assert.Equal(5_200m, (await Slip(w, ama)).BasicSalary);
    }

    [Fact]
    public async Task Days_without_a_salary_record_stop_the_run()
    {
        await using var w = new HrTestWorld();
        await Setup(w);
        Salary(w, w.Person("Ama"), 3_100, October.AddDays(4));
        var refused = (await Submit(w)).Result;
        Assert.Equal("PayrollRun.CannotCalculate", refused.Error.Code);
        Assert.Contains("01 Oct 2026 to 04 Oct 2026", refused.Error.Description);
    }

    [Fact]
    public async Task A_leaver_gets_final_pay_once_and_later_only_what_is_still_owed()
    {
        await using var w = new HrTestWorld();
        await Setup(w);
        var (ama, kofi) = (w.Person("Ama"), w.Person("Kofi"));
        Salary(w, ama, 3_100);
        Salary(w, kofi, 3_100);
        (kofi.Status, kofi.ExitDate) = (EmployeeStatus.Inactive, October.AddDays(9));

        var final = await Slip(w, kofi, then: PayrollRunStatus.Approved);
        Assert.Equal((10, 1_000m), (final.PaidDays, final.BasicSalary));

        var (november, _) = await Submit(w, October.AddMonths(1), PayrollRunStatus.Approved);
        Assert.Equal(ama.Id, (await w.Db.Payslips.AsNoTracking().SingleAsync(p => p.PayrollRunId == november.Id)).EmployeeId);

        w.Db.Add(new PayrollAddition { Id = Guid.NewGuid(), EmployeeId = kofi.Id, Type = PayrollAdditionType.Other, Description = "Leave pay", Amount = 400, EffectiveFrom = October.AddMonths(2) });
        var owed = await Slip(w, kofi, October.AddMonths(2), PayrollRunStatus.Approved);
        Assert.Equal((0m, 400m, 0m), (owed.BasicSalary, owed.GrossPay, owed.SsnitEmployeeContribution));
        var (january, _) = await Submit(w, October.AddMonths(3));
        Assert.DoesNotContain(await w.Db.Payslips.AsNoTracking().Where(p => p.PayrollRunId == january.Id).ToListAsync(), p => p.EmployeeId == kofi.Id);
    }

    [Fact]
    public async Task Someone_who_leaves_before_the_month_is_prepared_is_still_paid_for_it()
    {
        await using var w = new HrTestWorld();
        await Setup(w);
        var kofi = w.Person("Kofi");
        Salary(w, w.Person("Ama"), 3_100);
        Salary(w, kofi, 3_100);
        (kofi.Status, kofi.ExitDate) = (EmployeeStatus.Inactive, October.AddMonths(1).AddDays(4));

        var whole = await Slip(w, kofi, then: PayrollRunStatus.Approved);
        Assert.Equal((31, 3_100m), (whole.PaidDays, whole.BasicSalary));
        var final = await Slip(w, kofi, October.AddMonths(1));
        Assert.Equal(5, final.PaidDays);
    }

    [Fact]
    public async Task Approved_unpaid_leave_is_not_paid_and_paid_or_waiting_leave_is()
    {
        await using var w = new HrTestWorld();
        await Setup(w);
        var ama = w.Person("Ama");
        Salary(w, ama, 3_100, housing: 310);
        LeaveRequest Leave(int first, int last, LeaveStatus status, int unpaid) => new()
        {
            Id = Guid.NewGuid(), EmployeeId = ama.Id, RequestCategory = RequestCategory.LeaveRequest, StartDate = October.AddDays(first - 1), EndDate = October.AddDays(last - 1),
            LeaveStatus = status, UnpaidDays = unpaid,
        };
        var recalled = Leave(26, 30, LeaveStatus.Recalled, 5);
        recalled.RecallDate = October.AddDays(27);
        w.Db.AddRange(Leave(5, 7, LeaveStatus.Approved, 3), Leave(12, 14, LeaveStatus.Approved, 0), Leave(19, 21, LeaveStatus.Pending, 3), recalled);
        // 5, 6 and 7 October, and 26 and 27 October before the recall on the 28th.
        var slip = await Slip(w, ama);
        Assert.Equal((5, 26, 2_600m, 260m), (slip.UnpaidLeaveDays, slip.PaidDays, slip.BasicSalary, slip.TotalAllowances));
    }

    [Fact]
    public async Task Bonus_up_to_fifteen_percent_of_the_year_is_taxed_at_five_and_the_rest_with_the_salary()
    {
        await using var w = new HrTestWorld();
        await Setup(w);
        var ama = w.Person("Ama");
        Salary(w, ama, 1_000);
        PayrollAddition Bonus(decimal amount, DateTime month) =>
            new() { Id = Guid.NewGuid(), EmployeeId = ama.Id, Type = PayrollAdditionType.Bonus, Amount = amount, EffectiveFrom = month };
        // The year's limit is 15% of 12,000.
        w.Db.AddRange(Bonus(1_500, October), Bonus(1_000, October.AddMonths(1)));
        var first = await Slip(w, ama, then: PayrollRunStatus.Approved);
        Assert.Equal((1_500m, 75m, 945m), (first.BonusAtSpecialRate, first.BonusTax, first.TaxableIncome));
        var second = await Slip(w, ama, October.AddMonths(1));
        Assert.Equal((300m, 15m, 1_645m), (second.BonusAtSpecialRate, second.BonusTax, second.TaxableIncome));
    }

    [Theory]
    [InlineData(1_000, 700, 45, 700)]   // 5% of 500 and 10% of 200
    [InlineData(1_600, 700, 0, 0)]      // more than 18,000 a year, so taxed with the salary
    public async Task Junior_staff_overtime_has_its_own_tax(decimal salary, decimal overtime, decimal tax, decimal special)
    {
        await using var w = new HrTestWorld();
        await Setup(w);
        var ama = w.Person("Ama");
        ama.Level = EmployeeLevel.JuniorStaff;
        Salary(w, ama, salary);
        w.Db.Add(new PayrollAddition { Id = Guid.NewGuid(), EmployeeId = ama.Id, Type = PayrollAdditionType.Overtime, Amount = overtime, EffectiveFrom = October });
        var slip = await Slip(w, ama);
        Assert.Equal((tax, special), (slip.OvertimeTax, slip.OvertimeAtSpecialRate));
        Assert.Equal(PayTax.Money(salary * 0.945m) + overtime - special, slip.TaxableIncome);
    }

    [Fact]
    public async Task Non_residents_and_casual_workers_are_taxed_at_flat_rates()
    {
        await using var w = new HrTestWorld();
        await Setup(w);
        var (ama, kofi) = (w.Person("Ama"), w.Person("Kofi"));
        Salary(w, ama, 1_000).TaxStatus = PayTaxStatus.NonResident;
        var casual = Salary(w, kofi, 1_000);
        (casual.TaxStatus, casual.SsnitExempt) = (PayTaxStatus.Casual, true);
        w.Db.Add(new PayrollAddition { Id = Guid.NewGuid(), EmployeeId = ama.Id, Type = PayrollAdditionType.Bonus, Amount = 100, EffectiveFrom = October });
        var (run, _) = await Submit(w);
        var slips = await w.Db.Payslips.AsNoTracking().Where(p => p.PayrollRunId == run.Id).ToDictionaryAsync(p => p.EmployeeId);
        // 25% of 945, and 20% of the bonus.
        Assert.Equal(256.25m, slips[ama.Id].PayeTax);
        Assert.Equal(50m, slips[kofi.Id].PayeTax);
    }

    [Fact]
    public async Task A_one_off_item_is_paid_once_and_a_recurring_one_every_month()
    {
        await using var w = new HrTestWorld();
        await Setup(w);
        var ama = w.Person("Ama");
        Salary(w, ama, 3_000);
        w.Db.AddRange(
            new PayrollAddition { Id = Guid.NewGuid(), EmployeeId = ama.Id, Type = PayrollAdditionType.Other, Amount = 50, EffectiveFrom = October },
            new PayrollDeduction { Id = Guid.NewGuid(), EmployeeId = ama.Id, Amount = 20, EffectiveFrom = October },
            new PayrollDeduction { Id = Guid.NewGuid(), EmployeeId = ama.Id, Amount = 7, IsRecurring = true, EffectiveFrom = October });
        static decimal Other(Payslip p) => p.LineItems.Where(l => l.Type == PayslipLineItemType.OtherDeduction).Sum(l => l.Amount);
        var first = await Slip(w, ama, then: PayrollRunStatus.Approved);
        Assert.Equal((50m, 27m), (first.TotalAdditions, Other(first)));
        var second = await Slip(w, ama, October.AddMonths(1));
        Assert.Equal((0m, 7m), (second.TotalAdditions, Other(second)));
    }

    [Fact]
    public async Task A_payroll_is_out_of_date_once_somebody_leaves_or_takes_unpaid_leave()
    {
        await using var w = new HrTestWorld();
        await Setup(w);
        var (ama, kofi) = (w.Person("Ama"), w.Person("Kofi"));
        Salary(w, ama, 3_100);
        Salary(w, kofi, 3_100);
        var (run, _) = await Submit(w);
        Assert.Null(await PayrollControls.MayNotApprove(w.Db, run, Guid.NewGuid()));

        (kofi.Status, kofi.ExitDate) = (EmployeeStatus.Inactive, October.AddDays(9));
        await w.Db.SaveChangesAsync();
        var refused = await PayrollControls.MayNotApprove(w.Db, run, Guid.NewGuid());
        Assert.Equal("PayrollRun.Outdated", refused.Code);
        Assert.Contains("Kofi Test", refused.Description);
        Assert.DoesNotContain("Ama", refused.Description);
    }

    [Fact]
    public async Task Checks_name_final_pay_months_paid_wrongly_and_missing_numbers()
    {
        await using var w = new HrTestWorld();
        await Setup(w);
        var (ama, kofi) = (w.Person("Ama"), w.Person("Kofi"));
        (ama.SsnitNumber, ama.GhanaCardNumber) = ("C1", "GHA-1");
        Salary(w, ama, 3_100);
        Salary(w, kofi, 3_100);
        await Submit(w, then: PayrollRunStatus.Approved);
        // Kofi left on 10 October, but it was recorded after October was paid in full.
        (kofi.Status, kofi.ExitDate) = (EmployeeStatus.Inactive, October.AddDays(9));
        var november = new PayrollRun { Id = Guid.NewGuid(), PeriodStart = October.AddMonths(1), PeriodEnd = October.AddMonths(2).AddDays(-1) };
        w.Db.Add(november);
        await w.Db.SaveChangesAsync();
        var check = Assert.Single((await Payroll(w).GetPayrollRunChecks(november.Id)).Value);
        Assert.Equal("Kofi Test", check.EmployeeName);
        Assert.Contains("October 2026 was paid for 31 of 31 days, but the records now give 10", check.Message);

        kofi.ExitDate = October.AddMonths(1).AddDays(4);
        await w.Db.SaveChangesAsync();
        var checks = (await Payroll(w).GetPayrollRunChecks(november.Id)).Value;
        Assert.Contains(checks, c => c.Message.Contains("final pay"));
        Assert.Contains(checks, c => c.Message.Contains("no TIN or Ghana Card number and no SSNIT number"));
    }

    [Fact]
    public async Task Returns_wait_for_approval_and_for_everyone_to_have_the_number_they_need()
    {
        await using var w = new HrTestWorld();
        await Setup(w);
        var ama = w.Person("Ama");
        Salary(w, ama, 5_000, housing: 2_000);
        var (run, _) = await Submit(w);
        Assert.Equal("PayrollRun.NotApproved", (await Payroll(w).ExportPayeReturn(run.Id, Csv)).Error.Code);
        run.Status = PayrollRunStatus.Approved;
        await w.Db.SaveChangesAsync();
        Assert.Equal("PayrollReturn.MissingNumber", (await Payroll(w).ExportSsnitReturn(run.Id, Csv)).Error.Code);

        (ama.SsnitNumber, ama.GhanaCardNumber) = ("C123", "GHA-1");
        await w.Db.SaveChangesAsync();
        static string Text(Result<FileExportResult> file) => Encoding.UTF8.GetString(file.Value.FileBytes);
        Assert.Contains("1,C123,Test,Ama,Ama,5000.00,275.00,650.00,250.00,675.00", Text(await Payroll(w).ExportSsnitReturn(run.Id, Csv)));
        Assert.Contains("GHA-1,Test Ama", Text(await Payroll(w).ExportPayeReturn(run.Id, Csv)));
        Assert.Contains("1285.75", Text(await Payroll(w).ExportAnnualPayeReturn(2026, Csv)));
        Assert.Equal("PayeReturn.Empty", (await Payroll(w).ExportAnnualPayeReturn(2025, Csv)).Error.Code);
    }

    [Fact]
    public async Task A_payroll_covers_one_month_and_rules_and_rates_are_checked()
    {
        await using var w = new HrTestWorld();
        var payroll = Payroll(w);
        async Task<Result<Guid>> Run(DateTime from, DateTime to) => await payroll.CreatePayrollRun(new() { PeriodStart = from, PeriodEnd = to }, Preparer);
        Assert.Equal("PayrollRun.InvalidPeriod", (await Run(October, October.AddDays(13))).Error.Code);
        Assert.True((await Run(October, October.AddDays(30))).IsSuccess);
        Assert.Equal("PayrollRun.Overlapping", (await Run(October.AddDays(25), October.AddMonths(1).AddDays(24))).Error.Code);

        var rules = (await payroll.GetPayrollRules()).Value;
        Assert.Equal((PartMonthRule.CalendarDays, 5m, 15m, 18_000m), (rules.PartMonth, rules.BonusTaxRate, rules.BonusLimitPercent, rules.OvertimeIncomeLimit));
        rules.CasualTaxRate = 101;
        Assert.Equal("PayrollRules.Percentage", (await payroll.UpdatePayrollRules(rules)).Error.Code);
        (rules.CasualTaxRate, rules.PartMonth) = (5, PartMonthRule.WorkingDays);
        Assert.True((await payroll.UpdatePayrollRules(rules)).IsSuccess);
        Assert.Equal(PartMonthRule.WorkingDays, (await payroll.GetPayrollRules()).Value.PartMonth);

        var rate = new CreateSsnitRateRequest { EmployeeRate = 5.5m, EmployerRate = 13, Tier2Rate = 5, InsurableEarningsCeiling = 69_000, EffectiveFrom = October };
        Assert.True((await payroll.CreateSsnitRate(rate)).IsSuccess);
        Assert.Equal("SsnitRate.Exists", (await payroll.CreateSsnitRate(rate)).Error.Code);

        var ama = w.Person("Ama");
        await w.Db.SaveChangesAsync();
        var salary = new CreateEmployeeCompensationRequest { EmployeeId = ama.Id, BasicSalary = 1_000, EffectiveFrom = October, Tier3VoluntaryEnrolled = true };
        Assert.Equal("Compensation.Tier3", (await payroll.CreateOrUpdateCompensation(salary, Preparer)).Error.Code);
        salary.Tier3Rate = 5;
        Assert.True((await payroll.CreateOrUpdateCompensation(salary, Preparer)).IsSuccess);
        salary.EffectiveFrom = October.AddDays(-1);
        Assert.Equal("Compensation.EffectiveFrom", (await payroll.CreateOrUpdateCompensation(salary, Preparer)).Error.Code);
    }
}
