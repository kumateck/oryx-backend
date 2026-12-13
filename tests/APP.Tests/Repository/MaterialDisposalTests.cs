using APP.Services.Approvals;
using System.Reflection;
using API.Controllers;
using APP.Repository;
using APP.Tests.QcWorksheets;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using DOMAIN.Entities.Warehouses;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace APP.Tests.Repository;

public sealed class MaterialDisposalTests
{
    internal const string PgConnection = "ORYX_MATERIAL_DISPOSAL_TEST_CONNECTION";
    private const MaterialKind Raw = MaterialKind.Raw;
    private const MaterialKind Packaging = MaterialKind.Package;

    [Theory]
    [InlineData("ListRaw", PermissionKeys.CanViewRawMaterialDisposal)]
    [InlineData("ListPackaging", PermissionKeys.CanViewPackagingMaterialDisposal)]
    [InlineData("RequestRaw", PermissionKeys.CanRequestRawMaterialDisposal)]
    [InlineData("RequestPackaging", PermissionKeys.CanRequestPackagingMaterialDisposal)]
    [InlineData("ApproveRaw", PermissionKeys.CanApproveRawMaterialDisposal)]
    [InlineData("ApprovePackaging", PermissionKeys.CanApprovePackagingMaterialDisposal)]
    [InlineData("RejectRaw", PermissionKeys.CanRejectRawMaterialDisposal)]
    [InlineData("RejectPackaging", PermissionKeys.CanRejectPackagingMaterialDisposal)]
    [InlineData("CompleteRaw", PermissionKeys.CanCompleteRawMaterialDisposal)]
    [InlineData("CompletePackaging", PermissionKeys.CanCompletePackagingMaterialDisposal)]
    public void Every_action_uses_the_named_variant_permission(string method, string permission)
    {
        var action = typeof(MaterialDisposalController).GetMethod(method)!;
        Assert.Equal(permission, Assert.Single(action.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Null(action.GetCustomAttribute<AllowAnonymousAttribute>());
    }

    [Theory]
    [InlineData(Raw)]
    [InlineData(Packaging)]
    public async Task Approval_keeps_stock_on_the_shelf_and_completion_removes_it_once(MaterialKind kind)
    {
        await using var db = Database();
        await VerifyLifecycle(db, kind);
    }

    [MaterialDisposalPostgresFact]
    public async Task PostgreSQL_completion_commits_the_audit_and_only_one_competing_disposal()
    {
        await using var db = Database(postgres: true);
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();
        await VerifyLifecycle(db, Raw, concurrent: true);
    }

    [Fact]
    public async Task Rejects_other_kind_cross_department_and_retest_or_reservation_conflicts()
    {
        await using var db = Database();
        var seed = await Seed(db, Raw);
        var repo = new MaterialDisposalRepository(db);
        var create = new RequestMaterialDisposal(seed.Shelf.Id, 5, "After expiry");
        Assert.Equal("MaterialDisposal.Permission", (await repo.Request(seed.Requester, Packaging, create)).Error.Code);
        Assert.Equal("MaterialDisposal.Permission", (await repo.List(seed.Foreign, Raw, MaterialDisposalStatus.Pending, 1)).Error.Code);
        Assert.Equal("MaterialDisposal.Department", (await repo.Request(seed.Foreign, Raw, create)).Error.Code);
        seed.Shelf.MaterialBatch.RetestDate = DateTime.UtcNow.AddDays(30);
        await db.SaveChangesAsync();
        Assert.Equal("MaterialDisposal.NotExpired", (await repo.Request(seed.Requester, Raw, create)).Error.Code);
        seed.Shelf.MaterialBatch.RetestDate = null;
        db.Add(new MaterialBatchReservedQuantity
        {
            MaterialBatch = seed.Shelf.MaterialBatch, WarehouseLocationShelf = seed.Shelf.WarehouseLocationShelf,
            Warehouse = seed.Shelf.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse, Quantity = 1,
        });
        await db.SaveChangesAsync();
        Assert.Equal("MaterialDisposal.Reserved", (await repo.Request(seed.Requester, Raw, create)).Error.Code);
        Assert.Empty(await db.MaterialDisposals.ToListAsync());
        Assert.Equal(5, seed.Shelf.Quantity);
    }

    [Fact]
    public async Task Rejection_leaves_stock_and_allows_a_new_request()
    {
        await using var db = Database();
        var seed = await Seed(db, Raw);
        var repo = new MaterialDisposalRepository(db);
        var create = new RequestMaterialDisposal(seed.Shelf.Id, 5, "After expiry");
        var requested = await repo.Request(seed.Requester, Raw, create);
        Assert.True((await repo.Decide(seed.Reviewer, Raw, requested.Value, MaterialDisposalStatus.Rejected, "Evidence incomplete")).IsSuccess);
        Assert.Equal("MaterialDisposal.Status", (await repo.Decide(seed.Completer, Raw, requested.Value, MaterialDisposalStatus.Disposed, "Certificate B2")).Error.Code);
        Assert.True((await repo.Request(seed.Requester, Raw, create)).IsSuccess);
        Assert.Equal(5, seed.Shelf.Quantity);
        Assert.Empty(await db.InventoryLedgers.ToListAsync());
    }

    [Fact]
    public async Task With_no_approval_document_the_system_approves_and_the_stock_still_waits_for_disposal()
    {
        await using var db = Database();
        var seed = await Seed(db, Raw);
        db.ApprovalStages.RemoveRange(db.ApprovalStages);
        await db.SaveChangesAsync();
        var repo = new MaterialDisposalRepository(db);
        var requested = await repo.Request(seed.Requester, Raw, new RequestMaterialDisposal(seed.Shelf.Id, 5, "After expiry"));
        var disposal = await db.MaterialDisposals.SingleAsync(item => item.Id == requested.Value);
        Assert.Equal((MaterialDisposalStatus.Approved, null), (disposal.Status, disposal.ReviewedById));
        Assert.Null((await db.ApprovalActionLogs.SingleAsync()).UserId);
        Assert.Equal(5, seed.Shelf.Quantity);
        Assert.True((await repo.Decide(seed.Completer, Raw, requested.Value, MaterialDisposalStatus.Disposed, "Certificate B2")).IsSuccess);
    }

    private static async Task VerifyLifecycle(ApplicationDbContext db, MaterialKind kind, bool concurrent = false)
    {
        var seed = await Seed(db, kind);
        var repo = new MaterialDisposalRepository(db);
        var create = new RequestMaterialDisposal(seed.Shelf.Id, 5, "After expiry");
        var request = await repo.Request(seed.Requester, kind, create);
        Assert.True(request.IsSuccess, request.IsFailure ? request.Error.Description : null);
        Assert.Empty(await Waiting(db, seed.Requester));
        Assert.Empty(await Waiting(db, seed.Completer));
        var pending = Assert.Single(await Waiting(db, seed.Reviewer));
        Assert.Equal(kind == Raw ? "RawMaterialDisposal" : "PackagingMaterialDisposal", pending.Type);
        Assert.Equal(request.Value, pending.Id);
        Assert.Equal("MaterialDisposal.Exists", (await repo.Request(seed.Requester, kind, create)).Error.Code);
        Assert.Equal("MaterialDisposal.SelfReview", (await repo.Decide(seed.Requester, kind, request.Value, MaterialDisposalStatus.Approved, "I agree")).Error.Code);
        Assert.Equal("MaterialDisposal.Status", (await repo.Decide(seed.Completer, kind, request.Value, MaterialDisposalStatus.Disposed, "Certificate B2")).Error.Code);
        Assert.True((await repo.Decide(seed.Reviewer, kind, request.Value, MaterialDisposalStatus.Approved, "QA approved")).IsSuccess);
        Assert.Equal(5, seed.Shelf.Quantity);
        Assert.Empty(await db.InventoryLedgers.ToListAsync());

        if (concurrent)
        {
            async Task<SHARED.Result> Complete()
            {
                await using var independent = Database(postgres: true);
                return await new MaterialDisposalRepository(independent).Decide(seed.Completer, kind, request.Value,
                    MaterialDisposalStatus.Disposed, "Certificate B2");
            }
            var results = await Task.WhenAll(Complete(), Complete());
            Assert.Single(results.Where(result => result.IsSuccess));
            Assert.Equal("MaterialDisposal.Status", Assert.Single(results.Where(result => result.IsFailure)).Error.Code);
        }
        else
        {
            var completed = await repo.Decide(seed.Completer, kind, request.Value, MaterialDisposalStatus.Disposed, "Certificate B2");
            Assert.True(completed.IsSuccess, completed.IsFailure ? completed.Error.Description : null);
            Assert.Equal("MaterialDisposal.Status", (await repo.Decide(seed.Completer, kind, request.Value, MaterialDisposalStatus.Disposed, "Certificate B2")).Error.Code);
        }
        db.ChangeTracker.Clear();
        Assert.False(await db.ShelfMaterialBatches.IgnoreAutoIncludes().AnyAsync(row => row.Id == seed.Shelf.Id));
        var stock = await db.ShelfMaterialBatches.IgnoreQueryFilters().IgnoreAutoIncludes().SingleAsync(row => row.Id == seed.Shelf.Id);
        Assert.Equal(0, stock.Quantity);
        Assert.NotNull(stock.DeletedAt);
        var lot = await db.MaterialBatches.IgnoreAutoIncludes().SingleAsync(row => row.Id == seed.Shelf.MaterialBatchId);
        Assert.Equal(15, lot.TotalQuantity);
        Assert.Equal(10, lot.QuantityAssigned);
        var ledger = await db.InventoryLedgers.SingleAsync();
        Assert.Equal(-5, ledger.ChangeAmount);
        Assert.Equal(request.Value.ToString("D"), ledger.ReferenceId);
        Assert.Equal(5, (await db.BinCardInformation.SingleAsync()).QuantityIssued);
        var register = await repo.List(seed.Requester, kind, MaterialDisposalStatus.Disposed, 1);
        var row = Assert.Single(register.Value.Data);
        Assert.Equal("Certificate B2", row.DisposalReference);
        Assert.Equal("QA approved", row.ReviewReason);
        Assert.NotNull(row.DisposedAt);
    }

    private static async Task<List<(string Type, Guid Id)>> Waiting(ApplicationDbContext db, Guid user) =>
        (await DirectApprovals.Waiting(db, user, await db.UserRoles.Where(link => link.UserId == user).Select(link => link.RoleId).ToListAsync()))
            .Select(item => (item.Type.Name, item.Document.Id)).ToList();

    private static ApplicationDbContext Database(bool postgres = false)
    {
        var builder = new DbContextOptionsBuilder<ApplicationDbContext>();
        if (postgres)
        {
            var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable(PgConnection));
            if (connection.Host is not ("localhost" or "127.0.0.1") || connection.Database != "oryx_material_disposal_test")
                throw new InvalidOperationException("Use only the disposable loopback material disposal database.");
            builder.UseNpgsql(connection.ConnectionString);
        }
        else builder.UseInMemoryDatabase(Guid.NewGuid().ToString("N"));
        return new ApplicationDbContext(builder.Options, new NoCurrentUser());
    }

    private sealed record Seeded(ShelfMaterialBatch Shelf, Guid Requester, Guid Reviewer, Guid Completer, Guid Foreign);
    private static async Task<Seeded> Seed(ApplicationDbContext db, MaterialKind kind)
    {
        if (db.Database.IsRelational())
        {
            await db.Database.OpenConnectionAsync();
            await db.Database.ExecuteSqlRawAsync("SET session_replication_role = replica");
        }
        var department = new Department { Name = "Production" };
        var foreign = new Department { Name = "Other production" };
        var unit = new UnitOfMeasure { Name = "Kilogram", Symbol = "kg" };
        var batch = new MaterialBatch { Material = new Material { Name = "Lactose", Code = "RM1", Kind = kind }, UoM = unit,
            BatchNumber = "M1", ExpiryDate = DateTime.UtcNow.AddDays(-10), TotalQuantity = 20, QuantityAssigned = 15,
            Status = BatchStatus.Available };
        var warehouse = new Warehouse { Name = "Store", Department = department, Type = MaterialStoreLedger.StoreType(kind) };
        var shelf = new ShelfMaterialBatch { Quantity = 5, MaterialBatch = batch, UoM = unit,
            WarehouseLocationShelf = new WarehouseLocationShelf { Name = "S1", WarehouseLocationRack = new WarehouseLocationRack
                { WarehouseLocation = new WarehouseLocation { Warehouse = warehouse } } } };
        var otherShelf = new ShelfMaterialBatch { Quantity = 10, MaterialBatch = batch, UoM = unit,
            WarehouseLocationShelf = new WarehouseLocationShelf { Name = "S2", WarehouseLocationRack = new WarehouseLocationRack
                { WarehouseLocation = new WarehouseLocation { Warehouse = warehouse } } } };
        db.AddRange(shelf, otherShelf);
        var approval = MaterialDisposalRepository.DecisionPermission(kind, MaterialDisposalStatus.Approved);
        var requester = await Person(db, department, "requester", MaterialDisposalRepository.RequestPermission(kind), approval, MaterialDisposalRepository.ViewPermission(kind));
        var reviewer = await Person(db, department, "reviewer", MaterialDisposalRepository.ViewPermission(kind), approval, MaterialDisposalRepository.DecisionPermission(kind, MaterialDisposalStatus.Rejected));
        var completer = await Person(db, department, "completer", MaterialDisposalRepository.DecisionPermission(kind, MaterialDisposalStatus.Disposed));
        var foreignRequester = await Person(db, foreign, "foreign", MaterialDisposalRepository.RequestPermission(kind));
        await TestWorkflow.Set(db, DirectApprovalTypes.DisposalType(kind), reviewer);
        if (db.Database.IsRelational()) await db.Database.ExecuteSqlRawAsync("SET session_replication_role = DEFAULT");
        return new Seeded(shelf, requester, reviewer, completer, foreignRequester);
    }

    private static async Task<Guid> Person(ApplicationDbContext db, Department department, string name, params string[] grants)
    {
        var user = new User { Id = Guid.NewGuid(), UserName = name, FirstName = name, LastName = "Operator", Department = department };
        var role = new Role { Id = Guid.NewGuid(), Name = name };
        db.AddRange(user, role, new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
        foreach (var grant in grants)
        {
            var claim = new IdentityRoleClaim<Guid> { RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = grant };
            db.Add(claim);
            await db.SaveChangesAsync();
            db.Add(new PermissionType { RoleClaimId = claim.Id, Key = grant, Type = "assigned" });
        }
        await db.SaveChangesAsync();
        return user.Id;
    }
}

public sealed class MaterialDisposalPostgresFactAttribute : FactAttribute
{
    public MaterialDisposalPostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(MaterialDisposalTests.PgConnection)))
            Skip = "Set the disposable local material disposal PostgreSQL connection to run.";
    }
}
