using System.Reflection;
using API.Controllers;
using APP.IRepository;
using APP.Repository;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.StockAdjustments;
using DOMAIN.Entities.Users;
using DOMAIN.Entities.Warehouses;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using SHARED;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

public sealed class StockAdjustmentApprovalTests
{
    internal const string PostgresConnection = "ORYX_STOCK_ADJUSTMENT_TEST_CONNECTION";
    private static readonly Guid WarehouseDepartmentId = Guid.NewGuid();

    private sealed class WarehouseSession : ICurrentUserService
    {
        public Guid? UserId { get; set; }
        public Guid? DepartmentId => WarehouseDepartmentId;
        public string DepartmentType => nameof(SHARED.DepartmentType.Production);
    }

    [Fact]
    public void Material_options_require_the_create_adjustment_key()
    {
        var action = typeof(StockAdjustmentController).GetMethod(nameof(StockAdjustmentController.GetStockAdjustmentMaterialOptions))!;
        Assert.Empty(action.GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.Equal(PermissionKeys.CanCreateMaterialStockAdjustment, Assert.Single(action.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Single(PermissionUtils.GeneratePermissions(), permission => permission.Key == PermissionKeys.CanCreateMaterialStockAdjustment);
    }

    [Fact]
    public async Task Material_options_writes_and_reads_use_the_signed_in_department()
    {
        var session = new WarehouseSession();
        await using var db = Database(session: session);
        var record = await Seed(db, MaterialKind.Raw);
        var otherDepartment = new Department { Id = Guid.NewGuid(), Name = "Other warehouse", Type = DepartmentType.Production };
        var outsider = await AddPerson(db, otherDepartment, "Outsider");
        var homeDepartment = record.Shelf.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse.Department;
        var localUnlinked = NewShelf(MaterialKind.Raw, record.Shelf.WarehouseLocationShelf);
        localUnlinked.MaterialBatch.Material.Code = "OTHER";
        localUnlinked.MaterialBatch.Material.Departments.Add(new MaterialDepartment { Department = otherDepartment, UoM = localUnlinked.UoM });
        db.Add(localUnlinked);
        await db.SaveChangesAsync();
        using var services = Services(db);
        var repository = new StockAdjustmentRepository(db, Repository(db, services), Mapper);

        Assert.Equal(ErrorType.Forbidden, (await repository.GetMaterialOptions(record.Unpermitted.Id, MaterialKind.Raw, 1, 30, null!)).Error.Type);
        var options = await repository.GetMaterialOptions(record.Shared.Id, MaterialKind.Raw, 1, 30, null!);
        Assert.Equal(record.Shelf.MaterialBatch.MaterialId, Assert.Single(options.Value.Data).Id);
        Assert.Empty((await repository.GetMaterialOptions(record.Shared.Id, MaterialKind.Raw, 1, 30, "OTHER")).Value.Data);

        var request = new CreateStockAdjustmentRequest
        {
            AdjustmentNumber = "DEPT-COUNT", AdjustmentDate = DateTime.UtcNow, TargetType = StockAdjustmentTarget.Material,
            Lines = [new CreateStockAdjustmentLineRequest { ModelId = localUnlinked.Id, PhysicalCount = 8 }],
        };
        session.UserId = record.Shared.Id;
        Assert.Equal("ShelfMaterialBatch.NotFound", (await repository.CreateStockAdjustment(request, record.Shared.Id)).Error.Code);
        db.ChangeTracker.Clear();
        request.Lines[0].ModelId = record.Shelf.Id;
        var created = await repository.CreateStockAdjustment(request, record.Shared.Id);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Description : null);
        Assert.Equal(homeDepartment.Id, (await db.StockAdjustments.FindAsync(created.Value.Id))!.DepartmentId);

        session.UserId = outsider.Id;
        Assert.Empty((await repository.GetStockAdjustments(1, 30, null!)).Value.Data);
        Assert.Equal("StockAdjustment.NotFound", (await repository.GetStockAdjustment(created.Value.Id)).Error.Code);
        session.UserId = record.Shared.Id;
        Assert.Equal(created.Value.Id, Assert.Single((await repository.GetStockAdjustments(1, 30, null!)).Value.Data).Id);
        Assert.True((await repository.GetStockAdjustment(created.Value.Id)).IsSuccess);
    }

    [Theory]
    [InlineData(MaterialKind.Raw, true)]
    [InlineData(MaterialKind.Raw, false)]
    [InlineData(MaterialKind.Package, true)]
    [InlineData(MaterialKind.Package, false)]
    public async Task Either_assigned_supervisor_decides_once_and_the_other_specialist_is_refused(MaterialKind kind, bool useSharedRole)
    {
        await using var db = Database();
        var record = await Seed(db, kind);
        using var services = Services(db);
        var repo = Repository(db, services);

        await repo.CreateInitialApprovalsAsync(nameof(StockAdjustment), record.Adjustment.Id);
        Assert.All(record.Adjustment.Approvals, stage => Assert.Equal(record.VariantWorkflowId, stage.ApprovalId));
        Assert.Equal(3, record.Adjustment.Approvals.Count(stage => stage.ActivatedAt.HasValue));
        var wrongRole = await repo.ApproveItem(nameof(StockAdjustment), record.Adjustment.Id,
            record.Other.Id, [record.Other.Role], "Wrong store type");
        Assert.Equal("Approval.Unauthorized", wrongRole.Error.Code);
        var noGrant = await repo.ApproveItem(nameof(StockAdjustment), record.Adjustment.Id,
            record.Unpermitted.Id, [record.Unpermitted.Role], "No approval grant");
        Assert.Equal("Approval.Permission", noGrant.Error.Code);
        var late = await repo.ApproveItem(nameof(StockAdjustment), record.Adjustment.Id,
            record.Later.Id, [record.Later.Role], "Out of sequence");
        Assert.Equal("Approval.Unauthorized", late.Error.Code);

        var winner = useSharedRole ? record.Shared : record.Specialist;
        var alternative = useSharedRole ? record.Specialist : record.Shared;
        Assert.True((await repo.ApproveItem(nameof(StockAdjustment), record.Adjustment.Id,
            winner.Id, [winner.Role], "First level verified")).IsSuccess);
        Assert.False(record.Adjustment.Approved);
        Assert.Equal(10m, record.Shelf.Quantity);
        Assert.Equal("Approval.Unauthorized", (await repo.ApproveItem(nameof(StockAdjustment), record.Adjustment.Id,
            alternative.Id, [alternative.Role], "Already decided")).Error.Code);

        Assert.True((await repo.ApproveItem(nameof(StockAdjustment), record.Adjustment.Id,
            record.Later.Id, [record.Later.Role], "Count confirmed")).IsSuccess);
        Assert.True(record.Adjustment.Approved);
        Assert.Equal(8m, record.Shelf.Quantity);
        Assert.Single(await db.InventoryLedgers.ToListAsync());
        Assert.Equal(winner.Role, Assert.Single(record.Adjustment.Approvals,
            stage => stage.Order == 1 && stage.Status == ApprovalStatus.Approved).RoleId);
        Assert.Equal(2, await db.ApprovalActionLogs.CountAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Submitter_can_approve_a_count_when_their_own_role_or_user_is_assigned(bool byRole)
    {
        await using var db = Database();
        var record = await Seed(db, MaterialKind.Raw, addLaterLevel: false);
        var submitter = record.Shared;
        record.Adjustment.CreatedById = submitter.Id;
        if (!byRole)
        {
            var assignment = await db.ApprovalStages.SingleAsync(stage =>
                stage.ApprovalId == record.VariantWorkflowId && stage.RoleId == submitter.Role);
            assignment.RoleId = null;
            assignment.UserId = submitter.Id;
        }
        await db.SaveChangesAsync();
        using var services = Services(db);
        var repository = Repository(db, services);
        var model = nameof(StockAdjustment);
        var id = record.Adjustment.Id;
        await repository.CreateInitialApprovalsAsync(model, id);

        Assert.Equal(id, Assert.Single((await repository.GetPendingApprovalKeys(submitter.Id, [submitter.Role])),
            entry => entry.ModelType == model).Id);
        Assert.DoesNotContain(await repository.GetPendingApprovalKeys(submitter.Id, [submitter.Role], record.Other.Id),
            entry => entry.Id == id);
        Assert.Equal("Approval.OwnWork", (await repository.RejectItem(model, id, submitter.Id, [submitter.Role], "Reject")).Error.Code);
        Assert.Equal(10m, record.Shelf.Quantity);
        Assert.True((await repository.ApproveItem(model, id, submitter.Id, [submitter.Role], "Count verified")).IsSuccess);
        Assert.True(record.Adjustment.Approved);
        Assert.Equal(8m, record.Shelf.Quantity);
        Assert.Equal(submitter.Id, (await db.ApprovalActionLogs.SingleAsync()).UserId);
        Assert.DoesNotContain(await repository.GetPendingApprovalKeys(submitter.Id, [submitter.Role]), entry => entry.Id == id);
        Assert.Equal("StockAdjustment.Decided", (await repository.ApproveItem(model, id, submitter.Id, [submitter.Role])).Error.Code);
    }

    [Fact]
    public async Task Submitting_a_count_assigns_the_workflow_from_the_shelf()
    {
        await using var db = Database();
        var record = await Seed(db, MaterialKind.Package);
        using var services = Services(db);
        var approvals = Repository(db, services);
        var repository = new StockAdjustmentRepository(db, approvals, null!);
        var request = new CreateStockAdjustmentRequest
        {
            AdjustmentNumber = "PACK-COUNT",
            AdjustmentDate = DateTime.UtcNow,
            TargetType = StockAdjustmentTarget.Material,
            Lines = [new CreateStockAdjustmentLineRequest { ModelId = record.Shelf.Id, PhysicalCount = 8 }],
        };

        Assert.Equal("StockAdjustment.Permission", (await repository.CreateStockAdjustment(request, record.Unpermitted.Id)).Error.Code);
        var result = await repository.CreateStockAdjustment(request, record.Shared.Id);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        Assert.False(result.Value.Approved);
        var assigned = await db.StockAdjustmentApprovals.Where(stage => stage.StockAdjustmentId == result.Value.Id).ToListAsync();
        Assert.NotEmpty(assigned);
        Assert.All(assigned, stage => Assert.Equal(record.VariantWorkflowId, stage.ApprovalId));
        Assert.Equal(10m, record.Shelf.Quantity);
    }

    [Fact]
    public async Task Shared_route_handles_mixed_stock_and_rejection_closes_all_alternatives()
    {
        await using var db = Database();
        var raw = await Seed(db, MaterialKind.Raw);
        var packaging = NewShelf(MaterialKind.Package, raw.Shelf.WarehouseLocationShelf);
        raw.Adjustment.Lines.Add(new StockAdjustmentLine { ShelfMaterialBatch = packaging, ReasonCode = "Count" });
        await db.SaveChangesAsync();
        using var services = Services(db);
        var repo = Repository(db, services);
        await repo.CreateInitialApprovalsAsync(nameof(StockAdjustment), raw.Adjustment.Id);
        Assert.NotEqual(raw.VariantWorkflowId, Assert.Single(raw.Adjustment.Approvals).ApprovalId);

        var variant = new StockAdjustment { AdjustmentNumber = "Raw count", TargetType = StockAdjustmentTarget.Material,
            Lines = [new StockAdjustmentLine { ShelfMaterialBatch = raw.Shelf, ReasonCode = "Count", SystemQuantitySnapshot = 10, PhysicalCount = 8, Variance = -2 }] };
        db.Add(variant);
        await db.SaveChangesAsync();
        await repo.CreateInitialApprovalsAsync(nameof(StockAdjustment), variant.Id);
        Assert.True((await repo.RejectItem(nameof(StockAdjustment), variant.Id,
            raw.Specialist.Id, [raw.Specialist.Role], "Count cannot be verified")).IsSuccess);
        Assert.Equal("StockAdjustment.Decided", (await repo.ApproveItem(nameof(StockAdjustment), variant.Id,
            raw.Shared.Id, [raw.Shared.Role], "Second decision")).Error.Code);
        Assert.Equal(10m, raw.Shelf.Quantity);
        Assert.Empty(await db.InventoryLedgers.ToListAsync());
    }

    [StockAdjustmentPostgresFact]
    public async Task PostgreSQL_serializes_competing_approvers_and_posts_the_adjustment_once()
    {
        await using var db = Database(postgres: true);
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();
        var record = await Seed(db, MaterialKind.Package, addLaterLevel: false);
        using var services = Services(db);
        await Repository(db, services).CreateInitialApprovalsAsync(nameof(StockAdjustment), record.Adjustment.Id);

        async Task<bool> Decide(Person person)
        {
            await using var caller = Database(postgres: true);
            using var dependencies = Services(caller);
            var result = await Repository(caller, dependencies).ApproveItem(nameof(StockAdjustment), record.Adjustment.Id,
                person.Id, [person.Role], "Approved actual count");
            if (result.IsFailure) Assert.Equal("StockAdjustment.Decided", result.Error.Code);
            return result.IsSuccess;
        }
        Assert.Single(await Task.WhenAll(Decide(record.Shared), Decide(record.Specialist)), succeeded => succeeded);
        db.ChangeTracker.Clear();
        Assert.Equal(8m, (await db.ShelfMaterialBatches.SingleAsync()).Quantity);
        Assert.Single(await db.ApprovalActionLogs.ToListAsync());
        Assert.Single(await db.InventoryLedgers.ToListAsync());
    }

    [StockAdjustmentPostgresFact]
    public async Task Failed_stock_posting_leaves_the_adjustment_and_approval_pending()
    {
        await using var db = Database(postgres: true);
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();
        var record = await Seed(db, MaterialKind.Raw, addLaterLevel: false);
        using var services = Services(db);
        var repo = Repository(db, services);
        await repo.CreateInitialApprovalsAsync(nameof(StockAdjustment), record.Adjustment.Id);
        record.Shelf.DeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var result = await repo.ApproveItem(nameof(StockAdjustment), record.Adjustment.Id,
            record.Specialist.Id, [record.Specialist.Role], "Verified count");
        Assert.Equal("StockAdjustment.ShelfUnavailable", result.Error.Code);
        db.ChangeTracker.Clear();
        Assert.False((await db.StockAdjustments.SingleAsync()).Approved);
        Assert.All(await db.StockAdjustmentApprovals.ToListAsync(), stage => Assert.Equal(ApprovalStatus.Pending, stage.Status));
        Assert.Empty(await db.ApprovalActionLogs.ToListAsync());
        Assert.Empty(await db.InventoryLedgers.ToListAsync());
    }

    private static ServiceProvider Services(ApplicationDbContext db) => new ServiceCollection()
        .AddSingleton<IStockAdjustmentRepository>(new StockAdjustmentRepository(db, null!, null!)).BuildServiceProvider();

    private static readonly IMapper Mapper = new MapperConfiguration(config =>
    {
        config.CreateMap<CreateApprovalRequest, Approval>();
        config.CreateMap<CreateApprovalStageRequest, ApprovalStage>();
        config.CreateMap<UnitOfMeasure, UnitOfMeasureDto>();
    }).CreateMapper();

    private static ApprovalRepository Repository(ApplicationDbContext db, IServiceProvider services) =>
        new(db, Mapper, null!, null!, NullLogger<ApprovalRepository>.Instance, services, new NoOpProductionActivityStepEventPublisher());

    private static ApplicationDbContext Database(bool postgres = false, WarehouseSession? session = null)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>();
        if (postgres)
        {
            var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable(PostgresConnection));
            if (connection.Host is not ("127.0.0.1" or "localhost") || connection.Database != "oryx_stock_adjustment_test")
                throw new InvalidOperationException("Use the disposable loopback stock adjustment database.");
            options.UseNpgsql(connection.ConnectionString);
        }
        else options.UseInMemoryDatabase(Guid.NewGuid().ToString());
        return new ApplicationDbContext(options.Options, session ?? new WarehouseSession());
    }

    private sealed record Person(Guid Id, Guid Role);
    private sealed record AdjustmentSeed(StockAdjustment Adjustment, ShelfMaterialBatch Shelf, Guid VariantWorkflowId,
        Person Shared, Person Specialist, Person Other, Person Later, Person Unpermitted);

    private static async Task<AdjustmentSeed> Seed(ApplicationDbContext db, MaterialKind kind, bool addLaterLevel = true)
    {
        var department = new Department { Id = WarehouseDepartmentId, Name = "Warehouse", Type = DepartmentType.Production };
        var shelf = NewShelf(kind, new WarehouseLocationShelf { Name = "A1",
            WarehouseLocationRack = new WarehouseLocationRack { WarehouseLocation = new WarehouseLocation
                { Warehouse = new Warehouse { Name = "Store", Department = department } } } });
        shelf.MaterialBatch.Material.Departments.Add(new MaterialDepartment { Department = department, UoM = shelf.UoM });
        var adjustment = new StockAdjustment { AdjustmentNumber = "ADJ-1", TargetType = StockAdjustmentTarget.Material,
            Lines = [new StockAdjustmentLine { ShelfMaterialBatch = shelf, ReasonCode = "Count", SystemQuantitySnapshot = 10, PhysicalCount = 8, Variance = -2 }] };
        db.Add(adjustment);
        var shared = await AddPerson(db, department, "Shared supervisor");
        var specialist = await AddPerson(db, department, "Matching specialist");
        var other = await AddPerson(db, department, "Other specialist");
        var later = await AddPerson(db, department, "Second approver");
        var unpermitted = await AddPerson(db, department, "View only", grantDecision: false);
        using var services = Services(db);
        var repo = Repository(db, services);
        adjustment.CreatedById = other.Id;
        await db.SaveChangesAsync();
        var first = new List<CreateApprovalStageRequest> { Stage(shared, 1), Stage(specialist, 1), Stage(unpermitted, 1) };
        if (addLaterLevel) first.Add(Stage(later, 2));
        var key = kind == MaterialKind.Raw ? "RawStockAdjustment" : "PackageStockAdjustment";
        var workflow = await repo.CreateApproval(new CreateApprovalRequest { ItemType = key, ApprovalStages = first }, shared.Id);
        Assert.True(workflow.IsSuccess, workflow.IsFailure ? workflow.Error.Description : null);
        var otherKindKey = kind == MaterialKind.Raw ? "PackageStockAdjustment" : "RawStockAdjustment";
        Assert.True((await repo.CreateApproval(new CreateApprovalRequest { ItemType = otherKindKey,
            ApprovalStages = [Stage(shared, 1), Stage(other, 1)] }, shared.Id)).IsSuccess);
        Assert.True((await repo.CreateApproval(new CreateApprovalRequest { ItemType = "StockAdjustment",
            ApprovalStages = [Stage(shared, 1)] }, shared.Id)).IsSuccess);
        return new AdjustmentSeed(adjustment, shelf, workflow.Value, shared, specialist, other, later, unpermitted);
    }

    private static CreateApprovalStageRequest Stage(Person person, int order) =>
        new() { Order = order, Required = true, RoleId = person.Role };

    private static ShelfMaterialBatch NewShelf(MaterialKind kind, WarehouseLocationShelf location)
    {
        var unit = new UnitOfMeasure { Name = "Kilogram", Symbol = "kg" };
        return new ShelfMaterialBatch { WarehouseLocationShelf = location, Quantity = 10, UoM = unit,
            MaterialBatch = new MaterialBatch { Material = new Material { Name = kind.ToString(), Code = kind.ToString(), Kind = kind },
                UoM = unit, BatchNumber = kind.ToString(), TotalQuantity = 10, Status = BatchStatus.Available } };
    }

    private static async Task<Person> AddPerson(ApplicationDbContext db, Department department, string name, bool grantDecision = true)
    {
        var user = new User { Id = Guid.NewGuid(), UserName = name, FirstName = name, LastName = "User", Department = department };
        var role = new Role { Id = Guid.NewGuid(), Name = name, Type = DepartmentType.Production };
        db.AddRange(user, role, new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
        if (grantDecision)
        {
            foreach (var key in new[] { PermissionKeys.CanApprovePendingApproval, PermissionKeys.CanRejectPendingApproval,
                PermissionKeys.CanCreateMaterialStockAdjustment })
            {
                var claim = new IdentityRoleClaim<Guid> { RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key };
                db.Add(claim);
                await db.SaveChangesAsync();
                db.Add(new PermissionType { RoleClaimId = claim.Id, Key = key, Type = "assigned" });
            }
        }
        await db.SaveChangesAsync();
        return new Person(user.Id, role.Id);
    }
}

public sealed class StockAdjustmentPostgresFactAttribute : FactAttribute
{
    public StockAdjustmentPostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(StockAdjustmentApprovalTests.PostgresConnection)))
            Skip = "Set the disposable loopback PostgreSQL connection to run.";
    }
}
