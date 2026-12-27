using System.Reflection;
using APP.IRepository;
using APP.Repository;
using APP.Services;
using APP.Services.Background;
using APP.Utils;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.EmployeeDetailChanges;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Payroll;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>An employee reads their own payslips and asks for changes to their own details; somebody else decides.</summary>
public sealed class EmployeeDetailChangeTests
{
    private const string NewCard = "GHA-123456789-0";
    private static readonly string[] Asks = [PermissionKeys.CanViewOwnDetails, PermissionKeys.CanRequestOwnDetailChange];
    private static readonly string[] Decides = [PermissionKeys.CanViewEmployeeDetailChanges, PermissionKeys.CanApproveEmployeeDetailChange, PermissionKeys.CanRejectEmployeeDetailChange];
    private static readonly string[] Personal = [.. Decides, PermissionKeys.CanViewEmployeePrivateDetails, PermissionKeys.CanUpdateEmployeeInfo];
    private static readonly string[] Identity = [.. Decides, PermissionKeys.CanViewEmployeeIdentityNumbers, PermissionKeys.CanEditEmployeeIdentityNumbers];
    private static readonly string[] Bank = [.. Decides, PermissionKeys.CanViewEmployeeBankDetails, PermissionKeys.CanEditEmployeeBankDetails, PermissionKeys.CanManageCompensation];

    private static RequestDetailChangeRequest Phone(string number = "0241234567") => new() { PhoneNumber = number };
    private static RequestDetailChangeRequest Card(string number = NewCard) => new() { Kind = DetailChangeKind.Identity, GhanaCardNumber = number };
    private static RequestDetailChangeRequest Account(string? bank = null, string? account = "12345678") => new() { Kind = DetailChangeKind.Bank, BankName = bank, BankAccountNumber = account };

    [Fact]
    public async Task An_approved_request_updates_the_record_and_keeps_both_values()
    {
        await using var w = await World.Create();
        var hr = await w.User(Personal);
        var id = (await w.Changes.Request(new()
        {
            LastName = "Owusu", PhoneNumber = " 0241234567 ", MaritalStatus = MaritalStatus.Married, NextOfKin = new() { FullName = "Esi Owusu", ContactNumber = "0207654321" },
            Reason = "Married", Other = "Add my son Kwame",
        }, w.Me)).Value;
        Assert.Equal("0200000000", (await w.Reload()).PhoneNumber);

        Assert.True((await w.Changes.Approve(id, new() { Note = "Certificate seen" }, hr)).IsSuccess);

        var ama = await w.Reload();
        Assert.Equal(("Owusu", "0241234567", MaritalStatus.Married, "Esi Owusu", "0207654321"),
            (ama.LastName, ama.PhoneNumber, ama.MaritalStatus, ama.NextOfKin.FullName, ama.NextOfKin.ContactNumber));
        Assert.Equal("Owusu", (await w.Db.Users.SingleAsync(user => user.Id == w.Me)).LastName);
        var kept = Assert.Single((await w.Changes.GetMine(w.Me)).Value.Requests);
        Assert.Equal((DetailChangeStatus.Approved, "Certificate seen", "Add my son Kwame"), (kept.Status, kept.DecisionNote, kept.Other));
        var phone = kept.Lines.Single(line => line.Field == DetailField.PhoneNumber);
        Assert.Equal(("0200000000", "0241234567"), (phone.OldValue, phone.NewValue));
        Assert.Equal("DetailChange.Decided", (await w.Changes.Reject(id, new() { Note = "Late" }, hr)).Error.Code);
    }

    [Fact]
    public async Task Only_real_changes_are_asked_for_and_one_waits_at_a_time()
    {
        await using var w = await World.Create();
        Assert.Equal("DetailChange.Nothing", (await w.Changes.Request(Phone("0200000000"), w.Me)).Error.Code);
        Assert.Equal("DetailChange.PhoneNumber", (await w.Changes.Request(Phone("call me"), w.Me)).Error.Code);
        Assert.Equal("DetailChange.GhanaCardNumber", (await w.Changes.Request(Card("123"), w.Me)).Error.Code);
        Assert.Equal("DetailChange.Other", (await w.Changes.Request(new() { Kind = DetailChangeKind.Bank, BankAccountNumber = "12345678", Other = "Also" }, w.Me)).Error.Code);

        var id = (await w.Changes.Request(Phone(), w.Me)).Value;
        Assert.Equal("DetailChange.Waiting", (await w.Changes.Request(Phone("0555555555"), w.Me)).Error.Code);
        Assert.True((await w.Changes.Request(Card(), w.Me)).IsSuccess);
        Assert.True((await w.Changes.Withdraw(id, w.Me)).IsSuccess);
        Assert.True((await w.Changes.Request(Phone("0555555555"), w.Me)).IsSuccess);
        Assert.Equal("DetailChange.Decided", (await w.Changes.Withdraw(id, w.Me)).Error.Code);
    }

    [Fact]
    public async Task A_person_reads_and_takes_back_only_their_own()
    {
        await using var w = await World.Create();
        var id = (await w.Changes.Request(Phone(), w.Me)).Value;
        var other = await w.User(Asks);
        Assert.False((await w.Changes.GetMine(other)).Value.IsEmployee);
        Assert.Equal("DetailChange.NotEmployee", (await w.Changes.Request(Phone(), other)).Error.Code);
        Assert.Equal("DetailChange.NotFound", (await w.Changes.Withdraw(id, other)).Error.Code);

        w.Db.PermissionTypes.RemoveRange(w.Db.PermissionTypes);
        w.Db.RoleClaims.RemoveRange(w.Db.RoleClaims);
        await w.Db.SaveChangesAsync();
        Assert.Equal("DetailChange.Permission", (await w.Changes.Withdraw(id, w.Me)).Error.Code);
        Assert.Equal("DetailChange.Permission", (await w.Changes.Request(Card(), w.Me)).Error.Code);
    }

    [Fact]
    public async Task A_decision_needs_the_keys_of_that_group_and_a_second_person()
    {
        await using var w = await World.Create();
        var id = (await w.Changes.Request(Card(), w.Me)).Value;
        Assert.Equal("DetailChange.Group", (await w.Changes.Approve(id, new(), await w.User(Personal))).Error.Code);
        Assert.Equal("DetailChange.Group", (await w.Changes.Reject(id, new() { Note = "No" }, await w.User(Personal))).Error.Code);
        Assert.Equal("DetailChange.Permission", (await w.Changes.Approve(id, new(), await w.User([.. Identity.Except(Decides)]))).Error.Code);
        await w.Grant(w.Me, Identity);
        Assert.Equal("DetailChange.Own", (await w.Changes.Approve(id, new(), w.Me)).Error.Code);
        Assert.Equal("DetailChange.Own", (await w.Changes.Reject(id, new() { Note = "No" }, w.Me)).Error.Code);
        Assert.Null((await w.Reload()).GhanaCardNumber);

        var hr = await w.User(Identity);
        Assert.Equal("DetailChange.Note", (await w.Changes.Reject(id, new(), hr)).Error.Code);
        Assert.True((await w.Changes.Reject(id, new() { Note = "Bring the card" }, hr)).IsSuccess);
        Assert.Null((await w.Reload()).GhanaCardNumber);
    }

    [Fact]
    public async Task The_list_leaves_out_groups_the_reader_may_not_see()
    {
        await using var w = await World.Create();
        await w.Changes.Request(Phone(), w.Me);
        await w.Changes.Request(Card(), w.Me);
        async Task<List<DetailChangeKind>> Seen(string[] keys) => (await w.Changes.GetChanges(DetailChangeStatus.Waiting, 1, 20, await w.User(keys))).Value.Data.Select(row => row.Kind).ToList();
        Assert.Equal([DetailChangeKind.Personal], await Seen(Personal));
        Assert.Equal([DetailChangeKind.Identity], await Seen(Identity));
        Assert.Empty(await Seen(Decides));
        Assert.Empty((await w.Changes.GetChanges(DetailChangeStatus.Rejected, 1, 20, await w.User(Personal))).Value.Data);
    }

    [Fact]
    public async Task A_value_changed_since_or_held_by_somebody_else_is_not_overwritten()
    {
        await using var w = await World.Create();
        var hr = await w.User([.. Personal, .. Identity.Except(Decides)]);
        var phone = (await w.Changes.Request(Phone(), w.Me)).Value;
        var ama = await w.Db.Employees.SingleAsync(item => item.UserId == w.Me);
        ama.PhoneNumber = "0299999999";
        var card = (await w.Changes.Request(Card(), w.Me)).Value;
        w.Hr.Person("Kofi").GhanaCardNumber = NewCard.ToLower();
        await w.Db.SaveChangesAsync();

        Assert.Equal("DetailChange.Outdated", (await w.Changes.Approve(phone, new(), hr)).Error.Code);
        var taken = (await w.Changes.Approve(card, new(), hr)).Error;
        Assert.Equal("DetailChange.Taken", taken.Code);
        Assert.Contains("Kofi", taken.Description);
        Assert.Equal("0299999999", (await w.Reload()).PhoneNumber);
    }

    [Fact]
    public async Task An_approved_account_is_the_one_the_salary_is_paid_to()
    {
        await using var w = await World.Create();
        var finance = await w.User(Bank);
        Assert.Equal("DetailChange.NoPay", (await w.Changes.Request(Account(), w.Me)).Error.Code);
        await w.Pay();
        Assert.Equal("DetailChange.BankAccount", (await w.Changes.Request(Account("New Bank", null), w.Me)).Error.Code);
        var id = (await w.Changes.Request(Account("New Bank"), w.Me)).Value;
        Assert.Equal("DetailChange.Group", (await w.Changes.Approve(id, new(), await w.User([.. Bank.Except([PermissionKeys.CanManageCompensation])]))).Error.Code);

        var paying = await w.Payslip(PayrollRunStatus.Approved, 10);
        Assert.Equal("DetailChange.Paying", (await w.Changes.Approve(id, new(), finance)).Error.Code);
        paying.Status = PayrollRunStatus.Processed;
        await w.Db.SaveChangesAsync();
        Assert.True((await w.Changes.Approve(id, new(), finance)).IsSuccess);

        var pay = await w.Db.EmployeeCompensations.AsNoTracking().SingleAsync();
        Assert.Equal(("New Bank", "Accra", "12345678", 1000m), (pay.BankName, pay.BankBranch, pay.BankAccountNumber, pay.BasicSalary));
        Assert.Equal("12345678", (await w.Reload()).BankAccountNumber);

        // The next payroll shows the new account, and whoever approved it leaves that payroll to somebody else.
        var next = await w.Payslip(PayrollRunStatus.PendingApproval, 11);
        var change = Assert.Single(await PayrollControls.PayChanges(w.Db, next), item => item.Kind == PayChangeKind.BankAccount);
        Assert.Equal(finance, change.ChangedById);
        Assert.Equal("PayrollRun.OwnPayChange", (await PayrollControls.MayNotApprove(w.Db, next, finance)).Code);
    }

    [Fact]
    public async Task Only_those_who_can_decide_are_told_and_no_value_is_in_the_message()
    {
        await using var w = await World.Create();
        var identity = await w.User(Identity);
        await w.User(Personal);
        var id = (await w.Changes.Request(Card(), w.Me)).Value;
        await w.Changes.Approve(id, new(), identity);
        Assert.Equal([(NotificationType.EmployeeDetailChange, identity), (NotificationType.OwnDetailChangeDecided, w.Me)], Alerts.Of(w.Worker).Select(item => (item.Type, item.User)));
        Assert.All(Alerts.Of(w.Worker), item => Assert.DoesNotContain("GHA", item.Message));
    }

    [Fact]
    public async Task Own_payslips_are_the_signed_in_persons_and_only_once_processed()
    {
        await using var w = await World.Create();
        var payroll = new PayrollRepository(w.Db, HrTestWorld.Mapper, HrTestWorld.Stub<IApprovalRepository>(), new PayrollCalculationService(w.Db));
        await w.Payslip(PayrollRunStatus.Processed, 9);
        await w.Payslip(PayrollRunStatus.Processed, 10);
        await w.Payslip(PayrollRunStatus.Approved, 11);
        var kofi = w.Hr.Person("Kofi");
        await w.Payslip(PayrollRunStatus.Processed, 12, kofi);

        var mine = (await payroll.GetOwnPayslips(w.Me, 1, 10)).Value.Data.ToList();
        Assert.Equal([10, 9], mine.Select(slip => slip.PeriodStart.Month));
        Assert.True((await payroll.GetOwnPayslip(mine[0].Id, w.Me)).IsSuccess);
        foreach (var slip in await w.Db.Payslips.Where(slip => slip.EmployeeId == kofi.Id || slip.PayrollRun.Status == PayrollRunStatus.Approved).ToListAsync())
            Assert.Equal("Payslip.NotFound", (await payroll.GetOwnPayslip(slip.Id, w.Me)).Error.Code);
        Assert.Equal("Payslip.NotEmployee", (await payroll.GetOwnPayslips(Guid.NewGuid(), 1, 10)).Error.Code);
    }

    public class Alerts : DispatchProxy
    {
        private readonly List<(NotificationType Type, Guid User, string Message)> sent = [];
        public static List<(NotificationType Type, Guid User, string Message)> Of(IBackgroundWorkerService worker) => ((Alerts)(object)worker).sent;
        protected override object? Invoke(MethodInfo? method, object?[]? arguments)
        {
            if (method?.Name == nameof(IBackgroundWorkerService.EnqueueNotification))
                sent.AddRange(((List<User>)arguments![3]!).Select(user => ((NotificationType)arguments[1]!, user.Id, (string)arguments[0]!)));
            return method?.ReturnType == typeof(Task) ? Task.CompletedTask : null;
        }
    }

    private sealed class World : IAsyncDisposable
    {
        public HrTestWorld Hr { get; } = new();
        public INFRASTRUCTURE.Context.ApplicationDbContext Db => Hr.Db;
        public IBackgroundWorkerService Worker { get; } = DispatchProxy.Create<IBackgroundWorkerService, Alerts>();
        public EmployeeDetailChangeRepository Changes => new(Db, Worker);
        public Guid Me { get; private set; }
        private Guid ama;

        public static async Task<World> Create()
        {
            var w = new World();
            w.Me = await w.User(Asks);
            var person = w.Hr.Person("Ama");
            (person.UserId, person.PhoneNumber, w.ama) = (w.Me, "0200000000", person.Id);
            await w.Db.SaveChangesAsync();
            return w;
        }

        public Task<Employee> Reload() => Db.Employees.AsNoTracking().SingleAsync(item => item.Id == ama);

        public async Task Pay()
        {
            Db.Add(new EmployeeCompensation
            {
                Id = Guid.NewGuid(), EmployeeId = ama, BasicSalary = 1000, BankName = "Bank", BankBranch = "Accra", BankAccountNumber = "001",
                EffectiveFrom = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            });
            await Db.SaveChangesAsync();
        }

        public async Task<PayrollRun> Payslip(PayrollRunStatus status, int month, Employee? person = null)
        {
            var start = new DateTime(2026, month, 1, 0, 0, 0, DateTimeKind.Utc);
            var run = new PayrollRun { Id = Guid.NewGuid(), PeriodStart = start, PeriodEnd = start.AddMonths(1).AddDays(-1), Status = status };
            Db.AddRange(run, new Payslip { Id = Guid.NewGuid(), PayrollRunId = run.Id, EmployeeId = person?.Id ?? ama });
            await Db.SaveChangesAsync();
            return run;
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
}
