using APP.Tests.ApprovedVendorLists;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace APP.Tests.Ehs;

public sealed class EhsPostgresFactAttribute : FactAttribute
{
    public const string Variable = "ORYX_EHS_TEST_CONNECTION";
    public EhsPostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable))) Skip = "Requires a local PostgreSQL role allowed to create disposable databases.";
    }
}

/// <summary>One disposable database: the whole model, with the EHS tables taken away and made again by the real migration.</summary>
public sealed class EhsDatabase : IAsyncLifetime
{
    private readonly string admin = Environment.GetEnvironmentVariable(EhsPostgresFactAttribute.Variable);
    private readonly string name = "oryx_ehs_" + Guid.NewGuid().ToString("N");
    internal static readonly Guid Role = Guid.NewGuid(), DeletedRole = Guid.NewGuid();
    public DbContextOptions<ApplicationDbContext> Options { get; private set; }

    public ApplicationDbContext Open() => new(Options, new AvlActor());

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(admin)) return;
        await Admin($"CREATE DATABASE {name}");
        Options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(new NpgsqlConnectionStringBuilder(admin) { Database = name }.ConnectionString).Options;
        await using var db = Open();
        await db.Database.EnsureCreatedAsync();
        await Migrate(db, up: false);
        db.Roles.AddRange(new() { Id = Role, Name = "Clerk", NormalizedName = "CLERK" }, new() { Id = DeletedRole, Name = "Old", NormalizedName = "OLD", DeletedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        await Migrate(db, up: true);
    }

    internal static async Task Migrate(ApplicationDbContext db, bool up, string only = null)
    {
        var migrations = db.Database.GetMigrations().ToList();
        await db.Database.ExecuteSqlRawAsync("""CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" ("MigrationId" varchar(150) PRIMARY KEY, "ProductVersion" varchar(32) NOT NULL)""");
        var migrator = db.GetService<IMigrator>();
        string[] names = only is null ? ["_AddEhs", "_AddEhsChecklists", "_AddEhsAudits", "_AddEhsCompliance", "_AddEhsCertificates", "_AddKpiReports", "_AddEhsIncidentSteps"] : [only];
        foreach (var index in (up ? names : names.Reverse()).Select(name => migrations.FindIndex(id => id.EndsWith(name))))
            await db.Database.ExecuteSqlRawAsync((up ? migrator.GenerateScript(migrations[index - 1], migrations[index]) : migrator.GenerateScript(migrations[index], migrations[index - 1])).Replace("{", "{{").Replace("}", "}}"));
    }

    public async Task DisposeAsync()
    {
        if (string.IsNullOrWhiteSpace(admin)) return;
        NpgsqlConnection.ClearAllPools();
        await Admin($"DROP DATABASE IF EXISTS {name} WITH (FORCE)");
    }

    private async Task Admin(string sql)
    {
        await using var connection = new NpgsqlConnection(admin); await connection.OpenAsync();
        await new NpgsqlCommand(sql, connection).ExecuteNonQueryAsync();
    }
}

public sealed class EhsPostgresTests(EhsDatabase database) : IClassFixture<EhsDatabase>
{
    private EhsFixture Ehs => new(database.Options);

    [EhsPostgresFact]
    public async Task The_migration_makes_what_the_model_says_with_starting_lists_and_rules()
    {
        await using var db = database.Open();
        foreach (var kind in Enum.GetValues<EhsListKind>())
        {
            var list = await db.EhsListItems.Where(item => item.Kind == kind).OrderBy(item => item.Order).ToListAsync();
            // Governing bodies depend on the country, so the company adds its own.
            if (kind == EhsListKind.GoverningBody) Assert.Empty(list); else Assert.NotEmpty(list);
            Assert.All(list, item => Assert.Equal(item.Name.ToUpperInvariant(), item.NameKey));
        }
        Assert.Equal(["Minor", "Moderate", "Serious", "Critical"], await db.EhsListItems.Where(item => item.Kind == EhsListKind.Severity).OrderBy(item => item.Order).Select(item => item.Name).ToListAsync());
        Assert.Equal(1, await db.EhsRules.CountAsync(item => item.ActionsAreChecked && item.RootCauseNeeded && item.RemindDaysBefore == 3 && item.RepeatOverdueDays == 7 && item.TellManagerWhenOverdue && item.WarnLicenceDaysBefore == 90 && item.RemindCheckDaysBefore == 14));
    }

    [EhsPostgresFact]
    public async Task The_migration_gives_every_live_role_only_the_keys_for_own_work()
    {
        await using var db = database.Open();
        var given = await db.RoleClaims.Where(item => item.RoleId == EhsDatabase.Role).Select(item => item.ClaimValue).ToListAsync();
        Assert.Equal(new[] { PermissionKeys.CanReportIncident, PermissionKeys.CanReportObservation, PermissionKeys.CanViewOwnEhsWork, PermissionKeys.CanAddEhsFile, PermissionKeys.CanViewEhsFile, PermissionKeys.CanRemoveEhsFile }.Order(), given.Order());
        // Other tests give keys to roles of their own in the same database.
        var claims = await db.RoleClaims.Where(item => item.RoleId == EhsDatabase.Role).Select(item => item.Id).ToListAsync();
        Assert.Equal(given.Order(), (await db.PermissionTypes.Where(item => claims.Contains(item.RoleClaimId) && item.Type == "Access").Select(item => item.Key).ToListAsync()).Order());
        Assert.False(await db.RoleClaims.AnyAsync(item => item.RoleId == EhsDatabase.DeletedRole));
    }

    [EhsPostgresFact]
    public async Task Two_people_adding_the_same_choice_at_once_make_one()
    {
        var person = await Ehs.Person(PermissionKeys.CanCreateEhsListItem);
        var name = $"Choice {Guid.NewGuid():N}";
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Ehs.Setup(person).AddItem(new() { Kind = EhsListKind.EffectType, Name = name }, person)));
        Assert.Single(results, item => item.IsSuccess);
        Assert.All(results.Where(item => item.IsFailure), item => Assert.Equal("Ehs.ListName", item.Error.Code));
        await using var db = database.Open();
        var places = await db.EhsListItems.Where(item => item.Kind == EhsListKind.EffectType).Select(item => item.Order).ToListAsync();
        Assert.Equal(places.Count, places.Distinct().Count());
    }

    [EhsPostgresFact]
    public async Task Two_people_changing_the_rules_at_once_do_not_overwrite_each_other()
    {
        var person = await Ehs.Person(PermissionKeys.CanEditEhsRules);
        var read = (await Ehs.Setup(person).GetRules()).Value;
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Ehs.Setup(person).UpdateRules(read, person)));
        Assert.Single(results, item => item.IsSuccess);
        Assert.All(results.Where(item => item.IsFailure), item => Assert.Equal("Ehs.Changed", item.Error.Code));
    }

    [EhsPostgresFact]
    public async Task A_choice_is_moved_and_deleted_with_real_keys()
    {
        var person = await Ehs.Person(PermissionKeys.CanEditEhsListItem, PermissionKeys.CanDeleteEhsListItem);
        var before = (await Ehs.Setup(person).GetList(EhsListKind.CauseType)).Value;
        var last = before[^1];
        Assert.True((await Ehs.Setup(person).UpdateItem(last.Id, new() { Name = last.Name, Order = 1, Active = true }, person)).IsSuccess);
        Assert.Equal(last.Id, (await Ehs.Setup(person).GetList(EhsListKind.CauseType)).Value[0].Id);
        Assert.True((await Ehs.Setup(person).DeleteItem(last.Id, person)).IsSuccess);
        Assert.Equal(before.Count - 1, (await Ehs.Setup(person).GetList(EhsListKind.CauseType)).Value.Count);
    }

    [EhsPostgresFact]
    public async Task The_database_itself_refuses_records_that_belong_nowhere_or_twice()
    {
        var person = await Ehs.Person();
        var report = await Ehs.Report(person);
        await Refused("23514", db => db.EhsActions.Add(new EhsAction { Id = Guid.NewGuid(), Number = "X-1", Title = "Nowhere", ResponsibleId = person, DueDate = DateTime.UtcNow }));
        await Refused("23514", db => db.EhsFiles.Add(new EhsFile { Id = Guid.NewGuid(), Name = "x.jpg" }));
        await Refused("23514", db => db.EhsPeople.Add(new EhsPerson { Id = Guid.NewGuid(), ReportId = report }));
        await Refused("23514", db => db.EhsRules.Add(new EhsRules { Id = Guid.NewGuid() }));
        var action = await Ehs.Action(report, person);
        await Refused("23514", db => db.EhsFiles.Add(new EhsFile { Id = Guid.NewGuid(), Name = "x.jpg", ReportId = report, ActionId = action }));
        var regulation = await Ehs.Regulation(person); var licence = await Ehs.Licence(person);
        await Refused("23514", db => db.EhsActions.Add(new EhsAction { Id = Guid.NewGuid(), Number = "X-2", Title = "Twice", RegulationId = regulation, LicenceId = licence, ResponsibleId = person, DueDate = DateTime.UtcNow }));
        await Refused("23514", db => db.EhsFiles.Add(new EhsFile { Id = Guid.NewGuid(), Name = "x.jpg", RegulationId = regulation, ReportId = report }));
        await Refused("23514", db => db.EhsHistory.Add(new EhsHistory { Id = Guid.NewGuid(), Change = "Twice", RegulationId = regulation, LicenceId = licence }));
        await Refused("23514", db => db.EhsLicenceTerms.Add(new EhsLicenceTerm { Id = Guid.NewGuid(), LicenceId = licence, DocumentNumber = "1", FirstDay = DateTime.UtcNow.Date, LastDay = DateTime.UtcNow.Date.AddDays(-1) }));
        await using var read = database.Open();
        var number = await read.EhsReports.Where(item => item.Id == report).Select(item => item.Number).SingleAsync();
        var site = await read.EhsReports.Where(item => item.Id == report).Select(item => item.SiteId).SingleAsync();
        await Refused("23505", db => db.EhsReports.Add(new EhsReport { Id = Guid.NewGuid(), Number = number, Title = "Twice", HappenedAt = DateTime.UtcNow, SiteId = site, ReportedById = person }));
    }

    [EhsPostgresFact]
    public async Task A_file_is_added_opened_and_removed()
    {
        var ehs = Ehs;
        var person = await ehs.Person(PermissionKeys.CanAddEhsFile, PermissionKeys.CanViewEhsFile, PermissionKeys.CanRemoveEhsFile);
        var report = await ehs.Report(person);
        var added = await ehs.Files(person).Add(EhsFileOwner.Report, report, EhsFixture.File(), false, person);
        Assert.True((await ehs.Files(person).Open(added.Value.Id, person)).IsSuccess);
        Assert.True((await ehs.Files(person).Remove(added.Value.Id, person)).IsSuccess);
        Assert.True((await ehs.Files(person).Open(added.Value.Id, person)).IsFailure);
    }

    [EhsPostgresFact]
    public async Task People_reporting_at_once_each_get_their_own_number()
    {
        var ehs = Ehs;
        var person = await ehs.Person(PermissionKeys.CanReportIncident); var site = await ehs.Site();
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => ehs.Reports(person).Report(EhsReportKind.Incident, new() { Title = "At once", Details = "At once", HappenedAt = DateTime.UtcNow, SiteId = site }, person)));
        Assert.All(results, item => Assert.True(item.IsSuccess, item.IsSuccess ? "" : item.Error.Description));
        await using var db = database.Open();
        Assert.Equal(8, await db.EhsReports.Where(item => item.SiteId == site).Select(item => item.Number).Distinct().CountAsync());
    }

    [EhsPostgresFact]
    public async Task A_report_is_completed_read_and_turned_into_an_incident()
    {
        var ehs = Ehs;
        var person = await ehs.Person(PermissionKeys.CanReportObservation, PermissionKeys.CanViewOwnEhsWork, PermissionKeys.CanViewAllObservations, PermissionKeys.CanEditObservation, PermissionKeys.CanViewAllIncidents,
            PermissionKeys.CanEditIncident, PermissionKeys.CanViewInjuryDetails, PermissionKeys.CanEditInjuryDetails, PermissionKeys.CanViewEhsFile);
        var site = await ehs.Site(); var type = await ehs.Choice(EhsListKind.ObservationType, "Wet floor"); var injury = await ehs.Choice(EhsListKind.InjuryType, "Cut"); var employee = await ehs.Employee("Real");
        var made = await ehs.Reports(person).Report(EhsReportKind.Observation, new() { Title = "Wet floor", Details = "Water on the floor", HappenedAt = DateTime.UtcNow, SiteId = site, ReportedForId = employee }, person);
        var id = made.Value;
        async Task Done(Task<SHARED.Result<Guid>> change) { var result = await change; Assert.True(result.IsSuccess, result.IsSuccess ? "" : result.Error.Description); }

        await Done(ehs.Reports(person).Start(EhsReportKind.Observation, id, 0, person));
        await Done(ehs.Reports(person).Save(EhsReportKind.Observation, id, new() { Title = "Wet floor", Details = "Water from a pipe", HappenedAt = DateTime.UtcNow, SiteId = site, TypeIds = [type], Version = 1 }, person));
        await Done(ehs.Reports(person).SaveObservationPerson(id, null, new() { EmployeeId = employee, Role = EhsPersonRole.Witness, Version = 2 }, person));
        var line = Assert.Single((await ehs.Views(person).List(EhsReportKind.Observation, new() { TypeId = type, Search = "wet", SiteId = site, From = DateTime.UtcNow.AddDays(-1), Before = DateTime.UtcNow.AddDays(1) }, person)).Value.Data);
        Assert.Single(line.Types);
        await Done(ehs.Reports(person).MakeIncident(id, 3, person));
        await Done(ehs.Reports(person).SaveInvolved(id, null, new() { Name = "Visitor", InjuryTypeIds = [injury], Version = 4 }, person));
        var shown = (await ehs.Views(person).Get(EhsReportKind.Incident, id, person)).Value;
        Assert.Equal((2, 1, "Real Example", 5), (shown.People.Count, shown.InvolvedCount, shown.ReportedFor, shown.Version));
        var involved = shown.People.Single(item => item.Role == EhsPersonRole.Involved).Id;
        await Done(ehs.Reports(person).RemoveInvolved(id, involved, 5, person));
        Assert.Equal("Water on the floor", (await ehs.Views(person).GetOwn(id, person)).Value.Details);
        Assert.NotEmpty((await ehs.Views(person).History(EhsReportKind.Incident, id, person)).Value);
        Assert.Single((await ehs.Views(person).Own(1, 20, person)).Value.Data);
        Assert.NotEmpty((await ehs.Views(person).People()).Value);
        Assert.NotEmpty((await ehs.Views(person).Options()).Value.Severities);
    }

    [EhsPostgresFact]
    public async Task Two_people_saving_the_same_report_at_once_do_not_overwrite_each_other()
    {
        var ehs = Ehs;
        var person = await ehs.Person(PermissionKeys.CanViewAllIncidents, PermissionKeys.CanEditIncident);
        var id = await ehs.Report(person, status: EhsReportStatus.InProgress);
        await using var db = database.Open();
        var site = await db.EhsReports.Where(item => item.Id == id).Select(item => item.SiteId).SingleAsync();
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(number => ehs.Reports(person).Save(EhsReportKind.Incident, id, new() { Title = $"Title {number}", Details = "Same", HappenedAt = DateTime.UtcNow, SiteId = site }, person)));
        Assert.Single(results, item => item.IsSuccess);
        Assert.All(results.Where(item => item.IsFailure), item => Assert.Equal("Ehs.Changed", item.Error.Code));
    }

    private async Task Refused(string state, Action<ApplicationDbContext> change)
    {
        await using var db = database.Open();
        change(db);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(state, Assert.IsType<PostgresException>(error.InnerException).SqlState);
    }
}
