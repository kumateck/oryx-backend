using SHARED;
using System.Reflection;
using API.Controllers;
using APP.Repository;
using APP.Services.Approvals;
using APP.Services.Stores;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Materials.StockMigrations;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>Documents decided on their own page follow the shared rules: the system approves without a workflow, and stages, own work and departments apply with one.</summary>
public sealed class DirectApprovalTests
{
    private const string Raw = DirectApprovalTypes.RawDisposal;
    private static readonly string[] Keys =
    [
        PermissionKeys.CanViewRawMaterialDisposal, PermissionKeys.CanApproveRawMaterialDisposal, PermissionKeys.CanRejectRawMaterialDisposal,
        PermissionKeys.CanViewExpiryAcrossDepartments,
    ];

    private sealed class Nobody : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => "NonProduction";
    }

    private static ApplicationDbContext Db() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(item => item.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning)).Options, new Nobody());

    private static ApprovalRepository Repository(ApplicationDbContext db) => new(db, null!, null!, null!, NullLogger<ApprovalRepository>.Instance, null!,
        new NoOpProductionActivityStepEventPublisher(), null, new HttpContextAccessor { HttpContext = new DefaultHttpContext() });

    private static async Task<Department> Department(ApplicationDbContext db, string name, DepartmentType type)
    {
        var department = new Department { Id = Guid.NewGuid(), Name = name, Type = type };
        db.Add(department);
        await db.SaveChangesAsync();
        return department;
    }

    private static async Task<Guid> Person(ApplicationDbContext db, Department department, params string[] keys)
    {
        var (user, role) = (Guid.NewGuid(), new Role { Id = Guid.NewGuid(), Name = Guid.NewGuid().ToString() });
        db.AddRange(new User { Id = user, UserName = user.ToString(), FirstName = "Ama", LastName = "Mensah", DepartmentId = department.Id }, role,
            new IdentityUserRole<Guid> { UserId = user, RoleId = role.Id });
        var claim = (await db.RoleClaims.MaxAsync(item => (int?)item.Id) ?? 0) + 1;
        foreach (var key in keys)
        {
            db.Add(new IdentityRoleClaim<Guid> { Id = claim, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key });
            db.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = claim++, Key = key, Type = "Access" });
        }
        await db.SaveChangesAsync();
        return user;
    }

    private static async Task<Guid> Disposal(ApplicationDbContext db, Department department, Guid requester)
    {
        var disposal = new MaterialDisposal
        {
            Id = Guid.NewGuid(), ShelfMaterialBatchId = Guid.NewGuid(), DepartmentId = department.Id, Kind = MaterialKind.Raw, Status = MaterialDisposalStatus.Pending,
            MaterialName = "Lactose", BatchNumber = "M1", RequestedById = requester, RequestedAt = DateTime.UtcNow,
        };
        db.Add(disposal);
        await db.SaveChangesAsync();
        return disposal.Id;
    }

    private static async Task<(string Error, bool Apply)> Decide(ApplicationDbContext db, Guid id, Guid person, ApprovalStatus decision = ApprovalStatus.Approved, string? comment = null)
    {
        var result = await DirectApprovals.Decide(db, Raw, id, person, decision, comment);
        await db.SaveChangesAsync();
        return result.IsSuccess ? ("", result.Value) : (result.Error.Code, false);
    }

    private static async Task<List<Guid>> Queue(ApplicationDbContext db, Guid person, Guid? viewer = null) =>
        (await Repository(db).GetPendingApprovalKeys(person, await db.UserRoles.Where(link => link.UserId == person).Select(link => link.RoleId).ToListAsync(), viewer))
            .Where(item => item.ModelType == Raw).Select(item => item.Id).ToList();

    public static TheoryData<string> Staged => [.. DirectApprovalTypes.All.Where(type => type.Staged && !type.NeverAutomatic).Select(type => type.Name)];

    [Theory]
    [MemberData(nameof(Staged))]
    public async Task The_system_approves_what_settings_has_no_document_for(string type)
    {
        await using var db = Db();
        var (id, person) = (Guid.NewGuid(), Guid.NewGuid());
        Assert.True(await DirectApprovals.Automatic(db, type, id, person));
        await db.SaveChangesAsync();
        var log = await db.ApprovalActionLogs.SingleAsync();
        Assert.Equal((id, null, ApprovalStatus.Approved), (log.ModelId, log.UserId, log.Status));
        Assert.StartsWith("SystemAutoApproved", log.Comments);

        // A document with no stages is not set up either; with one, it waits.
        var workflow = await TestWorkflow.Set(db, type);
        Assert.True(await DirectApprovals.Automatic(db, type, id, person));
        db.Add(new ApprovalStage { Id = Guid.NewGuid(), ApprovalId = workflow, Order = 1, Required = true, UserId = person });
        await db.SaveChangesAsync();
        Assert.False(await DirectApprovals.Automatic(db, type, id, person));
    }

    [Theory]
    [InlineData(DirectApprovalTypes.PackingYield)] [InlineData(DirectApprovalTypes.EhsIncident)] [InlineData(DirectApprovalTypes.EhsObservation)] [InlineData(DirectApprovalTypes.EhsInspection)] [InlineData(DirectApprovalTypes.EhsAudit)]
    public async Task Some_documents_wait_for_a_person_also_without_a_workflow(string type)
    {
        await using var db = Db();
        Assert.False(await DirectApprovals.Automatic(db, type, Guid.NewGuid(), Guid.NewGuid()));
        await db.SaveChangesAsync();
        Assert.Empty(await db.ApprovalActionLogs.ToListAsync());
        Assert.Equal([DirectApprovalTypes.PackingYield, DirectApprovalTypes.EhsIncident, DirectApprovalTypes.EhsObservation, DirectApprovalTypes.EhsInspection, DirectApprovalTypes.EhsAudit], DirectApprovalTypes.All.Where(item => item.NeverAutomatic).Select(item => item.Name));
        // Only the EHS documents follow the sight of the record instead of the department and shared role rules.
        Assert.Equal([DirectApprovalTypes.EhsIncident, DirectApprovalTypes.EhsObservation, DirectApprovalTypes.EhsInspection, DirectApprovalTypes.EhsAudit], DirectApprovalTypes.All.Where(item => item.Private).Select(item => item.Name));
    }

    [Fact]
    public async Task Each_stage_signs_in_turn_and_only_the_last_changes_the_document()
    {
        await using var db = Db();
        var quality = await Department(db, "Quality", DepartmentType.NonProduction);
        var (raiser, first, second) = (await Person(db, quality, Keys), await Person(db, quality, Keys), await Person(db, quality, Keys));
        await TestWorkflow.Set(db, Raw, first, second);
        var id = await Disposal(db, quality, raiser);

        Assert.Equal([id], await Queue(db, first));
        Assert.Empty(await Queue(db, second));
        Assert.Empty(await Queue(db, raiser));
        Assert.Equal(("Approval.Unauthorized", false), await Decide(db, id, second));
        Assert.Equal(("", false), await Decide(db, id, first));
        Assert.Empty(await Queue(db, first));
        Assert.Equal([id], await Queue(db, second));
        Assert.Equal(("Approval.Unauthorized", false), await Decide(db, id, first));
        Assert.Equal(("", true), await Decide(db, id, second));
        Assert.Equal([first, second], (await db.ApprovalActionLogs.OrderBy(log => log.CreatedAt).ToListAsync()).Select(log => log.UserId!.Value));
    }

    [Fact]
    public async Task Opening_balance_submitter_can_approve_their_own_assigned_stage()
    {
        await using var db = Db();
        var stores = await Department(db, "Stores", DepartmentType.Production);
        var submitter = await Person(db, stores, PermissionKeys.CanApproveOpeningBalances);
        var other = await Person(db, stores, PermissionKeys.CanApproveOpeningBalances);
        var type = DirectApprovalTypes.OpeningBalances;
        var draft = new StockMigration { Id = Guid.NewGuid(), DepartmentId = stores.Id, FileName = "Count",
            Lines = [new StockMigrationLine { Status = StockMigrationLineStatus.Ok }] };
        db.Add(draft);
        await db.SaveChangesAsync();
        draft.CreatedById = submitter;
        await db.SaveChangesAsync();
        await TestWorkflow.Set(db, type, other, submitter);
        var repository = Repository(db);

        Assert.DoesNotContain(await repository.GetPendingApprovalKeys(submitter, []), entry => entry.Id == draft.Id);
        var early = await DirectApprovals.Decide(db, type, draft.Id, submitter, ApprovalStatus.Approved);
        Assert.Equal("Approval.Unauthorized", early.Error.Code);
        var initial = await DirectApprovals.Decide(db, type, draft.Id, other, ApprovalStatus.Approved);
        Assert.False(initial.Value);
        await db.SaveChangesAsync();

        Assert.Contains(await repository.GetPendingApprovalKeys(submitter, []), entry => entry.Id == draft.Id);
        Assert.DoesNotContain(await repository.GetPendingApprovalKeys(submitter, [], other), entry => entry.Id == draft.Id);
        var last = await DirectApprovals.Decide(db, type, draft.Id, submitter, ApprovalStatus.Approved);
        Assert.True(last.IsSuccess && last.Value);
        await db.SaveChangesAsync();
        Assert.Equal(submitter, (await db.DocumentApprovals.SingleAsync(stage => stage.ModelId == draft.Id && stage.Order == 2)).ApprovedById);
    }

    [Fact]
    public async Task A_submitter_decides_a_material_disposal_only_when_the_workflow_names_them()
    {
        await using var db = Db();
        var quality = await Department(db, "Quality", DepartmentType.NonProduction);
        var (raiser, other) = (await Person(db, quality, Keys), await Person(db, quality, Keys));
        var id = await Disposal(db, quality, raiser);
        // No workflow: holding the permission is not enough for one's own request.
        Assert.Empty(await Queue(db, raiser));
        Assert.Equal(("Approval.OwnWork", false), await Decide(db, id, raiser));
        await TestWorkflow.Set(db, Raw, other, raiser);
        Assert.Empty(await Queue(db, raiser));
        Assert.False(await DirectApprovals.Named(db, Raw, id, raiser));
        Assert.Equal(("Approval.Unauthorized", false), await Decide(db, id, raiser));
        Assert.Equal(("", false), await Decide(db, id, other));
        Assert.True(await DirectApprovals.Named(db, Raw, id, raiser));
        Assert.Equal([id], await Queue(db, raiser));
        Assert.Equal(("", true), await Decide(db, id, raiser));
    }

    [Fact]
    public async Task Shared_role_can_decide_only_its_open_stage_across_departments_and_loses_access_when_removed()
    {
        await using var db = Db();
        var home = await Department(db, "Tablets", DepartmentType.Production);
        var away = await Department(db, "Syrups", DepartmentType.Production);
        var author = await Person(db, away);
        var reviewer = await Person(db, home, Keys.Where(key => key != PermissionKeys.CanViewExpiryAcrossDepartments).ToArray());
        var workflow = await TestWorkflow.Set(db, Raw);
        var role = new Role { Id = Guid.NewGuid(), Name = "Disposal approver", Type = DepartmentType.NonProduction };
        db.AddRange(role, new ApprovalStage { Id = Guid.NewGuid(), ApprovalId = workflow, Order = 1, Required = true, RoleId = role.Id });
        var first = await Disposal(db, away, author);
        var second = await Disposal(db, away, author);
        Assert.Empty(await Queue(db, reviewer));
        var link = new IdentityUserRole<Guid> { UserId = reviewer, RoleId = role.Id };
        db.Add(link);
        await db.SaveChangesAsync();
        Assert.Equal(2, (await Queue(db, reviewer)).Count);
        Assert.True(await DirectApprovals.SharedStage(db, Raw, first, reviewer));
        Assert.Equal(("", true), await Decide(db, first, reviewer));
        db.Remove(link);
        await db.SaveChangesAsync();
        Assert.False(await DirectApprovals.SharedStage(db, Raw, second, reviewer));
        Assert.Empty(await DirectApprovals.Waiting(db, reviewer, [role.Id], only: Raw));
        Assert.Equal(("Approval.Department", false), await Decide(db, second, reviewer));
    }

    [Fact]
    public async Task Production_people_decide_only_for_their_own_department_and_others_for_all()
    {
        await using var db = Db();
        var (tablets, syrups, quality) = (await Department(db, "Tablets", DepartmentType.Production), await Department(db, "Syrups", DepartmentType.Production),
            await Department(db, "Quality", DepartmentType.NonProduction));
        var (raiser, own, other, qa) = (await Person(db, tablets), await Person(db, tablets, Keys), await Person(db, syrups, Keys), await Person(db, quality, Keys));
        var workflow = await TestWorkflow.Set(db, Raw);
        var role = new Role { Id = Guid.NewGuid(), Name = "Approvers" };
        db.Add(role);
        db.AddRange(new[] { own, other, qa }.Select(user => new IdentityUserRole<Guid> { UserId = user, RoleId = role.Id }));
        db.Add(new ApprovalStage { Id = Guid.NewGuid(), ApprovalId = workflow, Order = 1, Required = true, RoleId = role.Id });
        await db.SaveChangesAsync();
        var (first, second) = (await Disposal(db, tablets, raiser), await Disposal(db, tablets, raiser));

        Assert.Empty(await Queue(db, other));
        Assert.Equal(2, (await Queue(db, own)).Count);
        Assert.Equal(2, (await Queue(db, qa)).Count);
        Assert.Equal(("Approval.Department", false), await Decide(db, first, other));
        Assert.Equal(("", true), await Decide(db, first, own));
        Assert.Equal(("", true), await Decide(db, second, qa));
    }

    [Fact]
    public async Task A_rejection_closes_the_round_tells_the_requester_and_needs_no_later_stage()
    {
        await using var db = Db();
        var quality = await Department(db, "Quality", DepartmentType.NonProduction);
        var (raiser, first, second) = (await Person(db, quality, Keys), await Person(db, quality, Keys), await Person(db, quality, Keys));
        await TestWorkflow.Set(db, Raw, first, second);
        var id = await Disposal(db, quality, raiser);
        Assert.Equal(("", true), await Decide(db, id, first, ApprovalStatus.Rejected, "No evidence"));
        Assert.Empty(await Queue(db, second));
        var alert = await db.Set<AlertDispatchRequest>().SingleAsync();
        Assert.Equal(NotificationType.ApprovalRejected, alert.Type);
        Assert.Contains("No evidence", alert.Message);
    }

    [Fact]
    public async Task A_change_drops_the_signatures_and_starts_again()
    {
        await using var db = Db();
        var quality = await Department(db, "Quality", DepartmentType.NonProduction);
        var (raiser, first, second) = (await Person(db, quality, Keys), await Person(db, quality, Keys), await Person(db, quality, Keys));
        await TestWorkflow.Set(db, Raw, first, second);
        var id = await Disposal(db, quality, raiser);
        Assert.Equal(("", false), await Decide(db, id, first));
        await DirectApprovals.Restart(db, Raw, id);
        await db.SaveChangesAsync();
        Assert.Equal([id], await Queue(db, first));
        Assert.Empty(await Queue(db, second));
        Assert.Single(await db.ApprovalActionLogs.ToListAsync());
    }

    [Fact]
    public async Task A_delegate_who_holds_the_permission_signs_for_the_approver()
    {
        await using var db = Db();
        var quality = await Department(db, "Quality", DepartmentType.NonProduction);
        var (raiser, approver, cover, without) = (await Person(db, quality, Keys), await Person(db, quality, Keys), await Person(db, quality, Keys), await Person(db, quality));
        await TestWorkflow.Set(db, Raw, approver);
        var id = await Disposal(db, quality, raiser);
        db.AddRange(new[] { cover, without, raiser }.Select(person => new ApprovalDelegation
            { Id = Guid.NewGuid(), DelegatorId = approver, DelegateId = person, StartsAt = DateTime.UtcNow.AddHours(-1), EndsAt = DateTime.UtcNow.AddDays(1) }));
        await db.SaveChangesAsync();

        Assert.Equal([id], await Queue(db, approver, cover));
        Assert.Empty(await Queue(db, approver, without));
        Assert.Empty(await Queue(db, approver, raiser));
        Assert.NotEqual("", (await Decide(db, id, raiser)).Error);
        Assert.Equal(("", true), await Decide(db, id, cover));
        Assert.Equal(approver, (await db.ApprovalActionLogs.SingleAsync()).UserId);
    }

    [Fact]
    public async Task A_request_left_from_before_waits_for_anyone_with_the_permission()
    {
        await using var db = Db();
        var quality = await Department(db, "Quality", DepartmentType.NonProduction);
        var (raiser, approver, without) = (await Person(db, quality, Keys), await Person(db, quality, Keys), await Person(db, quality));
        var id = await Disposal(db, quality, raiser);
        Assert.Equal([id], await Queue(db, approver));
        Assert.Empty(await Queue(db, without));
        Assert.Empty(await Queue(db, raiser));
        Assert.Equal(("", true), await Decide(db, id, approver));
    }

    [Fact]
    public async Task A_transfer_raised_before_its_workflow_waits_for_the_workflow_set_up_later()
    {
        await using var db = Db();
        var stores = await Department(db, "Stores", DepartmentType.NonProduction);
        var production = await Department(db, "Production", DepartmentType.NonProduction);
        string[] keys = [PermissionKeys.CanApproveIncomingStockTransferRequest, PermissionKeys.CanRejectIncomingStockTransferRequest];
        var (raiser, named, other) = (await Person(db, production, keys), await Person(db, stores, keys), await Person(db, stores, keys));
        var material = new Material { Id = Guid.NewGuid(), Name = "Lactose", Kind = MaterialKind.Raw };
        var transfer = new DOMAIN.Entities.ProductionSchedules.StockTransfers.StockTransfer { Id = Guid.NewGuid(), Code = "ST-001", MaterialId = material.Id, Material = material, CreatedById = raiser };
        var source = new DOMAIN.Entities.ProductionSchedules.StockTransfers.StockTransferSource { Id = Guid.NewGuid(), StockTransferId = transfer.Id,
            FromDepartmentId = stores.Id, ToDepartmentId = production.Id, Quantity = 5, Status = DOMAIN.Entities.ProductionSchedules.StockTransfers.StockTransferStatus.InProgress };
        db.AddRange(transfer, source);
        await db.SaveChangesAsync();
        async Task<List<Guid>> Transfers(Guid person) =>
            (await Repository(db).GetPendingApprovalKeys(person, await db.UserRoles.Where(link => link.UserId == person).Select(link => link.RoleId).ToListAsync(), null))
                .Where(item => item.ModelType == DirectApprovalTypes.Transfer).Select(item => item.Id).ToList();

        // Waiting with no workflow: anyone in the supplying store with the keys may decide.
        Assert.Equal([source.Id], await Transfers(named));
        Assert.Equal([source.Id], await Transfers(other));

        // The workflow set up afterwards applies at once, because no stages are stored before the first signature.
        await TestWorkflow.Set(db, DirectApprovalTypes.Transfer, named);
        Assert.Equal([source.Id], await Transfers(named));
        Assert.Empty(await Transfers(other));
        var refused = await DirectApprovals.Decide(db, DirectApprovalTypes.Transfer, source.Id, other, ApprovalStatus.Approved);
        Assert.Equal("Approval.Unauthorized", refused.Error.Code);
        var decided = await DirectApprovals.Decide(db, DirectApprovalTypes.Transfer, source.Id, named, ApprovalStatus.Approved);
        Assert.True(decided.IsSuccess && decided.Value);
        await db.SaveChangesAsync();
        Assert.Equal(named, (await db.DocumentApprovals.SingleAsync(row => row.ModelId == source.Id)).ApprovedById);
    }

    [Fact]
    public async Task The_shared_approve_and_reject_leave_these_to_their_own_page()
    {
        await using var db = Db();
        var quality = await Department(db, "Quality", DepartmentType.NonProduction);
        var (raiser, approver) = (await Person(db, quality, Keys), await Person(db, quality, Keys));
        await TestWorkflow.Set(db, Raw, approver);
        var id = await Disposal(db, quality, raiser);
        var roles = await db.UserRoles.Where(link => link.UserId == approver).Select(link => link.RoleId).ToListAsync();
        Assert.Equal("Approval.OwnPage", (await Repository(db).ApproveItem(Raw, id, approver, roles)).Error.Code);
        Assert.Equal("Approval.OwnPage", (await Repository(db).RejectItem(Raw, id, approver, roles, "No")).Error.Code);
        Assert.Equal(MaterialDisposalStatus.Pending, (await db.MaterialDisposals.SingleAsync()).Status);
    }

    [Fact]
    public async Task Handing_over_approval_rights_moves_an_open_stage()
    {
        await using var db = Db();
        var quality = await Department(db, "Quality", DepartmentType.NonProduction);
        var (raiser, first, leaving) = (await Person(db, quality, Keys), await Person(db, quality, Keys), await Person(db, quality, [.. Keys, PermissionKeys.CanTransferApprovalRights]));
        var receiver = await Person(db, quality, [.. Keys, PermissionKeys.CanViewPendingApprovals]);
        await TestWorkflow.Set(db, Raw, first, leaving);
        var id = await Disposal(db, quality, raiser);
        Assert.Equal(("", false), await Decide(db, id, first));
        var moved = await Repository(db).TransferApprovalRights(new TransferApprovalRequest { FromUserId = leaving, ToUserId = receiver }, leaving);
        Assert.True(moved.IsSuccess, moved.IsFailure ? moved.Error.Description : null);
        Assert.Equal([id], await Queue(db, receiver));
        Assert.Equal(("", true), await Decide(db, id, receiver));
    }

    [Fact]
    public void Approving_a_service_invoice_has_its_own_key()
    {
        var policies = typeof(ServiceProformaInvoiceController).GetMethod("ApproveServiceProformaInvoice")!.GetCustomAttributes<AuthorizeAttribute>().Select(item => item.Policy);
        Assert.Contains(ServiceKeys.ApproveProformaInvoice, policies);
        Assert.DoesNotContain(ServiceKeys.CreatePurchaseOrder, policies);
        Assert.Single(PermissionUtils.GeneratePermissions(), permission => permission.Key == ServiceKeys.ApproveProformaInvoice);
    }

    private sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("APPROVAL_STEP_TEST_DB"))) Skip = "Set APPROVAL_STEP_TEST_DB to a disposable PostgreSQL database.";
        }
    }

    /// <summary>The waiting lists use subqueries an in-memory database does not translate, so every one is run on the real engine.</summary>
    [PostgresFact]
    public async Task PostgreSQL_reads_every_waiting_list_and_lets_one_of_two_people_sign_a_stage()
    {
        // The test deletes and creates this database, so it only ever runs against the throwaway one, under its own name.
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("APPROVAL_STEP_TEST_DB"));
        Assert.True(connection.Host is "127.0.0.1" or "localhost", "Use a disposable loopback database.");
        connection.Database = "oryx_direct_approval_test";
        ApplicationDbContext Connect() => new(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection.ConnectionString).Options, new Nobody());
        await using var db = Connect();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();
        foreach (var type in DirectApprovalTypes.All)
        {
            Assert.Empty(await type.Waiting(db, null).AsNoTracking().ToListAsync());
            Assert.Null(await type.Waiting(db, Guid.NewGuid()).AsNoTracking().FirstOrDefaultAsync());
        }
        var shared = Guid.NewGuid();
        var scope = new ApprovalDepartmentScope(Guid.NewGuid()) { Division = Division.BetaLactam };
        var queues = new PendingApprovalQueries(db, Guid.NewGuid(), [shared], scope, sharedRoleIds: [shared]).Keys().ToList();
        Assert.Equal(28, queues.Count);
        foreach (var queue in queues) Assert.Empty(await queue.ToListAsync());

        var quality = await Department(db, "Quality", DepartmentType.NonProduction);
        var (raiser, one, two) = (await Person(db, quality, Keys), await Person(db, quality, Keys), await Person(db, quality, Keys));
        var workflow = await TestWorkflow.Set(db, Raw);
        var role = new Role { Id = Guid.NewGuid(), Name = "Approvers" };
        db.AddRange(role, new IdentityUserRole<Guid> { UserId = one, RoleId = role.Id }, new IdentityUserRole<Guid> { UserId = two, RoleId = role.Id },
            new ApprovalStage { Id = Guid.NewGuid(), ApprovalId = workflow, Order = 1, Required = true, RoleId = role.Id },
            new ApprovalStage { Id = Guid.NewGuid(), ApprovalId = workflow, Order = 2, Required = true, RoleId = role.Id });
        await db.SaveChangesAsync();
        await db.Database.OpenConnectionAsync();
        await db.Database.ExecuteSqlRawAsync("SET session_replication_role = replica");
        for (var round = 0; round < 10; round++)
        {
            var id = await Disposal(db, quality, raiser);
            async Task<bool> Sign(Guid person)
            {
                await using var own = Connect();
                var result = await DirectApprovals.Decide(own, Raw, id, person, ApprovalStatus.Approved);
                return result.IsSuccess && (await DirectApprovals.Save(own)).IsSuccess;
            }
            var signed = await Task.WhenAll(Sign(one), Sign(two));
            // Both may sign when one finished first, because then they signed different stages. Never the same stage twice.
            var rows = await db.DocumentApprovals.AsNoTracking().Where(row => row.ModelId == id).ToListAsync();
            Assert.Equal(2, rows.Count);
            Assert.Equal(signed.Count(done => done), rows.Count(row => row.Status == ApprovalStatus.Approved));
        }
    }
}
