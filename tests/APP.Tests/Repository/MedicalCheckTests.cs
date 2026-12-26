using APP.Repository;
using APP.Services.Hr;
using APP.Services.NotificationService;
using APP.Utils;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.MedicalChecks;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>HR sets which checks are needed, records the results and is told what is due.</summary>
public sealed class MedicalCheckTests
{
    private static readonly string[] Records = [PermissionKeys.CanViewMedicalChecks, PermissionKeys.CanRecordMedicalCheck, PermissionKeys.CanEditMedicalCheck, PermissionKeys.CanDeleteMedicalCheck];
    private static readonly string[] Types = [PermissionKeys.CanCreateMedicalCheckType, PermissionKeys.CanEditMedicalCheckType, PermissionKeys.CanDeleteMedicalCheckType];
    private static readonly DateTime Today = HrTestWorld.Today;

    [Fact]
    public async Task A_check_is_due_until_done_and_again_after_the_repeat()
    {
        await using var w = await World.Create();
        var type = await w.Type();
        Assert.Equal(MedicalDueState.NeverDone, Assert.Single(await w.Due()).State);

        var old = await w.Done(type, Today.AddMonths(-13));
        Assert.Equal((MedicalDueState.Overdue, Today.AddMonths(-13).AddMonths(12)), (Assert.Single(await w.Due()).State, (await w.Due())[0].DueOn));
        await w.Done(type, Today.AddMonths(-12).AddDays(10));
        Assert.Equal(MedicalDueState.DueSoon, Assert.Single(await w.Due()).State);
        await w.Done(type, Today);
        Assert.Empty(await w.Due());

        // An older check that is corrected or deleted never hides the newest one.
        Assert.True((await w.Checks.Delete(old, w.Hr)).IsSuccess);
        Assert.Empty(await w.Due());
        Assert.Equal(2, (await w.Checks.GetChecks("ama", null, null, 1, 10, w.Hr)).Value.TotalRecordCount);
    }

    [Fact]
    public async Task Only_the_chosen_departments_and_people_who_work_here_need_it()
    {
        await using var w = await World.Create();
        var other = new Department { Id = Guid.NewGuid(), Name = "Laboratory" };
        w.Db.Add(other);
        await w.Db.SaveChangesAsync();
        var type = await w.Type(departments: [other.Id]);
        Assert.Empty(await w.Due());
        Assert.True((await w.Checks.UpdateType(type, new() { Name = "Eye test", ForEveryone = false, DepartmentIds = [w.World_.Department.Id] }, w.Hr)).IsSuccess);
        Assert.Single(await w.Due());
        Assert.Equal("Production", Assert.Single((await w.Checks.GetTypes()).Value.Types[0].Departments).Name);

        w.Ama.Status = EmployeeStatus.Inactive;
        await w.Db.SaveChangesAsync();
        Assert.Empty(await w.Due());
        w.Ama.Status = EmployeeStatus.Active;
        Assert.True((await w.Checks.UpdateType(type, new() { Name = "Eye test", IsActive = false }, w.Hr)).IsSuccess);
        Assert.Empty(await w.Due());
        Assert.Empty((await w.Checks.GetOptions(w.Hr)).Value.Types);
    }

    [Fact]
    public async Task Results_are_checked_and_limits_go_with_the_result()
    {
        await using var w = await World.Create();
        var type = await w.Type(repeat: null);
        Assert.Equal("MedicalCheck.Limits", (await w.Checks.Record(New(w, type, MedicalResult.FitWithLimits), w.Hr)).Error.Code);
        Assert.Equal("MedicalCheck.CheckedOn", (await w.Checks.Record(New(w, type, on: Today.AddDays(1)), w.Hr)).Error.Code);
        var id = (await w.Checks.Record(New(w, type, MedicalResult.FitWithLimits, limits: "No lifting"), w.Hr)).Value;
        var check = Assert.Single((await w.Checks.GetChecks(null, w.Ama.Id, MedicalResult.FitWithLimits, 1, 10, w.Hr)).Value.Data);
        Assert.Equal(("No lifting", null), (check.Limits, check.NextDueOn));
        Assert.Equal("MedicalCheck.NextDueOn", (await w.Checks.Update(id, new() { CheckedOn = Today, NextDueOn = Today }, w.Hr)).Error.Code);
        Assert.True((await w.Checks.Update(id, new() { CheckedOn = Today, Limits = "No lifting", NextDueOn = Today.AddDays(20) }, w.Hr)).IsSuccess);
        Assert.Null((await w.Db.MedicalChecks.AsNoTracking().SingleAsync()).Limits);
        // A date the doctor gave counts even for a check that is done once.
        Assert.Equal(MedicalDueState.DueSoon, Assert.Single(await w.Due()).State);
    }

    [Fact]
    public async Task Nobody_records_their_own_check_or_acts_without_the_key()
    {
        await using var w = await World.Create();
        var type = await w.Type();
        var none = await w.User([]);
        var id = await w.Done(type, Today);
        Assert.Equal("MedicalCheck.Permission", (await w.Checks.Record(New(w, type), none)).Error.Code);
        Assert.Equal("MedicalCheck.Permission", (await w.Checks.Update(id, new() { CheckedOn = Today }, none)).Error.Code);
        Assert.Equal("MedicalCheck.Permission", (await w.Checks.Delete(id, none)).Error.Code);
        Assert.Equal("MedicalCheck.Permission", (await w.Checks.CreateType(new() { Name = "X-ray" }, none)).Error.Code);
        Assert.Equal("MedicalCheck.Permission", (await w.Checks.UpdateType(type, new() { Name = "X-ray" }, none)).Error.Code);
        Assert.Equal("MedicalCheck.Permission", (await w.Checks.DeleteType(type, none)).Error.Code);
        w.Ama.UserId = w.Hr;
        await w.Db.SaveChangesAsync();
        Assert.Equal("MedicalCheck.Own", (await w.Checks.Record(New(w, type), w.Hr)).Error.Code);
        Assert.Equal("MedicalCheck.Own", (await w.Checks.Update(id, new() { CheckedOn = Today }, w.Hr)).Error.Code);
        Assert.Equal("MedicalCheck.Own", (await w.Checks.Delete(id, w.Hr)).Error.Code);
    }

    [Fact]
    public async Task A_kind_needs_a_free_name_and_stays_while_it_is_used()
    {
        await using var w = await World.Create();
        var type = await w.Type();
        Assert.Equal("MedicalCheckType.Name", (await w.Checks.CreateType(new() { Name = " eye TEST " }, w.Hr)).Error.Code);
        Assert.Equal("MedicalCheckType.Repeat", (await w.Checks.CreateType(new() { Name = "X-ray", RepeatMonths = 0 }, w.Hr)).Error.Code);
        Assert.Equal("MedicalCheckType.Departments", (await w.Checks.CreateType(new() { Name = "X-ray", ForEveryone = false }, w.Hr)).Error.Code);
        var check = await w.Done(type, Today);
        Assert.True((await w.Checks.GetTypes()).Value.Types[0].IsUsed);
        Assert.Equal("MedicalCheckType.Used", (await w.Checks.DeleteType(type, w.Hr)).Error.Code);
        await w.Checks.Delete(check, w.Hr);
        Assert.True((await w.Checks.DeleteType(type, w.Hr)).IsSuccess);
        Assert.True((await w.Checks.CreateType(new() { Name = "Eye test" }, w.Hr)).IsSuccess);
    }

    [Fact]
    public async Task HR_gets_one_count_a_week_and_each_person_one_reminder_without_the_kind()
    {
        await using var w = await World.Create();
        var type = await w.Type();
        w.World_.Person("Kojo");
        await w.Done(type, Today.AddMonths(-12).AddDays(5));
        w.Ama.UserId = await w.User([]);
        await w.Db.SaveChangesAsync();
        Assert.Equal(2, await w.Remind(Today));
        Assert.Equal(0, await w.Remind(Today));
        var sent = await w.Db.Set<AlertDispatchRequest>().AsNoTracking().ToListAsync();
        var hr = Assert.Single(sent, item => item.Type == NotificationType.MedicalCheckDue);
        Assert.Contains("0 overdue, 1 due soon and 1 never done", hr.Message);
        var own = Assert.Single(sent, item => item.Type == NotificationType.OwnMedicalCheckDue);
        Assert.DoesNotContain("Eye", own.Message);
        Assert.Equal(1, await w.Remind(Today.AddDays(7)));
    }

    private static CreateMedicalCheckRequest New(World w, Guid type, MedicalResult result = MedicalResult.Fit, DateTime? on = null, string? limits = null) =>
        new() { EmployeeId = w.Ama.Id, MedicalCheckTypeId = type, CheckedOn = on ?? Today, Result = result, Limits = limits };

    private sealed class World : IAsyncDisposable
    {
        public HrTestWorld World_ { get; } = new();
        public INFRASTRUCTURE.Context.ApplicationDbContext Db => World_.Db;
        public MedicalCheckRepository Checks => new(Db);
        public Employee Ama { get; private set; } = null!;
        public Guid Hr { get; private set; }

        public static async Task<World> Create()
        {
            var w = new World();
            w.Hr = await w.User([.. Records, .. Types]);
            w.Ama = w.World_.Person("Ama");
            await w.Db.SaveChangesAsync();
            return w;
        }

        public async Task<Guid> Type(int? repeat = 12, List<Guid>? departments = null) =>
            (await Checks.CreateType(new() { Name = "Eye test", RepeatMonths = repeat, ForEveryone = departments is null, DepartmentIds = departments ?? [] }, Hr)).Value;

        public async Task<Guid> Done(Guid type, DateTime on) => (await Checks.Record(New(this, type, on: on), Hr)).Value;

        public async Task<List<MedicalDueDto>> Due() => (await Checks.GetDue(null, null!, 1, 50, Hr)).Value.Data.ToList();

        public async Task<int> Remind(DateTime now)
        {
            var sent = await new HrDailyJobs(Db, new AlertRequestStager(Db)).RemindMedicalChecks(now);
            await Db.SaveChangesAsync();
            return sent;
        }

        public async Task<Guid> User(string[] keys)
        {
            var user = new User { Id = Guid.NewGuid(), FirstName = "Efua", LastName = "Boateng" };
            var role = new Role { Id = Guid.NewGuid(), Name = Guid.NewGuid().ToString() };
            Db.AddRange(user, role, new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
            var claimId = (await Db.RoleClaims.MaxAsync(claim => (int?)claim.Id) ?? 0) + 1;
            foreach (var key in keys)
            {
                Db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = claimId, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key });
                Db.PermissionTypes.Add(new PermissionType { RoleClaimId = claimId++, Key = key, Type = "Access" });
            }
            await Db.SaveChangesAsync();
            return user.Id;
        }

        public ValueTask DisposeAsync() => World_.DisposeAsync();
    }
}
