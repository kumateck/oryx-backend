using System.Text;
using APP.IRepository;
using APP.Repository;
using APP.Services;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.AttendanceRecords;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Payroll;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>Payroll leaves nobody out quietly, is never approved by itself, and always needs a second person.</summary>
public sealed class PayrollControlTests
{
    private static readonly DateTime Start = new(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime End = new(2026, 10, 31, 0, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Clerk = Guid.NewGuid();
    private static readonly Guid Preparer = Guid.NewGuid();
    private static readonly Guid Manager = Guid.NewGuid();

    private static PayrollRepository Payroll(HrTestWorld w) =>
        new(w.Db, HrTestWorld.Mapper, HrTestWorld.Stub<IApprovalRepository>(), new PayrollCalculationService(w.Db));

    private static async Task<PayrollRun> Run(HrTestWorld w, bool workflow = true, bool rates = true)
    {
        var run = new PayrollRun { Id = Guid.NewGuid(), PeriodStart = Start, PeriodEnd = End };
        w.Db.Add(run);
        if (workflow)
            w.Db.Add(new Approval
            {
                Id = Guid.NewGuid(), ItemType = nameof(PayrollRun), ApprovalStages = [new ApprovalStage { Id = Guid.NewGuid(), Required = true, UserId = Manager, Order = 1 }],
            });
        if (rates)
            w.Db.AddRange(new PayeTaxBand { Id = Guid.NewGuid(), LowerBound = 0, Rate = 10, EffectiveFrom = Start.AddYears(-1) },
                new SsnitRate { Id = Guid.NewGuid(), EmployeeRate = 5.5m, EmployerRate = 13, Tier2Rate = 5, InsurableEarningsCeiling = 100000, EffectiveFrom = Start.AddYears(-1) });
        w.SignedIn = Preparer;
        await w.Db.SaveChangesAsync();
        return run;
    }

    private static async Task Salary(HrTestWorld w, Employee person, decimal amount = 1000, string? account = "001")
    {
        w.SignedIn = Clerk;
        w.Db.Add(new EmployeeCompensation
        {
            Id = Guid.NewGuid(), EmployeeId = person.Id, BasicSalary = amount, BankName = "Bank", BankBranch = "Accra, Ring Road", BankAccountNumber = account,
            EffectiveFrom = Start.AddMonths(-1),
        });
        await w.Db.SaveChangesAsync();
        w.SignedIn = Preparer;
    }

    [Fact]
    public async Task Without_an_approval_workflow_a_payroll_is_neither_submitted_nor_approved()
    {
        await using var w = new HrTestWorld();
        await Salary(w, w.Person("Ama"));
        var run = await Run(w, workflow: false);

        Assert.Equal("PayrollRun.NoWorkflow", (await Payroll(w).SubmitPayrollRunForApproval(run.Id, Preparer)).Error.Code);
        var approvals = new ApprovalRepository(w.Db, null!, null!, null!, NullLogger<ApprovalRepository>.Instance, null!, new NoOpProductionActivityStepEventPublisher());
        await Assert.ThrowsAnyAsync<Exception>(() => approvals.CreateInitialApprovalsAsync(nameof(PayrollRun), run.Id));
        Assert.False((await w.Db.PayrollRuns.AsNoTracking().SingleAsync()).Approved);
    }

    [Fact]
    public async Task Someone_without_a_salary_stops_the_submission_and_is_named()
    {
        await using var w = new HrTestWorld();
        await Salary(w, w.Person("Ama"));
        w.Person("Kofi");
        w.Person("Later", End.AddDays(5));
        var run = await Run(w);

        var refused = await Payroll(w).SubmitPayrollRunForApproval(run.Id, Preparer);
        Assert.Equal("PayrollRun.MissingCompensation", refused.Error.Code);
        Assert.Contains("Kofi Test", refused.Error.Description);
        Assert.DoesNotContain("Later", refused.Error.Description);
        Assert.Empty(w.Db.Payslips);
        Assert.Equal(PayrollRunStatus.Draft, run.Status);
    }

    [Fact]
    public async Task Missing_tax_bands_stop_the_submission()
    {
        await using var w = new HrTestWorld();
        await Salary(w, w.Person("Ama"));
        var run = await Run(w, rates: false);
        Assert.Equal("PayrollRun.CannotCalculate", (await Payroll(w).SubmitPayrollRunForApproval(run.Id, Preparer)).Error.Code);
        Assert.Empty(w.Db.Payslips);
    }

    [Fact]
    public async Task Submitting_again_after_a_rejection_replaces_the_payslips()
    {
        await using var w = new HrTestWorld();
        var ama = w.Person("Ama");
        await Salary(w, ama);
        var deduction = new PayrollDeduction { Id = Guid.NewGuid(), EmployeeId = ama.Id, Description = "Loan", Amount = 100, EffectiveFrom = Start };
        w.Db.Add(deduction);
        var run = await Run(w);
        Assert.True((await Payroll(w).SubmitPayrollRunForApproval(run.Id, Preparer)).IsSuccess);
        var before = (await w.Db.Payslips.AsNoTracking().SingleAsync()).NetPay;

        run.Status = PayrollRunStatus.Draft;
        await w.Db.SaveChangesAsync();
        Assert.True((await Payroll(w).DeletePayrollDeduction(deduction.Id, Clerk)).IsSuccess);
        Assert.True((await Payroll(w).SubmitPayrollRunForApproval(run.Id, Preparer)).IsSuccess);

        // The deleted deduction no longer counts, and the first payslip is no longer part of the run.
        Assert.Equal(before + 100, (await w.Db.Payslips.AsNoTracking().SingleAsync()).NetPay);
        Assert.Equal(1, (await Payroll(w).GetPayrollRun(run.Id)).Value.EmployeeCount);
        Assert.Equal(PayrollRunStatus.PendingApproval, run.Status);
    }

    [Fact]
    public async Task The_preparer_and_anyone_who_changed_pay_cannot_approve()
    {
        await using var w = new HrTestWorld();
        await Salary(w, w.Person("Ama"));
        var run = await Run(w);
        Assert.Equal("PayrollRun.InvalidStatus", (await PayrollControls.MayNotApprove(w.Db, run, Manager)).Code);
        Assert.True((await Payroll(w).SubmitPayrollRunForApproval(run.Id, Preparer)).IsSuccess);

        Assert.Equal("PayrollRun.OwnRun", (await PayrollControls.MayNotApprove(w.Db, run, Preparer)).Code);
        Assert.Equal("PayrollRun.OwnPayChange", (await PayrollControls.MayNotApprove(w.Db, run, Clerk)).Code);
        Assert.Null(await PayrollControls.MayNotApprove(w.Db, run, Manager));

        var change = Assert.Single((await Payroll(w).GetPayrollRunPayChanges(run.Id)).Value);
        Assert.Equal((PayChangeKind.Salary, 1000m, Clerk, "Ama Test"), (change.Kind, change.Amount, change.ChangedById, change.EmployeeName));
    }

    [Fact]
    public async Task Nobody_changes_their_own_pay()
    {
        await using var w = new HrTestWorld();
        var ama = w.Person("Ama");
        ama.UserId = Clerk;
        await w.Db.SaveChangesAsync();
        var request = new CreatePayrollDeductionRequest { EmployeeId = ama.Id, Amount = 5, EffectiveFrom = Start };

        Assert.Equal("Payroll.OwnPay", (await Payroll(w).CreatePayrollDeduction(request, Clerk)).Error.Code);
        var other = await Payroll(w).CreatePayrollDeduction(request, Manager);
        Assert.True(other.IsSuccess);
        Assert.Equal("Payroll.OwnPay", (await Payroll(w).DeletePayrollDeduction(other.Value, Clerk)).Error.Code);
    }

    [Fact]
    public async Task Bank_advice_waits_for_approval_and_for_everyone_to_have_an_account()
    {
        await using var w = new HrTestWorld();
        var (ama, kofi) = (w.Person("Ama"), w.Person("Kofi"));
        await Salary(w, ama);
        await Salary(w, kofi, account: null);
        var run = await Run(w);
        await Payroll(w).SubmitPayrollRunForApproval(run.Id, Preparer);
        var csv = new FileFormat { FileType = "csv" };
        Assert.Equal("PayrollRun.NotApproved", (await Payroll(w).ExportBankAdvice(run.Id, csv)).Error.Code);

        run.Status = PayrollRunStatus.Approved;
        await w.Db.SaveChangesAsync();
        var refused = await Payroll(w).ExportBankAdvice(run.Id, csv);
        Assert.Equal("PayrollRun.MissingBankDetails", refused.Error.Code);
        Assert.Contains("Kofi Test", refused.Error.Description);

        (await w.Db.EmployeeCompensations.SingleAsync(c => c.EmployeeId == kofi.Id)).BankAccountNumber = "002";
        await w.Db.SaveChangesAsync();
        Assert.Contains("\"Accra, Ring Road\",001", Encoding.UTF8.GetString((await Payroll(w).ExportBankAdvice(run.Id, csv)).Value.FileBytes));
    }
}
