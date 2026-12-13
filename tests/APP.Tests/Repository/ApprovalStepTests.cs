using APP.Repository;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.JobRequests;
using DOMAIN.Entities.OvertimeRequests;
using DOMAIN.Entities.Performance;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using SHARED;
using SHARED.Services.Identity;
using Npgsql;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>The one approval step every document type shares: who decides, in what order, and what is kept.</summary>
public sealed class ApprovalStepTests
{
    private sealed class Nobody : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => "NonProduction";
    }

    private static ApplicationDbContext Db() => new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
        .ConfigureWarnings(item => item.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options, new Nobody());

    private static ApprovalRepository Repository(ApplicationDbContext db) =>
        new(db, null!, null!, null!, NullLogger<ApprovalRepository>.Instance, null!, new NoOpProductionActivityStepEventPublisher());

    private static async Task<Guid> Workflow(ApplicationDbContext db, string type, params (int Order, Guid User, bool Required)[] stages)
    {
        var approval = new Approval { Id = Guid.NewGuid(), ItemType = type };
        db.Add(approval);
        db.AddRange(stages.Select(stage => new ApprovalStage { Id = Guid.NewGuid(), ApprovalId = approval.Id, Order = stage.Order, UserId = stage.User, Required = stage.Required }));
        await db.SaveChangesAsync();
        return approval.Id;
    }

    private static async Task<Guid> Overtime(ApplicationDbContext db)
    {
        var request = new OvertimeRequest { Id = Guid.NewGuid(), Code = "OT1" };
        db.Add(request);
        await db.SaveChangesAsync();
        return request.Id;
    }

    private static Task<List<OvertimeRequestApproval>> Rows(ApplicationDbContext db, Guid id) =>
        db.Set<OvertimeRequestApproval>().AsNoTracking().Where(row => row.OvertimeRequestId == id).OrderBy(row => row.Order).ToListAsync();

    [Fact]
    public async Task Rejecting_a_later_stage_keeps_the_same_persons_earlier_approval()
    {
        await using var db = Db();
        var (manager, other) = (Guid.NewGuid(), Guid.NewGuid());
        await Workflow(db, nameof(OvertimeRequest), (1, manager, true), (2, manager, true), (3, other, true));
        var id = await Overtime(db);
        await Repository(db).CreateInitialApprovalsAsync(nameof(OvertimeRequest), id);
        Assert.True((await Repository(db).ApproveItem(nameof(OvertimeRequest), id, manager, [])).IsSuccess);
        Assert.True((await Repository(db).RejectItem(nameof(OvertimeRequest), id, manager, [], "Too many hours")).IsSuccess);

        var rows = await Rows(db, id);
        Assert.Equal([ApprovalStatus.Approved, ApprovalStatus.Rejected, ApprovalStatus.Pending], rows.Select(row => row.Status));
        Assert.Equal((manager, "Too many hours"), (rows[1].ApprovedById!.Value, rows[1].Comments));
        Assert.NotNull(rows[1].ApprovalTime);
        Assert.Null(rows[2].ActivatedAt);
        Assert.Equal(OvertimeStatus.Rejected, (await db.OvertimeRequests.SingleAsync()).Status);
    }

    [Fact]
    public async Task A_workflow_that_does_not_start_at_one_still_reaches_its_first_approver()
    {
        await using var db = Db();
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        await Workflow(db, nameof(OvertimeRequest), (2, first, true), (5, second, true));
        var id = await Overtime(db);
        await Repository(db).CreateInitialApprovalsAsync(nameof(OvertimeRequest), id);
        Assert.True((await Repository(db).ApproveItem(nameof(OvertimeRequest), id, first, [])).IsSuccess);
        Assert.False((await db.OvertimeRequests.SingleAsync()).Approved);
        Assert.True((await Repository(db).ApproveItem(nameof(OvertimeRequest), id, second, [])).IsSuccess);
        Assert.True((await db.OvertimeRequests.SingleAsync()).Approved);
        Assert.Equal(2, await db.ApprovalActionLogs.CountAsync());
    }

    [Fact]
    public async Task A_rejected_review_submitted_again_waits_for_its_approvers_again()
    {
        await using var db = Db();
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        await Workflow(db, nameof(PerformanceReview), (1, first, true), (2, second, true));
        var review = new PerformanceReview { Id = Guid.NewGuid(), Status = PerformanceReviewStatus.PendingApproval };
        db.Add(review);
        await db.SaveChangesAsync();
        await Repository(db).CreateInitialApprovalsAsync(nameof(PerformanceReview), review.Id);
        Assert.True((await Repository(db).RejectItem(nameof(PerformanceReview), review.Id, first, [], "Add ratings")).IsSuccess);
        Assert.Equal(PerformanceReviewStatus.ManagerReview, review.Status);

        review.Status = PerformanceReviewStatus.PendingApproval;
        await db.SaveChangesAsync();
        await Repository(db).CreateInitialApprovalsAsync(nameof(PerformanceReview), review.Id);
        // Starting twice changes nothing.
        await Repository(db).CreateInitialApprovalsAsync(nameof(PerformanceReview), review.Id);
        Assert.Equal(2, await db.Set<PerformanceReviewApproval>().CountAsync());
        Assert.True((await Repository(db).ApproveItem(nameof(PerformanceReview), review.Id, first, [])).IsSuccess);
        Assert.True((await Repository(db).ApproveItem(nameof(PerformanceReview), review.Id, second, [])).IsSuccess);
        Assert.Equal(PerformanceReviewStatus.Completed, review.Status);
    }

    [Fact]
    public async Task An_optional_stage_closes_when_the_last_required_one_is_signed()
    {
        await using var db = Db();
        var (first, optional) = (Guid.NewGuid(), Guid.NewGuid());
        await Workflow(db, nameof(OvertimeRequest), (1, first, true), (2, optional, false));
        var id = await Overtime(db);
        await Repository(db).CreateInitialApprovalsAsync(nameof(OvertimeRequest), id);
        Assert.True((await Repository(db).ApproveItem(nameof(OvertimeRequest), id, first, [])).IsSuccess);
        var request = await db.OvertimeRequests.SingleAsync();
        Assert.True(request.Approved);
        // The document has moved on since.
        request.Status = OvertimeStatus.Expired;
        await db.SaveChangesAsync();
        Assert.Equal("Approval.Unauthorized", (await Repository(db).ApproveItem(nameof(OvertimeRequest), id, optional, [])).Error.Code);
        Assert.Equal(OvertimeStatus.Expired, request.Status);
        Assert.Equal([ApprovalStatus.Approved, ApprovalStatus.Pending], (await Rows(db, id)).Select(row => row.Status));
    }

    [Fact]
    public async Task Only_the_approver_of_the_active_stage_decides_and_refusals_change_nothing()
    {
        await using var db = Db();
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        await Workflow(db, nameof(OvertimeRequest), (1, first, true), (2, second, true));
        var id = await Overtime(db);
        await Repository(db).CreateInitialApprovalsAsync(nameof(OvertimeRequest), id);
        foreach (var person in new[] { second, Guid.NewGuid() })
        {
            Assert.Equal("Approval.Unauthorized", (await Repository(db).ApproveItem(nameof(OvertimeRequest), id, person, [])).Error.Code);
            Assert.Equal("Approval.Unauthorized", (await Repository(db).RejectItem(nameof(OvertimeRequest), id, person, [], "No")).Error.Code);
        }
        Assert.Equal("OvertimeRequest.NotFound", (await Repository(db).ApproveItem(nameof(OvertimeRequest), Guid.NewGuid(), first, [])).Error.Code);
        Assert.Equal("Approval.InvalidType", (await Repository(db).ApproveItem("Nothing", id, first, [])).Error.Code);
        Assert.All(await Rows(db, id), row => Assert.Equal(ApprovalStatus.Pending, row.Status));
        Assert.Empty(db.ApprovalActionLogs);
    }

    private sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("APPROVAL_STEP_TEST_DB"))) Skip = "Set APPROVAL_STEP_TEST_DB to a disposable PostgreSQL database.";
        }
    }

    [PostgresFact]
    public async Task PostgreSQL_lets_one_of_two_holders_of_a_role_decide_a_stage()
    {
        // The test deletes and creates this database, so it only ever runs against the throwaway one.
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("APPROVAL_STEP_TEST_DB"));
        Assert.True(connection.Host is "127.0.0.1" or "localhost" && connection.Database == "oryx_approval_step_test", "Use the disposable loopback approval database.");
        ApplicationDbContext Connect() => new(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection.ConnectionString).Options, new Nobody());
        await using var db = Connect();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();
        var role = new Role { Id = Guid.NewGuid(), Name = "Managers" };
        var people = Enumerable.Range(1, 2).Select(n => new User { Id = Guid.NewGuid(), UserName = $"manager{n}", FirstName = "Manager", LastName = $"{n}" }).ToList();
        var department = new Department { Id = Guid.NewGuid(), Name = "Quality", Code = "QA" };
        var approval = new Approval { Id = Guid.NewGuid(), ItemType = nameof(OvertimeRequest) };
        db.AddRange(role, department, approval);
        db.AddRange(people);
        db.Add(new ApprovalStage { Id = Guid.NewGuid(), ApprovalId = approval.Id, Order = 1, Required = true, RoleId = role.Id });
        db.Add(new ApprovalStage { Id = Guid.NewGuid(), ApprovalId = approval.Id, Order = 2, Required = true, RoleId = role.Id });
        await db.SaveChangesAsync();

        for (var round = 0; round < 10; round++)
        {
            var request = new OvertimeRequest { Id = Guid.NewGuid(), Code = $"OT{round}", DepartmentId = department.Id };
            db.Add(request);
            await db.SaveChangesAsync();
            await Repository(db).CreateInitialApprovalsAsync(nameof(OvertimeRequest), request.Id);

            async Task<Result> Decide(User person, bool approve)
            {
                await using var own = Connect();
                // As in a real request, the queue check has already read the document.
                await own.OvertimeRequests.Include(item => item.Approvals).SingleAsync(item => item.Id == request.Id);
                return approve ? await Repository(own).ApproveItem(nameof(OvertimeRequest), request.Id, person.Id, [role.Id])
                    : await Repository(own).RejectItem(nameof(OvertimeRequest), request.Id, person.Id, [role.Id], "No");
            }
            var results = await Task.WhenAll(Decide(people[0], true), Decide(people[1], false));
            Assert.All(results.Where(result => result.IsFailure), result => Assert.Contains(result.Error.Code, new[] { "Approval.Changed", "Approval.Unauthorized" }));

            // Whatever the order, what was accepted is exactly what was kept.
            var kept = await Rows(db, request.Id);
            Assert.Equal(results.Count(result => result.IsSuccess), kept.Count(row => row.Status != ApprovalStatus.Pending));
            Assert.Equal(results.Count(result => result.IsSuccess), await db.ApprovalActionLogs.CountAsync(log => log.ModelId == request.Id));
        }
    }

    /// <summary>Documents rejected before the mark existed are marked, and a required stage held up by an optional one is opened.</summary>
    [PostgresFact]
    public async Task PostgreSQL_migration_marks_old_rejections_and_opens_held_stages()
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("APPROVAL_STEP_TEST_DB"));
        Assert.True(connection.Host is "127.0.0.1" or "localhost" && connection.Database == "oryx_approval_step_test", "Use the disposable loopback approval database.");
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection.ConnectionString).Options, new Nobody());
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();
        // Only the stages matter here, so the people, departments and workflows they point at are left out.
        await db.Database.OpenConnectionAsync();
        await db.Database.ExecuteSqlRawAsync("SET session_replication_role = replica;");
        var (decidedAt, orders) = (new DateTime(2026, 11, 2, 9, 0, 0, DateTimeKind.Utc), new Dictionary<string, Guid>());
        JobRequestApproval Row(int order, bool required, ApprovalStatus status, bool open) => new()
        {
            Id = Guid.NewGuid(), ApprovalId = Guid.NewGuid(), UserId = Guid.NewGuid(), Order = order, Required = required, Status = status,
            ActivatedAt = open ? decidedAt : null, ApprovalTime = status == ApprovalStatus.Pending ? null : decidedAt,
        };
        void Job(string name, bool approved, params JobRequestApproval[] rows)
        {
            orders[name] = Guid.NewGuid();
            db.Add(new JobRequest { Id = orders[name], Code = name, Approved = approved, Approvals = [.. rows] });
        }
        Job("rejected", false, Row(1, true, ApprovalStatus.Approved, true), Row(2, true, ApprovalStatus.Rejected, true));
        Job("approved", true, Row(1, true, ApprovalStatus.Approved, true));
        Job("waiting", false, Row(1, true, ApprovalStatus.Pending, true), Row(2, true, ApprovalStatus.Pending, false));
        Job("held", false, Row(1, false, ApprovalStatus.Pending, true), Row(2, true, ApprovalStatus.Pending, false), Row(3, true, ApprovalStatus.Pending, false));
        Job("reviewed", false, Row(1, true, ApprovalStatus.Rejected, true));
        db.Add(new DOMAIN.Entities.Reviews.DocumentReview { Id = Guid.NewGuid(), ModelType = nameof(JobRequest), ConfigurationType = nameof(JobRequest), ModelId = orders["reviewed"], Submission = 2 });
        await db.SaveChangesAsync();

        var migrations = db.Database.GetMigrations().ToList();
        var target = migrations.FindIndex(name => name.EndsWith("_MarkRejectedApprovals"));
        var migrator = db.GetService<IMigrator>();
        await Run(db, migrator.GenerateScript(migrations[target], migrations[target - 1]), withHistory: true);
        await Run(db, migrator.GenerateScript(migrations[target - 1], migrations[target]), withHistory: false);

        db.ChangeTracker.Clear();
        var marks = await db.JobRequests.IgnoreAutoIncludes().ToDictionaryAsync(item => item.Code, item => item.ApprovalRejectedAt);
        Assert.Equal(decidedAt, marks["rejected"]);
        Assert.All(new[] { "approved", "waiting", "held", "reviewed" }, name => Assert.Null(marks[name]));
        async Task<List<bool>> OpenStages(string name) => (await db.Set<JobRequestApproval>().IgnoreQueryFilters().IgnoreAutoIncludes().Where(row => row.JobRequestId == orders[name])
            .OrderBy(row => row.Order).Select(row => row.ActivatedAt != null).ToListAsync());
        Assert.Equal([true, true, false], await OpenStages("held"));
        Assert.Equal([true, false], await OpenStages("waiting"));
        Assert.Equal(1, await db.Alerts.IgnoreQueryFilters().CountAsync(alert => alert.NotificationType == DOMAIN.Entities.Notifications.NotificationType.ApprovalRejected));
    }

    private static async Task Run(ApplicationDbContext db, string script, bool withHistory)
    {
        if (withHistory)
            await db.Database.ExecuteSqlRawAsync("""CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" ("MigrationId" varchar(150) PRIMARY KEY, "ProductVersion" varchar(32) NOT NULL);""");
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = script;
        await command.ExecuteNonQueryAsync();
    }
}
