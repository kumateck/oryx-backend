using System.Reflection;
using APP.IRepository;
using APP.Repository;
using APP.Services;
using APP.Services.Background;
using APP.Services.StaffLoans;
using APP.Utils;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Leavers;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Payroll;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.StaffLoans;
using DOMAIN.Entities.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>A loan is asked for, approved by one person, paid out by another and taken back through payroll.</summary>
public sealed class StaffLoanTests
{
    private static readonly string[] Asks = [PermissionKeys.CanViewOwnLoans, PermissionKeys.CanRequestOwnLoan];
    private static readonly string[] Decides = [PermissionKeys.CanApproveStaffLoan, PermissionKeys.CanRejectStaffLoan, PermissionKeys.CanCancelStaffLoan, PermissionKeys.CanCreateStaffLoan];
    private static readonly string[] Pays = [PermissionKeys.CanPayOutStaffLoan, PermissionKeys.CanChangeStaffLoanPlan, PermissionKeys.CanRecordStaffLoanRepayment,
        PermissionKeys.CanDeleteStaffLoanRepayment, PermissionKeys.CanWriteOffStaffLoan];
    private static readonly DateTime Now = HrTestWorld.Today;
    private static readonly DateTime Month = StaffLoanBook.MonthOf(HrTestWorld.Today);

    private static AskStaffLoanRequest Loan(decimal amount = 1000, int months = 3) => new() { Amount = amount, Months = months, Reason = "School fees" };
    private static AskStaffLoanRequest Advance(decimal amount) => new() { Kind = StaffLoanKind.Advance, Amount = amount, Reason = "Rent" };

    [Fact]
    public async Task Payroll_takes_a_loan_back_month_by_month_until_nothing_is_owed()
    {
        await using var w = await World.Create();
        var id = await w.PaidOut(Loan());

        var loan = await w.Read(id);
        Assert.Equal([333.33m, 333.33m, 333.34m], loan.Plan.Select(item => item.Amount));
        Assert.Equal([Month, Month.AddMonths(1), Month.AddMonths(2)], loan.Plan.Select(item => item.Month));
        Assert.Equal((0m, 1000m), (loan.Repaid, loan.Balance));

        var first = await w.Payroll(0, PayrollRunStatus.PendingApproval);
        loan = await w.Read(id);
        Assert.Equal((0m, 333.33m, 1000m, StaffLoanMonthState.InPayroll), (loan.Repaid, loan.InPayroll, loan.Balance, loan.Plan[0].State));

        await w.Set(first, PayrollRunStatus.Cancelled);
        Assert.Equal(StaffLoanMonthState.Planned, (await w.Read(id)).Plan[0].State);

        await w.Payroll(0, PayrollRunStatus.Approved);
        await w.Payroll(1, PayrollRunStatus.Processed);
        loan = await w.Read(id);
        Assert.Equal((666.66m, 333.34m), (loan.Repaid, loan.Balance));
        Assert.Equal(id, Assert.Single((await w.Loans.GetLoans(StaffLoanStage.Repaying, null, 1, 10)).Value.Data).Id);

        await w.Payroll(2, PayrollRunStatus.Approved);
        Assert.Equal(0, (await w.Read(id)).Balance);
        Assert.Empty((await w.Loans.GetLoans(StaffLoanStage.Repaying, null, 1, 10)).Value.Data);
        var closed = Assert.Single((await w.Loans.GetLoans(StaffLoanStage.Closed, "ama", 1, 10)).Value.Data);
        Assert.Equal((1000m, 0m), (closed.Repaid, closed.Balance));
        Assert.True((await w.Loans.Ask(Loan(), w.Me)).IsSuccess);
    }

    [Fact]
    public async Task The_limits_hold_for_what_is_asked_and_what_is_already_owed()
    {
        await using var w = await World.Create();
        Assert.Equal("StaffLoan.Amount", (await w.Loans.Ask(Loan(9000.01m, 12), w.Me)).Error.Code);
        Assert.Equal("StaffLoan.Months", (await w.Loans.Ask(Loan(1000, 13), w.Me)).Error.Code);
        Assert.Equal("StaffLoan.Monthly", (await w.Loans.Ask(Loan(3000, 3), w.Me)).Error.Code);
        Assert.Equal("StaffLoan.Amount", (await w.Loans.Ask(Advance(900.01m), w.Me)).Error.Code);
        Assert.Equal("StaffLoan.Amount", (await w.Loans.Ask(Loan(10.005m), w.Me)).Error.Code);
        Assert.Equal("StaffLoan.Amount", (await w.Loans.Ask(Loan(-5), w.Me)).Error.Code);
        Assert.Equal("StaffLoan.Reason", (await w.Loans.Ask(new() { Amount = 100, Months = 1 }, w.Me)).Error.Code);

        Assert.True((await w.Loans.Ask(Loan(2400, 3), w.Me)).IsSuccess);
        Assert.Equal("StaffLoan.Open", (await w.Loans.Ask(Loan(100, 1), w.Me)).Error.Code);
        // 800 of the 990 a month is spoken for, so an advance within its own limit is still too much.
        Assert.Equal("StaffLoan.Monthly", (await w.Loans.Ask(Advance(200), w.Me)).Error.Code);
        Assert.True((await w.Loans.Ask(Advance(190), w.Me)).IsSuccess);
        Assert.Equal(0, (await w.Loans.GetMine(w.Me)).Value.LargestMonth);
    }

    [Fact]
    public async Task New_staff_leavers_and_people_without_pay_cannot_have_one()
    {
        await using var w = await World.Create();
        var hr = await w.User(Decides);
        var fresh = w.Hr.Person("Kojo", Now.AddMonths(-2));
        var unpaid = w.Hr.Person("Esi");
        var gone = w.Hr.Person("Yaw");
        gone.Status = EmployeeStatus.Inactive;
        await w.Pay(fresh.Id);
        await w.Pay(gone.Id);
        foreach (var person in new[] { fresh, unpaid, gone })
            Assert.Equal("StaffLoan.Blocked", (await w.Loans.Create(For(person.Id), hr)).Error.Code);
        // Whoever enters a loan may not be allowed to see pay, so the refusal states no amount.
        Assert.DoesNotContain("9,000", (await w.Loans.Create(For(w.Ama, 9500), hr)).Error.Description);
    }

    [Fact]
    public async Task One_person_enters_another_approves_and_a_third_pays()
    {
        await using var w = await World.Create();
        var (one, two) = (await w.User([.. Decides, .. Pays]), await w.User([.. Decides, .. Pays]));
        w.Hr.SignedIn = one;
        var id = (await w.Loans.Create(For(w.Ama), one)).Value;
        Assert.Equal("StaffLoan.OwnEntry", (await w.Loans.Approve(id, new(), one)).Error.Code);
        Assert.True((await w.Loans.Approve(id, new(), two)).IsSuccess);
        Assert.Equal("StaffLoan.OwnApproval", (await w.Loans.PayOut(id, Payment(), two)).Error.Code);
        Assert.True((await w.Loans.PayOut(id, Payment(), one)).IsSuccess);
        Assert.Equal("StaffLoan.Status", (await w.Loans.PayOut(id, Payment(), one)).Error.Code);
        Assert.Equal("StaffLoan.Status", (await w.Loans.Cancel(id, new() { Note = "Late" }, two)).Error.Code);
    }

    [Fact]
    public async Task Nobody_handles_their_own_loan_or_acts_without_the_key()
    {
        await using var w = await World.Create();
        await w.Grant(w.Me, [.. Decides, .. Pays]);
        var none = await w.User([]);
        var id = (await w.Loans.Ask(Loan(), w.Me)).Value;
        Assert.Equal("StaffLoan.Own", (await w.Loans.Create(For(w.Ama), w.Me)).Error.Code);
        Assert.Equal("StaffLoan.Own", (await w.Loans.Approve(id, new(), w.Me)).Error.Code);
        Assert.Equal("StaffLoan.Own", (await w.Loans.Reject(id, new() { Note = "No" }, w.Me)).Error.Code);
        Assert.Equal("StaffLoan.Permission", (await w.Loans.Create(For(w.Ama), none)).Error.Code);
        Assert.Equal("StaffLoan.Permission", (await w.Loans.Approve(id, new(), none)).Error.Code);
        Assert.Equal("StaffLoan.Permission", (await w.Loans.Reject(id, new() { Note = "No" }, none)).Error.Code);
        Assert.Equal("StaffLoan.Permission", (await w.Loans.Cancel(id, new() { Note = "No" }, none)).Error.Code);
        Assert.Equal("StaffLoan.NotFound", (await w.Loans.Withdraw(id, none)).Error.Code);
        Assert.Equal("StaffLoan.Permission", (await w.Loans.SaveRules(Rules(), none)).Error.Code);

        var paid = await w.PaidOut(id);
        foreach (var (who, code) in new[] { (w.Me, "StaffLoan.Own"), (none, "StaffLoan.Permission") })
        {
            Assert.Equal(code, (await w.Loans.ChangePlan(paid, Plan(1), who)).Error.Code);
            Assert.Equal(code, (await w.Loans.RecordRepayment(paid, new() { Amount = 1, PaidOn = Now }, who)).Error.Code);
            Assert.Equal(code, (await w.Loans.WriteOff(paid, new() { Note = "Gone" }, who)).Error.Code);
        }
        Assert.Null((await w.Loans.GetMine(none)).Value.Blocked);
        Assert.False((await w.Loans.GetMine(none)).Value.IsEmployee);
    }

    [Fact]
    public async Task Money_paid_by_hand_shortens_the_plan_and_can_be_taken_back()
    {
        await using var w = await World.Create();
        var id = await w.PaidOut(Loan(900, 3));
        var payer = await w.User(Pays);
        await w.Payroll(0, PayrollRunStatus.PendingApproval);
        Assert.Equal("StaffLoan.TooMuch", (await w.Loans.RecordRepayment(id, new() { Amount = 600.01m, PaidOn = Now }, payer)).Error.Code);
        Assert.Equal("StaffLoan.PaidOn", (await w.Loans.RecordRepayment(id, new() { Amount = 10, PaidOn = Now.AddDays(1) }, payer)).Error.Code);

        var repayment = (await w.Loans.RecordRepayment(id, new() { Amount = 400, PaidOn = Now, Reference = "R1" }, payer)).Value;
        var loan = await w.Read(id);
        Assert.Equal([300m, 200m], loan.Plan.Select(item => item.Amount));
        Assert.Equal((400m, 500m), (loan.Repaid, loan.Balance));

        Assert.True((await w.Loans.RemoveRepayment(id, repayment, payer)).IsSuccess);
        loan = await w.Read(id);
        Assert.Equal([300m, 200m, 400m], loan.Plan.Select(item => item.Amount));
        Assert.Equal((0m, 900m), (loan.Repaid, loan.Balance));
        Assert.Empty(loan.Repayments);
    }

    [Fact]
    public async Task The_plan_moves_only_what_no_payroll_holds()
    {
        await using var w = await World.Create();
        var id = await w.PaidOut(Loan(900, 3));
        var payer = await w.User(Pays);
        await w.Payroll(0, PayrollRunStatus.PendingApproval);
        Assert.Equal("StaffLoan.FirstMonth", (await w.Loans.ChangePlan(id, Plan(2), payer)).Error.Code);
        Assert.True((await w.Loans.ChangePlan(id, Plan(4, 2), payer)).IsSuccess);
        var loan = await w.Read(id);
        Assert.Equal([300m, 150m, 150m, 150m, 150m], loan.Plan.Select(item => item.Amount));
        Assert.Equal(Month.AddMonths(2), loan.Plan[1].Month);
        Assert.Equal("Asked for more time", loan.PlanReason);
        Assert.Equal("StaffLoan.InPayroll", (await w.Loans.WriteOff(id, new() { Note = "Gone" }, payer)).Error.Code);
    }

    [Fact]
    public async Task The_rest_can_come_from_final_pay_and_the_payroll_says_when_it_does_not()
    {
        await using var w = await World.Create();
        var id = await w.PaidOut(Loan(2700, 3));
        var payer = await w.User(Pays);
        Assert.Equal("StaffLoan.Monthly", (await w.Loans.ChangePlan(id, Plan(1), payer)).Error.Code);
        w.Db.Add(new LeaverCase { Id = Guid.NewGuid(), EmployeeId = w.Ama, LastDay = Now, NoticeDate = Now });
        var ama = await w.Db.Employees.SingleAsync(item => item.Id == w.Ama);
        (ama.Status, ama.ExitDate) = (EmployeeStatus.Inactive, Month);
        await w.Db.SaveChangesAsync();

        var run = await w.Payroll(0, PayrollRunStatus.PendingApproval);
        Assert.Contains(await PayrollChecks.ForRun(w.Db, run), check => check.Message.StartsWith("Still owes 1,800.00 on a staff loan"));
        await w.Set(run, PayrollRunStatus.Cancelled);

        Assert.True((await w.Loans.ChangePlan(id, Plan(1), payer)).IsSuccess);
        run = await w.Payroll(0, PayrollRunStatus.PendingApproval);
        Assert.DoesNotContain(await PayrollChecks.ForRun(w.Db, run), check => check.Message.Contains("staff loan"));
        Assert.Equal(2700, (await w.Read(id)).InPayroll);
    }

    [Fact]
    public async Task Writing_off_closes_the_loan_and_stops_the_deductions()
    {
        await using var w = await World.Create();
        var id = await w.PaidOut(Loan(900, 3));
        await w.Payroll(0, PayrollRunStatus.Approved);
        var payer = await w.User(Pays);
        Assert.Equal("StaffLoan.Note", (await w.Loans.WriteOff(id, new(), payer)).Error.Code);
        Assert.True((await w.Loans.WriteOff(id, new() { Note = "Died" }, payer)).IsSuccess);
        var loan = await w.Read(id);
        Assert.Equal((StaffLoanStatus.WrittenOff, 600m, 300m, 0m), (loan.Status, loan.WrittenOff, loan.Repaid, loan.Balance));
        Assert.Single(loan.Plan);
        Assert.Equal(id, Assert.Single((await w.Loans.GetLoans(StaffLoanStage.Closed, null, 1, 10)).Value.Data).Id);
    }

    [Fact]
    public async Task A_loan_deduction_is_real_in_payroll_and_locked_outside_the_loan()
    {
        await using var w = await World.Create();
        await w.PaidOut(Loan(900, 3));
        var pay = new PayrollRepository(w.Db, HrTestWorld.Mapper, HrTestWorld.Stub<IApprovalRepository>(), HrTestWorld.Stub<IPayrollCalculationService>());
        var deduction = await w.Db.PayrollDeductions.AsNoTracking().FirstAsync();
        Assert.Equal((PayrollDeductionType.LoanRepayment, false), (deduction.Type, deduction.IsRecurring));
        Assert.Equal("PayrollDeduction.StaffLoan", (await pay.DeletePayrollDeduction(deduction.Id, Guid.NewGuid())).Error.Code);
        Assert.NotNull(Assert.IsType<List<PayrollDeductionDto>>((await pay.GetPayrollDeductions(w.Ama, 1, 1)).Value.Data.ToList())[0].StaffLoanId);

        // Whoever paid it out changed this month's pay, so they cannot approve the payroll that takes it.
        var run = await w.Payroll(0, PayrollRunStatus.PendingApproval);
        Assert.Equal("PayrollRun.OwnPayChange", (await PayrollControls.MayNotApprove(w.Db, run, w.Payer)).Code);
        // Only this month's part belongs to this payroll.
        Assert.Equal(300, await PayrollItems.Deductions(w.Db, run).SumAsync(item => item.Amount));
    }

    [Fact]
    public async Task Requests_are_checked_again_when_approved_and_rules_can_change()
    {
        await using var w = await World.Create();
        var (hr, manager) = (await w.User(Decides), await w.User([PermissionKeys.CanManageStaffLoanRules]));
        var id = (await w.Loans.Ask(Loan(2400, 3), w.Me)).Value;
        Assert.Equal("StaffLoanRules.Monthly", (await w.Loans.SaveRules(Rules(monthly: 0), manager)).Error.Code);
        Assert.True((await w.Loans.SaveRules(new() { LoanMonthsOfSalary = 0, LongestMonths = 12, AdvancePercent = 0, MonthlyPercent = 33 }, manager)).IsSuccess);
        Assert.Equal("StaffLoan.Stopped", (await w.Loans.Ask(Advance(10), w.Me)).Error.Code);
        Assert.Equal("StaffLoan.Stopped", (await w.Loans.Approve(id, new(), hr)).Error.Code);
        Assert.True((await w.Loans.SaveRules(Rules(monthly: 20), manager)).IsSuccess);
        Assert.Equal(20, (await w.Loans.GetRules()).Value.MonthlyPercent);
        Assert.Equal("StaffLoan.Monthly", (await w.Loans.Approve(id, new(), hr)).Error.Code);
        Assert.True((await w.Loans.SaveRules(Rules(monthly: 30), manager)).IsSuccess);
        Assert.Single(w.Db.StaffLoanRules);
        Assert.True((await w.Loans.Approve(id, new(), hr)).IsSuccess);
        Assert.True((await w.Loans.Cancel(id, new() { Note = "Changed their mind" }, hr)).IsSuccess);
        Assert.Equal("StaffLoan.Status", (await w.Loans.PayOut(id, Payment(), await w.User(Pays))).Error.Code);
    }

    [Fact]
    public async Task Alerts_reach_the_next_person_and_never_state_the_amount()
    {
        await using var w = await World.Create();
        await w.User(Decides);
        await w.PaidOut(Loan(1234, 3));
        var told = ((Alerts)w.Worker).Sent;
        Assert.Contains(told, item => item.Type == NotificationType.StaffLoan && item.Message.Contains("waits for a decision"));
        Assert.Contains(told, item => item.Type == NotificationType.StaffLoan && item.Message.Contains("can be paid out"));
        Assert.Equal(2, told.Count(item => item.Type == NotificationType.OwnStaffLoan));
        Assert.DoesNotContain(told, item => item.Message.Contains("1234") || item.Message.Contains("1,234"));
    }

    private static CreateStaffLoanRequest For(Guid person, decimal amount = 900) => new() { EmployeeId = person, Amount = amount, Months = 3, Reason = "School fees" };
    private static PayOutStaffLoanRequest Payment() => new() { PaidOn = DateTime.UtcNow.Date, FirstMonth = Month, Reference = "TR-1" };
    private static ChangeStaffLoanPlanRequest Plan(int months, int start = 0) => new() { FirstMonth = Month.AddMonths(start), Months = months, Reason = "Asked for more time" };
    private static StaffLoanRulesDto Rules(decimal monthly = 33) => new() { LoanMonthsOfSalary = 3, LongestMonths = 12, AdvancePercent = 30, MonthlyPercent = monthly, ServiceMonths = 6 };

    private sealed class World : IAsyncDisposable
    {
        public HrTestWorld Hr { get; } = new();
        public INFRASTRUCTURE.Context.ApplicationDbContext Db => Hr.Db;
        public IBackgroundWorkerService Worker { get; } = DispatchProxy.Create<IBackgroundWorkerService, Alerts>();
        public StaffLoanRepository Loans => new(Db, Worker);
        public Guid Me { get; private set; }
        public Guid Ama { get; private set; }
        public Guid Payer { get; private set; }

        public static async Task<World> Create()
        {
            var w = new World();
            w.Me = await w.User(Asks);
            var person = w.Hr.Person("Ama");
            (person.UserId, w.Ama) = (w.Me, person.Id);
            await w.Pay(person.Id);
            return w;
        }

        public async Task Pay(Guid person)
        {
            Db.Add(new EmployeeCompensation { Id = Guid.NewGuid(), EmployeeId = person, BasicSalary = 3000, BankName = "Bank", BankAccountNumber = "001", EffectiveFrom = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc) });
            await Db.SaveChangesAsync();
        }

        public async Task<Guid> PaidOut(AskStaffLoanRequest request) => await PaidOut((await Loans.Ask(request, Me)).Value);

        public async Task<Guid> PaidOut(Guid id)
        {
            var hr = await User(Decides);
            Payer = await User(Pays);
            Assert.True((await Loans.Approve(id, new(), hr)).IsSuccess);
            Hr.SignedIn = Payer;
            Assert.True((await Loans.PayOut(id, Payment(), Payer)).IsSuccess);
            return id;
        }

        public async Task<StaffLoanDto> Read(Guid id) => (await Loans.GetLoan(id, Payer)).Value;

        /// <summary>A payroll some months from now that takes what the real one would.</summary>
        public async Task<PayrollRun> Payroll(int ahead, PayrollRunStatus status)
        {
            var start = Month.AddMonths(ahead);
            var run = new PayrollRun { Id = Guid.NewGuid(), PeriodStart = start, PeriodEnd = start.AddMonths(1).AddDays(-1), Status = status };
            var taken = await PayrollItems.Deductions(Db, run).AsNoTracking().Where(item => item.EmployeeId == Ama).ToListAsync();
            Db.AddRange(run, new Payslip
            {
                Id = Guid.NewGuid(), PayrollRunId = run.Id, EmployeeId = Ama, NetPay = 1,
                LineItems = taken.Select(item => new PayslipLineItem { Id = Guid.NewGuid(), Type = PayslipLineItemType.OtherDeduction, Amount = item.Amount, PayrollDeductionId = item.Id }).ToList(),
            });
            await Db.SaveChangesAsync();
            return run;
        }

        public async Task Set(PayrollRun run, PayrollRunStatus status)
        {
            run.Status = status;
            await Db.SaveChangesAsync();
        }

        public async Task<Guid> User(string[] keys)
        {
            var user = new User { Id = Guid.NewGuid(), FirstName = "Efua", LastName = "Boateng" };
            Db.Add(user);
            await Grant(user.Id, keys);
            return user.Id;
        }

        public async Task Grant(Guid userId, string[] keys)
        {
            var role = new Role { Id = Guid.NewGuid(), Name = Guid.NewGuid().ToString() };
            Db.AddRange(role, new IdentityUserRole<Guid> { UserId = userId, RoleId = role.Id });
            var claimId = (await Db.RoleClaims.MaxAsync(claim => (int?)claim.Id) ?? 0) + 1;
            foreach (var key in keys)
            {
                Db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = claimId, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key });
                Db.PermissionTypes.Add(new PermissionType { RoleClaimId = claimId++, Key = key, Type = "Access" });
            }
            await Db.SaveChangesAsync();
        }

        public ValueTask DisposeAsync() => Hr.DisposeAsync();
    }

    public class Alerts : DispatchProxy
    {
        public List<(string Message, NotificationType Type)> Sent { get; } = [];
        protected override object? Invoke(MethodInfo? method, object?[]? arguments)
        {
            if (method?.Name == nameof(IBackgroundWorkerService.EnqueueNotification)) Sent.Add(((string)arguments![0]!, arguments.OfType<NotificationType>().First()));
            return null;
        }
    }
}
