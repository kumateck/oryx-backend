using APP.Repository;
using APP.Mapper;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.BillOfMaterials;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.Requisitions.Request;
using DOMAIN.Entities.Reports;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using DOMAIN.Entities.Warehouses;
using DOMAIN.Entities.Warehouses.Request;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SHARED;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>Real transactions, filters, retained approval cycles and independent-session contention.</summary>
public class ProductionMaterialRepairPostgresTests
{
    internal const string Variable = "ORYX_MATERIAL_REPAIR_TEST_CONNECTION";
    private static readonly Guid Actor = Guid.Parse("f1000000-0000-0000-0000-000000000001");
    private static readonly Guid DepartmentId = Guid.Parse("f1000000-0000-0000-0000-000000000002");
    private static readonly Guid BatchId = Guid.Parse("f1000000-0000-0000-0000-000000000003");
    private static readonly Guid ActivityId = Guid.Parse("f1000000-0000-0000-0000-000000000004");
    private static readonly Guid MaterialId = Guid.Parse("f1000000-0000-0000-0000-000000000005");
    private static readonly Guid RawBatch = Guid.Parse("f1000000-0000-0000-0000-000000000006");
    private static readonly Guid RequisitionId = Guid.Parse("f1000000-0000-0000-0000-000000000007");
    private static readonly Guid UnitId = Guid.Parse("f1000000-0000-0000-0000-000000000008");

    private sealed class CurrentUser : ICurrentUserService
    { public Guid? UserId => Actor; public Guid? DepartmentId => ProductionMaterialRepairPostgresTests.DepartmentId; public string DepartmentType => "Production"; }

    private static ApplicationDbContext Context()
    {
        var connection = Environment.GetEnvironmentVariable(Variable) ?? throw new InvalidOperationException("A disposable test connection is required.");
        var parsed = new NpgsqlConnectionStringBuilder(connection);
        if (parsed.Host is not ("127.0.0.1" or "localhost" or "/tmp") || parsed.Database != "oryx_material_repair_test")
            throw new InvalidOperationException("Only the dedicated local material-repair fixture is permitted.");
        return new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection).Options, new CurrentUser());
    }

    private static ApprovalRepository Approvals(ApplicationDbContext context) => new(context, null!, null!, null!,
        NullLogger<ApprovalRepository>.Instance, null!, new NoOpProductionActivityStepEventPublisher());

    private static async Task Seed()
    {
        await using var db = Context();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();
        await db.Database.OpenConnectionAsync();
        // Omitted, unrelated ERP graph edges are tolerated only while seeding this disposable slice.
        // Constraints are ON for every operation and assertion under test.
        await db.Database.ExecuteSqlRawAsync("SET session_replication_role = replica");
        var role = Guid.NewGuid();
        db.Departments.Add(new Department { Id = DepartmentId, Name = "Production", Type = DepartmentType.Production });
        db.Users.Add(new User { Id = Actor, UserName = "repair-operator", FirstName = "Repair", LastName = "Operator", DepartmentId = DepartmentId });
        db.Roles.Add(new Role { Id = role, Name = "Repair operator" });
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = Actor, RoleId = role });
        foreach (var (key, id) in new[] { (PermissionKeys.CanRepairBom, 701), (PermissionKeys.CanRepairPackaging, 702) })
        {
            db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = id, RoleId = role, ClaimType = AppConstants.Permission, ClaimValue = key });
            db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), Key = key, RoleClaimId = id, Type = "assigned" });
        }
        db.UnitOfMeasures.Add(new UnitOfMeasure { Id = UnitId, Name = "Milligram", Symbol = "mg" });
        var product = new Product { Id = Guid.NewGuid(), Name = "Repair product", DepartmentId = DepartmentId, FullBatchSize = 100, BaseUomId = UnitId };
        db.Products.Add(product);
        var style = new ProductPacking { Id = Guid.NewGuid(), ProductId = product.Id, Name = "Selected style" };
        db.ProductPackings.Add(style);
        var schedule = new ProductionSchedule { Id = Guid.NewGuid(), Code = "TEST", DepartmentId = DepartmentId, Status = ProductionStatus.InProgress };
        db.ProductionSchedules.Add(schedule);
        db.ProductionScheduleProducts.Add(new ProductionScheduleProduct { Id = BatchId, ProductId = product.Id,
            ProductionScheduleId = schedule.Id, ProductPackingId = style.Id, BatchSize = BatchSize.Full, Quantity = 100 });
        db.ProductionActivities.Add(new ProductionActivity { Id = ActivityId, ProductionScheduleProductId = BatchId, Code = "TEST-RUN", Status = ProductionStatus.InProgress });
        var raw = new Material { Id = MaterialId, Name = "Raw", Code = "RM-TEST", Kind = MaterialKind.Raw };
        var pack = new Material { Id = Guid.NewGuid(), Name = "Packaging", Code = "PM-TEST", Kind = MaterialKind.Package };
        db.Materials.AddRange(raw, pack);
        foreach (var material in new[] { raw, pack })
            db.MaterialDepartments.Add(new MaterialDepartment { MaterialId = material.Id, DepartmentId = DepartmentId, UoMId = UnitId });
        var bom = new BillOfMaterial { Id = Guid.NewGuid(), ProductId = product.Id, IsActive = true,
            Items = [new BillOfMaterialItem { MaterialId = MaterialId, BaseUoMId = UnitId, PrescribedQuantity = 20, BaseQuantity = 1, Order = 1 }] };
        db.BillOfMaterials.Add(bom);
        db.ProductBillOfMaterials.Add(new ProductBillOfMaterial { ProductId = product.Id, BillOfMaterialId = bom.Id, IsActive = true, EffectiveDate = DateTime.UtcNow.Date });
        db.ProductPackages.Add(new ProductPackage { ProductId = product.Id, ProductPackingId = style.Id, MaterialId = pack.Id, PrescribedQuantity = 30, Loose = 2, PackingExcessMargin = 2 });
        var floor = new Warehouse { Id = Guid.NewGuid(), Name = "Production", DepartmentId = DepartmentId, Type = WarehouseType.Production };
        db.Warehouses.Add(floor);
        foreach (var material in new[] { raw, pack })
        {
            var warehouse = new Warehouse { Id = Guid.NewGuid(), Name = material.Name, DepartmentId = DepartmentId,
                Type = material.Kind == MaterialKind.Raw ? WarehouseType.RawMaterialStorage : WarehouseType.PackagedStorage };
            var location = new WarehouseLocation { Id = Guid.NewGuid(), WarehouseId = warehouse.Id, Name = "Location" };
            var rack = new WarehouseLocationRack { Id = Guid.NewGuid(), WarehouseLocationId = location.Id, Name = "Rack" };
            var shelf = new WarehouseLocationShelf { Id = Guid.NewGuid(), WarehouseLocationRackId = rack.Id, Name = "Shelf" };
            var physical = new MaterialBatch { Id = material.Kind == MaterialKind.Raw ? RawBatch : Guid.NewGuid(), MaterialId = material.Id,
                BatchNumber = "LOT", UoMId = UnitId, TotalQuantity = 100, Status = BatchStatus.Available, ExpiryDate = DateTime.UtcNow.AddYears(1) };
            db.Warehouses.Add(warehouse); db.WarehouseLocations.Add(location); db.WarehouseLocationRacks.Add(rack); db.WarehouseLocationShelves.Add(shelf);
            db.MaterialBatches.Add(physical);
            db.ShelfMaterialBatches.Add(new ShelfMaterialBatch { MaterialBatchId = physical.Id, WarehouseLocationShelfId = shelf.Id, UoMId = UnitId, Quantity = 100 });
            db.MaterialBatchReservedQuantities.Add(new MaterialBatchReservedQuantity { MaterialBatchId = physical.Id, WarehouseLocationShelfId = shelf.Id,
                ProductionScheduleProductId = BatchId, WarehouseId = floor.Id, UoMId = UnitId, Quantity = material.Kind == MaterialKind.Raw ? 10 : 5 });
        }
        var approval = new Approval { Id = Guid.NewGuid(), ItemType = "StockRequisition", ApprovalStages = [] };
        db.Approvals.Add(approval);
        db.ApprovalStages.Add(new ApprovalStage { Id = Guid.NewGuid(), ApprovalId = approval.Id, UserId = Actor, Required = true, Order = 1 });
        db.Requisitions.Add(new Requisition { Id = RequisitionId, Code = "RM/N/26/001", DepartmentId = DepartmentId,
            RequestedById = Actor, ProductionScheduleProductId = BatchId, RequisitionType = RequisitionType.Stock, Status = RequestStatus.Pending, Approved = true,
            Items = [new RequisitionItem { MaterialId = MaterialId, UoMId = UnitId, Quantity = 10, Status = RequestStatus.Pending }],
            Approvals = [new RequisitionApproval { Id = Guid.NewGuid(), ApprovalId = approval.Id, UserId = Actor, Required = true, Order = 1,
                Status = ApprovalStatus.Approved, ApprovedById = Actor, ApprovalTime = DateTime.UtcNow }] });
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync("SET session_replication_role = DEFAULT");
    }

    private static async Task<ProductionMaterialRepairPreview> Preview(ApplicationDbContext db, MaterialKind kind = MaterialKind.Raw)
    {
        var result = await ProductionMaterialRepairs.Preview(db, ActivityId, Actor, kind);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        return result.Value;
    }
    private static ApplyProductionMaterialRepair Request(ProductionMaterialRepairPreview preview) => new()
    { RequestId = Guid.NewGuid(), PreviewHash = preview.PreviewHash, Reason = "Correct saved product material configuration" };

    [MaterialRepairFact]
    public async Task Concurrent_BMR_saves_cannot_claim_the_same_normalized_number()
    {
        await Seed();
        var first = Guid.NewGuid(); var second = Guid.NewGuid();
        await using (var seed = Context())
        {
            await seed.Database.OpenConnectionAsync();
            await seed.Database.ExecuteSqlRawAsync("SET session_replication_role = replica");
            seed.BatchManufacturingRecords.AddRange(new BatchManufacturingRecord { Id = first, ProductionScheduleProductId = BatchId },
                new BatchManufacturingRecord { Id = second, ProductionScheduleProductId = BatchId });
            await seed.SaveChangesAsync();
            await seed.Database.ExecuteSqlRawAsync("SET session_replication_role = DEFAULT");
        }
        async Task<Result> Assign(Guid id, string number)
        {
            await using var db = Context();
            return await ProductionMaterialTransaction.Run(db, async () =>
            {
                var check = await BmrBatchNumberRules.Validate(db, number, id);
                if (check.IsFailure) return check;
                var record = await db.BatchManufacturingRecords.IgnoreQueryFilters().IgnoreAutoIncludes().SingleAsync(record => record.Id == id);
                record.BatchNumber = number.Trim();
                await db.SaveChangesAsync();
                return Result.Success();
            });
        }
        var results = await Task.WhenAll(Assign(first, "Unique-123"), Assign(second, " unique-123 "));
        Assert.Single(results, result => result.IsSuccess);
        Assert.Equal("Bmr.DuplicateBatchNumber", Assert.Single(results, result => result.IsFailure).Error.Code);
        await using var verify = Context();
        Assert.Equal(1, await verify.BatchManufacturingRecords.IgnoreQueryFilters().CountAsync(record => record.BatchNumber != null));
    }

    [MaterialRepairFact]
    public async Task A_piece_linked_raw_material_requires_correct_BOM_and_repair_before_requisition()
    {
        await Seed();
        var pieceId = Guid.NewGuid();
        await using var db = Context();
        db.UnitOfMeasures.Add(new UnitOfMeasure { Id = pieceId, Name = "Piece", Symbol = "piece", Category = UnitOfMeasureCategory.Countable });
        (await db.MaterialDepartments.SingleAsync(link => link.MaterialId == MaterialId)).UoMId = pieceId;
        (await db.MaterialBatches.SingleAsync(batch => batch.Id == RawBatch)).UoMId = pieceId;
        (await db.ShelfMaterialBatches.SingleAsync(row => row.MaterialBatchId == RawBatch)).UoMId = pieceId;
        (await db.MaterialBatchReservedQuantities.SingleAsync(row => row.MaterialBatchId == RawBatch)).UoMId = pieceId;
        (await db.RequisitionItems.SingleAsync(item => item.RequisitionId == RequisitionId)).UoMId = pieceId;
        await db.SaveChangesAsync();
        var corrected = new List<CreateRequisitionItemRequest> { new() { MaterialId = MaterialId, UomId = pieceId, Quantity = 20 } };
        var wrongBom = await ProductionMaterialRequisitionRules.Validate(db, BatchId, corrected);
        Assert.Equal("Requisition.BomRepairRequired", wrongBom.Error.Code);

        // The product is corrected first, without rewriting the batch's reservations or requisition.
        var services = new ServiceCollection();
        services.AddLogging(); services.AddHttpContextAccessor(); services.AddSingleton(db);
        services.AddAutoMapper(configuration => { }, typeof(APP.Mapper.OryxMapper));
        var mapper = services.BuildServiceProvider().GetRequiredService<IMapper>();
        var productId = (await db.ProductionScheduleProducts.SingleAsync(batch => batch.Id == BatchId)).ProductId;
        var roleId = await db.UserRoles.Where(link => link.UserId == Actor).Select(link => link.RoleId).SingleAsync();
        db.RoleClaims.Add(new() { Id = 710, RoleId = roleId, ClaimType = AppConstants.Permission, ClaimValue = PermissionKeys.CanEditProductionProductBom });
        db.PermissionTypes.Add(new() { Id = Guid.NewGuid(), RoleClaimId = 710, Key = PermissionKeys.CanEditProductionProductBom, Type = "Access" });
        await db.SaveChangesAsync();
        var saved = await new BoMRepository(db, mapper).CreateBillOfMaterial(new()
        { ProductId = productId, Items = [new() { MaterialId = MaterialId, BaseUoMId = pieceId, BaseQuantity = 1, PrescribedQuantity = 20, Order = 1 }] }, Actor);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Description : null);
        var staleBatch = await ProductionMaterialRequisitionRules.Validate(db, BatchId, corrected);
        Assert.Equal("Requisition.BomRepairRequired", staleBatch.Error.Code);
        Assert.Equal(10, (await db.RequisitionItems.SingleAsync(item => item.RequisitionId == RequisitionId)).Quantity);

        var preview = await Preview(db);
        Assert.Empty(preview.Blockers);
        Assert.Equal("piece", Assert.Single(preview.Lines).Unit);
        var applied = await ProductionMaterialRepairs.Apply(db, Approvals(db), ActivityId, Actor, MaterialKind.Raw, Request(preview));
        Assert.True(applied.IsSuccess, applied.IsFailure ? applied.Error.Description : null);
        Assert.True(applied.Value.ApprovalRequired);
        var after = await ProductionMaterialRequisitionRules.Validate(db, BatchId, corrected);
        Assert.True(after.IsSuccess, after.IsFailure ? after.Error.Description : null);
        var requisition = await db.Requisitions.Include(item => item.Items).SingleAsync(item => item.Id == RequisitionId);
        Assert.False(requisition.Approved);
        Assert.Equal(pieceId, Assert.Single(requisition.Items).UoMId);
        Assert.Equal(20, Assert.Single(requisition.Items).Quantity);
        Assert.Equal(pieceId, (await db.MaterialBatchReservedQuantities.SingleAsync(row => row.MaterialBatchId == RawBatch && row.ReleasedAt == null)).UoMId);
        Assert.Single(await db.ProductionMaterialRepairs.ToListAsync());
        Assert.Equal(100, (await db.ShelfMaterialBatches.SingleAsync(row => row.MaterialBatchId == RawBatch)).Quantity);
        var staleClient = await ProductionMaterialRequisitionRules.Validate(db, BatchId,
            [new() { MaterialId = MaterialId, UomId = UnitId, Quantity = 20 }]);
        Assert.Equal("Requisition.BomRepairRequired", staleClient.Error.Code);
    }

    [MaterialRepairFact]
    public async Task Preview_is_read_only_and_apply_reconciles_stock_document_and_approval_atomically()
    {
        await Seed();
        ApplyProductionMaterialRepair request;
        await using (var db = Context())
        {
            var preview = await Preview(db);
            Assert.Empty(preview.Blockers);
            Assert.Equal(20, Assert.Single(preview.Lines).After);
            Assert.Empty(await db.ProductionMaterialRepairs.ToListAsync());
            Assert.Equal(10, await db.MaterialBatchReservedQuantities.Where(item => item.MaterialBatchId == RawBatch).Select(item => item.Quantity).SingleAsync());
            request = Request(preview) with { Reason = new string('R', 2000) };
            var result = await ProductionMaterialRepairs.Apply(db, Approvals(db), ActivityId, Actor, MaterialKind.Raw, request);
            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        }
        await using var check = Context();
        Assert.Equal(20, await check.MaterialBatchReservedQuantities.Where(item => item.MaterialBatchId == RawBatch).Select(item => item.Quantity).SingleAsync());
        Assert.Equal(100, await check.ShelfMaterialBatches.Where(item => item.MaterialBatchId == RawBatch).Select(item => item.Quantity).SingleAsync());
        var document = await check.Requisitions.Include(item => item.Items).Include(item => item.Approvals).SingleAsync();
        Assert.False(document.Approved); Assert.Equal(1, document.ContentRevision);
        Assert.Equal(20, Assert.Single(document.Items).Quantity);
        Assert.Equal(ApprovalStatus.Pending, Assert.Single(document.Approvals).Status);
        var history = await check.RequisitionApprovals.IgnoreQueryFilters().ToListAsync();
        Assert.Equal(2, history.Count); Assert.Contains(history, item => item.ContentRevision == 0 && item.Status == ApprovalStatus.Approved);
        Assert.Single(await check.ProductionMaterialRepairs.ToListAsync());
        Assert.Single(await check.ProductionActivityLogs.ToListAsync());
        Assert.Equal(2000, (await check.ProductionMaterialRepairs.SingleAsync()).Reason.Length);
        Assert.True((await check.ProductionActivityLogs.SingleAsync()).Message.Length <= 1000);
        Assert.Empty(await check.BinCardInformation.ToListAsync());
        var again = await ProductionMaterialRepairs.Apply(check, Approvals(check), ActivityId, Actor, MaterialKind.Raw, request);
        Assert.True(again.IsSuccess);
        Assert.Single(await check.ProductionMaterialRepairs.ToListAsync());
        var staleApproval = await Approvals(check).ApproveItem("StockRequisition", RequisitionId, Actor, [], contentRevision: 0);
        Assert.Equal("Approval.StaleRevision", staleApproval.Error.Code);
        await using var fresh = Context();
        var unchanged = await Preview(fresh);
        Assert.False(unchanged.HasChanges);
        var noOp = await ProductionMaterialRepairs.Apply(fresh, Approvals(fresh), ActivityId, Actor, MaterialKind.Raw, Request(unchanged));
        Assert.True(noOp.IsSuccess); Assert.False(noOp.Value.Changed);
        Assert.Single(await fresh.ProductionMaterialRepairs.ToListAsync());
    }

    [MaterialRepairFact]
    public async Task Product_edit_after_preview_is_refused_without_changing_operational_data()
    {
        await Seed();
        ProductionMaterialRepairPreview preview;
        await using (var read = Context()) preview = await Preview(read);
        await using (var edit = Context()) { var line = await edit.BillOfMaterialItems.SingleAsync(); line.PrescribedQuantity = 25; await edit.SaveChangesAsync(); }
        await using var apply = Context();
        var result = await ProductionMaterialRepairs.Apply(apply, Approvals(apply), ActivityId, Actor, MaterialKind.Raw, Request(preview));
        Assert.Equal("Repair.StalePreview", result.Error.Code);
        Assert.Empty(await apply.ProductionMaterialRepairs.ToListAsync());
    }

    [MaterialRepairFact]
    public async Task Shortage_excludes_other_batches_reservations_and_rolls_back_all_changes()
    {
        await Seed();
        await using (var seed = Context())
        {
            var row = await seed.MaterialBatchReservedQuantities.SingleAsync(item => item.MaterialBatchId == RawBatch);
            await seed.Database.OpenConnectionAsync(); await seed.Database.ExecuteSqlRawAsync("SET session_replication_role = replica");
            var otherBatch = Guid.NewGuid();
            var currentBatch = await seed.ProductionScheduleProducts.IgnoreAutoIncludes().SingleAsync(batch => batch.Id == BatchId);
            // The allocator includes the holder's batch to identify the reservation. Seed real ownership,
            // rather than an orphan FK hidden by that required navigation's inner join.
            seed.ProductionScheduleProducts.Add(new ProductionScheduleProduct { Id = otherBatch, ProductId = currentBatch.ProductId,
                ProductionScheduleId = currentBatch.ProductionScheduleId, ProductPackingId = currentBatch.ProductPackingId,
                BatchNumber = "OTHER-RESERVED", BatchSize = BatchSize.Full, Quantity = 100 });
            seed.MaterialBatchReservedQuantities.Add(new MaterialBatchReservedQuantity { MaterialBatchId = RawBatch, ProductionScheduleProductId = otherBatch,
                WarehouseId = row.WarehouseId, WarehouseLocationShelfId = row.WarehouseLocationShelfId, UoMId = UnitId, Quantity = 90 });
            // Receiving a purchase requisition is not a warehouse issue of this batch's hold.
            seed.Requisitions.Add(new Requisition { Code = "PURCHASE-TEST", DepartmentId = DepartmentId, RequestedById = Actor,
                ProductionScheduleProductId = otherBatch, RequisitionType = RequisitionType.Purchase, Status = RequestStatus.Completed,
                Items = [new RequisitionItem { MaterialId = MaterialId, UoMId = UnitId, Quantity = 90, Status = RequestStatus.Completed }] });
            await seed.SaveChangesAsync(); await seed.Database.ExecuteSqlRawAsync("SET session_replication_role = DEFAULT");
        }
        await using var db = Context(); var preview = await Preview(db);
        Assert.Equal(10, Assert.Single(preview.Lines).Shortage);
        var result = await ProductionMaterialRepairs.Apply(db, Approvals(db), ActivityId, Actor, MaterialKind.Raw, Request(preview));
        Assert.Equal("Repair.Blocked", result.Error.Code);
        Assert.Empty(await db.ProductionMaterialConfigurations.ToListAsync());
    }

    [MaterialRepairFact]
    public async Task Issued_and_consumed_material_is_refused_even_with_a_pending_document_header()
    {
        await Seed();
        await using (var edit = Context())
        {
            var item = await edit.RequisitionItems.SingleAsync(); item.Status = RequestStatus.Completed;
            await edit.SaveChangesAsync();
        }
        await using (var db = Context()) Assert.Contains((await Preview(db)).Blockers, text => text.Contains("already been issued"));
        await using (var edit = Context())
        {
            var row = await edit.MaterialBatchReservedQuantities.SingleAsync(item => item.MaterialBatchId == RawBatch);
            edit.MaterialBatchReservedQuantities.Remove(row); await edit.SaveChangesAsync();
        }
        await using var consumed = Context();
        Assert.Contains((await Preview(consumed)).Blockers, text => text.Contains("consumed or returned"));
    }

    [MaterialRepairFact]
    public async Task Released_allocations_are_not_consumed_and_applied_requirements_survive_later_master_edits()
    {
        await Seed();
        await using (var edit = Context())
        {
            var line = await edit.BillOfMaterialItems.SingleAsync(); line.PrescribedQuantity = 5; await edit.SaveChangesAsync();
        }
        await using (var db = Context())
        {
            var result = await ProductionMaterialRepairs.Apply(db, Approvals(db), ActivityId, Actor, MaterialKind.Raw, Request(await Preview(db)));
            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        }
        await using (var edit = Context()) { var line = await edit.BillOfMaterialItems.SingleAsync(); line.PrescribedQuantity = 99; await edit.SaveChangesAsync(); }
        await using var check = Context();
        var configuration = await check.ProductionMaterialConfigurations.SingleAsync();
        Assert.Equal(5, Assert.Single(ProductionMaterialSources.Requirements(configuration.RequirementsJson)).Quantity);
        Assert.Empty(await check.MaterialBatchReservedQuantities.IgnoreQueryFilters().Where(item => item.DeletedAt != null && item.ReleasedAt == null).ToListAsync());
        Assert.Equal(5, await check.MaterialBatchReservedQuantities.Where(item => item.MaterialBatchId == RawBatch).Select(item => item.Quantity).SingleAsync());
    }

    [MaterialRepairFact]
    public async Task Packaging_repair_is_independent_of_issued_raw_material_and_counts_allowance_once()
    {
        await Seed();
        await using (var edit = Context()) { var req = await edit.Requisitions.SingleAsync(); req.Status = RequestStatus.Completed; await edit.SaveChangesAsync(); }
        await using var db = Context(); var preview = await Preview(db, MaterialKind.Package);
        Assert.Empty(preview.Blockers); Assert.Equal(32, Assert.Single(preview.Lines).After);
        var result = await ProductionMaterialRepairs.Apply(db, Approvals(db), ActivityId, Actor, MaterialKind.Package, Request(preview));
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        Assert.Equal(10, await db.MaterialBatchReservedQuantities.Where(item => item.MaterialBatchId == RawBatch).Select(item => item.Quantity).SingleAsync());
    }

    [MaterialRepairFact]
    public async Task A_revoked_grant_between_preview_and_apply_denies_the_write()
    {
        await Seed(); ProductionMaterialRepairPreview preview;
        await using (var read = Context()) preview = await Preview(read);
        await using (var revoke = Context()) { revoke.PermissionTypes.RemoveRange(await revoke.PermissionTypes.ToListAsync()); await revoke.SaveChangesAsync(); }
        await using var db = Context();
        var result = await ProductionMaterialRepairs.Apply(db, Approvals(db), ActivityId, Actor, MaterialKind.Raw, Request(preview));
        Assert.Equal("Repair.Permission", result.Error.Code); Assert.Empty(await db.ProductionMaterialRepairs.ToListAsync());
    }

    [MaterialRepairFact]
    public async Task Removing_a_material_releases_its_allocation_without_recording_consumption()
    {
        await Seed();
        var replacementId = Guid.NewGuid();
        await using (var edit = Context())
        {
            var line = await edit.BillOfMaterialItems.SingleAsync(); line.MaterialId = replacementId;
            var shelf = await edit.ShelfMaterialBatches.SingleAsync(item => item.MaterialBatchId == RawBatch);
            var replacement = new Material { Id = replacementId, Name = "Correct replacement", Code = "RM-NEW", Kind = MaterialKind.Raw };
            edit.Materials.Add(replacement);
            edit.MaterialDepartments.Add(new MaterialDepartment { MaterialId = replacementId, DepartmentId = DepartmentId, UoMId = UnitId });
            var physical = new MaterialBatch { Id = Guid.NewGuid(), MaterialId = replacementId, UoMId = UnitId, Status = BatchStatus.Available,
                TotalQuantity = 100, BatchNumber = "NEW", ExpiryDate = DateTime.UtcNow.AddYears(1) };
            edit.MaterialBatches.Add(physical);
            edit.ShelfMaterialBatches.Add(new ShelfMaterialBatch { MaterialBatchId = physical.Id, WarehouseLocationShelfId = shelf.WarehouseLocationShelfId, UoMId = UnitId, Quantity = 100 });
            await edit.SaveChangesAsync();
        }
        await using (var db = Context())
        {
            var preview = await Preview(db); Assert.Empty(preview.Blockers);
            var result = await ProductionMaterialRepairs.Apply(db, Approvals(db), ActivityId, Actor, MaterialKind.Raw, Request(preview));
            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        }
        await using var check = Context();
        var released = await check.MaterialBatchReservedQuantities.IgnoreQueryFilters().SingleAsync(item => item.MaterialBatchId == RawBatch);
        Assert.NotNull(released.ReleasedAt); Assert.Null(released.DeletedAt);
        Assert.Empty(await check.MaterialBatchReservedQuantities.Where(item => item.MaterialBatchId == RawBatch).ToListAsync());
        Assert.Empty(await check.MaterialBatchEvents.Where(item => item.Type == EventType.Consumed).ToListAsync());
        Assert.Equal(replacementId, (await check.RequisitionItems.SingleAsync()).MaterialId);
        Assert.NotNull((await check.RequisitionItems.IgnoreQueryFilters().SingleAsync(item => item.MaterialId == MaterialId)).RetiredByRepairId);
        var materialRepository = new MaterialRepository(check, null!);
        var currentReservations = await materialRepository.GetReservedQuantitiesForMaterial(MaterialId, DepartmentId);
        Assert.True(currentReservations.IsSuccess); Assert.Empty(currentReservations.Value);
        var reports = new ReportRepository(check, null!, materialRepository, NullLogger<ReportRepository>.Instance);
        var trace = await reports.GetBatchTraceability(RawBatch, new ReportFilter(), DepartmentId);
        Assert.True(trace.IsSuccess);
        Assert.Contains(trace.Value, item => item.EventType == "Reservation released" && item.Quantity == 10);
        Assert.DoesNotContain(trace.Value, item => item.EventType == "Consumed");
        Assert.Empty((await Preview(check)).Blockers);
    }

    [MaterialRepairFact]
    public async Task Half_batch_packaging_keeps_the_full_allowance_and_ignores_other_packing_styles()
    {
        await Seed();
        await using (var edit = Context())
        {
            var batch = await edit.ProductionScheduleProducts.SingleAsync(); batch.BatchSize = BatchSize.Half;
            var current = await edit.ProductPackages.SingleAsync();
            var other = new ProductPacking { Id = Guid.NewGuid(), ProductId = batch.ProductId, Name = "Other style" };
            edit.ProductPackings.Add(other);
            edit.ProductPackages.Add(new ProductPackage { ProductId = batch.ProductId, ProductPackingId = other.Id, MaterialId = current.MaterialId, PrescribedQuantity = 9999 });
            await edit.SaveChangesAsync();
        }
        await using var db = Context();
        var preview = await Preview(db, MaterialKind.Package);
        Assert.Empty(preview.Blockers); Assert.Equal(17, Assert.Single(preview.Lines).After);
    }

    [MaterialRepairFact]
    public async Task A_valid_requisition_substitute_is_preserved_when_its_reservation_is_missing()
    {
        await Seed();
        var substituteId = Guid.NewGuid();
        await using (var edit = Context())
        {
            var line = await edit.BillOfMaterialItems.SingleAsync(); line.IsSubstitutable = true;
            var shelf = await edit.ShelfMaterialBatches.SingleAsync(item => item.MaterialBatchId == RawBatch);
            edit.Materials.Add(new Material { Id = substituteId, Kind = MaterialKind.Raw, Name = "Selected substitute", Code = "RM-SUB" });
            edit.MaterialDepartments.Add(new MaterialDepartment { MaterialId = substituteId, DepartmentId = DepartmentId, UoMId = UnitId });
            // The substitute's own quantity: 16 mg replaces the main material's 20 mg.
            edit.BillOfMaterialItemSubstitutes.Add(new BillOfMaterialItemSubstitute { BillOfMaterialItemId = line.Id, SubstituteMaterialId = substituteId,
                BaseUoMId = UnitId, BaseQuantity = 0.8m, PrescribedQuantity = 16 });
            var physical = new MaterialBatch { Id = Guid.NewGuid(), MaterialId = substituteId, UoMId = UnitId, BatchNumber = "SUB-LOT",
                Status = BatchStatus.Available, TotalQuantity = 100, ExpiryDate = DateTime.UtcNow.AddYears(1) };
            edit.MaterialBatches.Add(physical);
            edit.ShelfMaterialBatches.Add(new ShelfMaterialBatch { MaterialBatchId = physical.Id, WarehouseLocationShelfId = shelf.WarehouseLocationShelfId, UoMId = UnitId, Quantity = 100 });
            (await edit.RequisitionItems.SingleAsync()).MaterialId = substituteId;
            await edit.SaveChangesAsync();
            // Model the legacy missing-allocation defect, without creating consumed history.
            await edit.MaterialBatchReservedQuantities.Where(item => item.MaterialBatchId == RawBatch).ExecuteDeleteAsync();
        }
        await using var db = Context(); var preview = await Preview(db);
        Assert.Empty(preview.Blockers); Assert.Equal(substituteId, Assert.Single(preview.Lines).MaterialId);
        var result = await ProductionMaterialRepairs.Apply(db, Approvals(db), ActivityId, Actor, MaterialKind.Raw, Request(preview));
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        var configuration = await db.ProductionMaterialConfigurations.SingleAsync();
        var requirement = Assert.Single(ProductionMaterialSources.Requirements(configuration.RequirementsJson));
        Assert.Equal(MaterialId, requirement.SourceMaterialId); Assert.Equal(substituteId, requirement.MaterialId);
        Assert.Equal(16, requirement.Quantity);
    }

    [MaterialRepairFact]
    public async Task Repair_reconciles_both_old_main_lines_to_the_corrected_BOM_and_prefers_main_stock()
        => await RepairFormerDuplicateLines(mainStock: 100, expectedMain: true);

    [MaterialRepairFact]
    public async Task Repair_uses_a_substitutes_own_quantity_when_main_stock_cannot_cover_the_corrected_BOM()
        => await RepairFormerDuplicateLines(mainStock: 10, expectedMain: false);

    [MaterialRepairFact]
    public async Task Repair_keeps_an_explicit_main_choice_and_blocks_when_it_is_short()
        => await RepairFormerDuplicateLines(mainStock: 10, expectedMain: true, pinMain: true);

    private static async Task RepairFormerDuplicateLines(decimal mainStock, bool expectedMain, bool pinMain = false)
    {
        await Seed();
        var substituteId = Guid.NewGuid(); var substituteBatchId = Guid.NewGuid();
        await using (var edit = Context())
        {
            var line = await edit.BillOfMaterialItems.SingleAsync();
            edit.Materials.Add(new Material { Id = substituteId, Kind = MaterialKind.Raw, Name = "Old separate citric line", Code = "RMC023" });
            edit.MaterialDepartments.Add(new MaterialDepartment { MaterialId = substituteId, DepartmentId = DepartmentId, UoMId = UnitId });
            edit.BillOfMaterialItemSubstitutes.Add(new BillOfMaterialItemSubstitute { BillOfMaterialItemId = line.Id,
                SubstituteMaterialId = substituteId, BaseUoMId = UnitId, BaseQuantity = 0.8m, PrescribedQuantity = 16 });
            var held = await edit.MaterialBatchReservedQuantities.SingleAsync(item => item.MaterialBatchId == RawBatch);
            var physical = new MaterialBatch { Id = substituteBatchId, MaterialId = substituteId, UoMId = UnitId, BatchNumber = "CITRIC-SUB",
                Status = BatchStatus.Available, ExpiryDate = DateTime.UtcNow.Date.AddMonths(12), TotalQuantity = 16 };
            edit.MaterialBatches.Add(physical);
            edit.ShelfMaterialBatches.Add(new ShelfMaterialBatch { MaterialBatchId = physical.Id, WarehouseLocationShelfId = held.WarehouseLocationShelfId!.Value, UoMId = UnitId, Quantity = 16 });
            edit.MaterialBatchReservedQuantities.Add(new MaterialBatchReservedQuantity { ProductionScheduleProductId = BatchId, MaterialBatchId = physical.Id,
                WarehouseLocationShelfId = held.WarehouseLocationShelfId, WarehouseId = held.WarehouseId, UoMId = UnitId, Quantity = 10 });
            edit.RequisitionItems.Add(new RequisitionItem { RequisitionId = RequisitionId, MaterialId = substituteId, UoMId = UnitId, Quantity = 10 });
            (await edit.ShelfMaterialBatches.SingleAsync(item => item.MaterialBatchId == RawBatch)).Quantity = mainStock;
            if (pinMain)
                edit.StockRequisitionMaterialChoices.Add(new StockRequisitionMaterialChoice { Id = Guid.NewGuid(), RequisitionId = RequisitionId,
                    RequisitionItemId = (await edit.RequisitionItems.SingleAsync()).Id, ProductionScheduleProductId = BatchId, SourceMaterialId = MaterialId,
                    FromMaterialId = substituteId, ToMaterialId = MaterialId, FromUnitId = UnitId, ToUnitId = UnitId, ChosenById = Actor, ChosenAt = DateTime.UtcNow,
                    FromQuantity = 10, ToQuantity = 20, Reason = "Use the main material" });
            await edit.SaveChangesAsync();
        }
        await using var db = Context(); var preview = await Preview(db);
        if (pinMain)
        {
            Assert.NotEmpty(preview.Blockers);
            Assert.Equal(20, preview.Lines.Single(line => line.MaterialId == MaterialId).After);
            Assert.Equal(0, preview.Lines.Single(line => line.MaterialId == substituteId).After);
            var refused = await ProductionMaterialRepairs.Apply(db, Approvals(db), ActivityId, Actor, MaterialKind.Raw, Request(preview));
            Assert.True(refused.IsFailure);
            return;
        }
        Assert.Empty(preview.Blockers);
        Assert.Contains(preview.Lines, item => item.Name.Contains("RMC023"));
        var selected = expectedMain ? MaterialId : substituteId;
        var expectedQuantity = expectedMain ? 20m : 16m;
        Assert.Equal(expectedQuantity, preview.Lines.Single(line => line.MaterialId == selected).After);
        Assert.Equal(0, preview.Lines.Single(line => line.MaterialId != selected).After);
        var applied = await ProductionMaterialRepairs.Apply(db, Approvals(db), ActivityId, Actor, MaterialKind.Raw, Request(preview));
        Assert.True(applied.IsSuccess, applied.Error.Description);
        Assert.True(applied.Value.ApprovalRequired);
        var req = await db.Requisitions.Include(request => request.Items).SingleAsync(request => request.Id == RequisitionId);
        var activeLine = Assert.Single(req.Items.Where(item => item.DeletedAt == null));
        Assert.Equal(selected, activeLine.MaterialId); Assert.Equal(expectedQuantity, activeLine.Quantity);
        var reservations = await db.MaterialBatchReservedQuantities.Include(row => row.MaterialBatch)
            .Where(row => row.ProductionScheduleProductId == BatchId && row.MaterialBatch.Material.Kind == MaterialKind.Raw && row.ReleasedAt == null && row.DeletedAt == null).ToListAsync();
        Assert.Equal(expectedQuantity, reservations.Sum(row => row.Quantity));
        Assert.All(reservations, row => Assert.Equal(selected, row.MaterialBatch.MaterialId));
    }

    [MaterialRepairFact]
    public async Task Rejected_substitute_requisitions_do_not_block_repair_or_get_rewritten()
    {
        await Seed();
        var substituteId = Guid.NewGuid();
        var rejectedIds = new[] { Guid.NewGuid(), Guid.NewGuid() };
        await using (var edit = Context())
        {
            var line = await edit.BillOfMaterialItems.SingleAsync();
            var approval = await edit.Approvals.SingleAsync();
            edit.Materials.Add(new Material { Id = substituteId, Kind = MaterialKind.Raw, Name = "Rejected substitute", Code = "RM-OLD" });
            edit.MaterialDepartments.Add(new MaterialDepartment { MaterialId = substituteId, DepartmentId = DepartmentId, UoMId = UnitId });
            edit.BillOfMaterialItemSubstitutes.Add(new BillOfMaterialItemSubstitute { BillOfMaterialItemId = line.Id,
                SubstituteMaterialId = substituteId, BaseUoMId = UnitId, BaseQuantity = 0.8m, PrescribedQuantity = 16 });
            for (var index = 0; index < rejectedIds.Length; index++)
                edit.Requisitions.Add(new Requisition { Id = rejectedIds[index], Code = $"RM-REJECTED-{index}",
                    DepartmentId = DepartmentId, RequestedById = Actor, ProductionScheduleProductId = BatchId,
                    RequisitionType = RequisitionType.Stock, Status = index == 0 ? RequestStatus.Rejected : RequestStatus.Pending,
                    Items = [new RequisitionItem { MaterialId = substituteId, UoMId = UnitId, Quantity = 16 }],
                    Approvals = [new RequisitionApproval { ApprovalId = approval.Id, UserId = Actor, Required = true,
                        Order = 1, ContentRevision = 0, Status = ApprovalStatus.Rejected, ApprovedById = Actor }] });
            await edit.SaveChangesAsync();
        }
        await using (var db = Context())
        {
            var preview = await Preview(db);
            Assert.Empty(preview.Blockers);
            Assert.Equal(MaterialId, Assert.Single(preview.Lines).MaterialId);
            Assert.True(preview.ApprovalRequired);
            var result = await ProductionMaterialRepairs.Apply(db, Approvals(db), ActivityId, Actor, MaterialKind.Raw, Request(preview));
            Assert.True(result.IsSuccess, result.Error.Description);
        }
        await using var check = Context();
        var current = await check.Requisitions.Include(item => item.Items).SingleAsync(item => item.Id == RequisitionId);
        Assert.Equal(1, current.ContentRevision);
        Assert.False(current.Approved);
        Assert.Equal(20m, Assert.Single(current.Items).Quantity);
        var rejected = await check.Requisitions.Include(item => item.Items).Include(item => item.Approvals)
            .Where(item => rejectedIds.Contains(item.Id)).ToListAsync();
        Assert.Equal(2, rejected.Count);
        Assert.All(rejected, item =>
        {
            Assert.Equal(0, item.ContentRevision);
            Assert.Equal(16m, Assert.Single(item.Items).Quantity);
            Assert.Equal(ApprovalStatus.Rejected, Assert.Single(item.Approvals).Status);
        });
        Assert.Equal(RequestStatus.Rejected, rejected.Single(item => item.Id == rejectedIds[0]).Status);
        Assert.Equal(RequestStatus.Pending, rejected.Single(item => item.Id == rejectedIds[1]).Status);
        Assert.Equal(100m, await check.ShelfMaterialBatches.Where(item => item.MaterialBatchId == RawBatch).SumAsync(item => item.Quantity));
        Assert.Empty(await check.StockRequisitionIssues.ToListAsync());
    }

    [MaterialRepairFact]
    public async Task The_store_moves_the_reservation_and_requisition_line_to_a_substitute_at_its_own_quantity()
    {
        await Seed();
        var substituteId = Guid.NewGuid();
        await using (var edit = Context())
        {
            var line = await edit.BillOfMaterialItems.SingleAsync(); line.IsSubstitutable = true;
            var shelf = await edit.ShelfMaterialBatches.SingleAsync(item => item.MaterialBatchId == RawBatch);
            edit.Materials.Add(new Material { Id = substituteId, Kind = MaterialKind.Raw, Name = "Dry substitute", Code = "RM-DRY" });
            edit.MaterialDepartments.Add(new MaterialDepartment { MaterialId = substituteId, DepartmentId = DepartmentId, UoMId = UnitId });
            edit.BillOfMaterialItemSubstitutes.Add(new BillOfMaterialItemSubstitute { BillOfMaterialItemId = line.Id, SubstituteMaterialId = substituteId,
                BaseUoMId = UnitId, BaseQuantity = 0.8m, PrescribedQuantity = 16 });
            var physical = new MaterialBatch { Id = Guid.NewGuid(), MaterialId = substituteId, UoMId = UnitId, BatchNumber = "DRY-LOT",
                Status = BatchStatus.Available, TotalQuantity = 100, ExpiryDate = DateTime.UtcNow.AddMonths(3) };
            edit.MaterialBatches.Add(physical);
            edit.ShelfMaterialBatches.Add(new ShelfMaterialBatch { MaterialBatchId = physical.Id, WarehouseLocationShelfId = shelf.WarehouseLocationShelfId, UoMId = UnitId, Quantity = 100 });
            edit.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = 703, RoleId = (await edit.UserRoles.SingleAsync()).RoleId, ClaimType = AppConstants.Permission,
                ClaimValue = PermissionKeys.CanChooseRawMaterialRequisitionSubstitute });
            edit.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), Key = PermissionKeys.CanChooseRawMaterialRequisitionSubstitute, RoleClaimId = 703, Type = "assigned" });
            await edit.SaveChangesAsync();
        }
        await using (var repair = Context())
        {
            var preview = await Preview(repair);
            var applied = await ProductionMaterialRepairs.Apply(repair, Approvals(repair), ActivityId, Actor, MaterialKind.Raw, Request(preview));
            Assert.True(applied.IsSuccess, applied.IsFailure ? applied.Error.Description : null);
        }
        await using var db = Context();
        var service = new APP.Services.Production.StockRequisitionMaterialChoiceService(db, null!);
        var revision = (await db.ProductionMaterialConfigurations.AsNoTracking().SingleAsync(item => item.Kind == MaterialKind.Raw)).Revision;
        var requisition = await db.Requisitions.AsNoTracking().Where(item => item.ProductionScheduleProductId == BatchId && item.DeletedAt == null)
            .OrderByDescending(item => item.CreatedAt).Select(item => item.Id).FirstAsync();

        var chosen = await service.Choose(requisition, new() { SourceMaterialId = MaterialId, MaterialId = substituteId, Revision = revision,
            Reason = "The dry lot expires first" }, Actor);

        Assert.True(chosen.IsSuccess, chosen.IsFailure ? chosen.Error.Description : null);
        await using var check = Context();
        var holds = await check.MaterialBatchReservedQuantities.IgnoreAutoIncludes().Include(item => item.MaterialBatch)
            .Where(item => item.ProductionScheduleProductId == BatchId && item.ReleasedAt == null && item.MaterialBatch.Material.Kind == MaterialKind.Raw).ToListAsync();
        var hold = Assert.Single(holds);
        Assert.Equal((substituteId, 16m), (hold.MaterialBatch.MaterialId, hold.Quantity));
        var item = await check.RequisitionItems.SingleAsync(row => row.RequisitionId == requisition && row.DeletedAt == null && row.Material.Kind == MaterialKind.Raw);
        Assert.Equal((substituteId, 16m), (item.MaterialId, item.Quantity));
        Assert.Equal("The dry lot expires first", (await check.StockRequisitionMaterialChoices.SingleAsync()).Reason);
        // The configuration still matches the BOM, so no repair is reported afterwards.
        var configuration = await check.ProductionMaterialConfigurations.SingleAsync(row => row.Kind == MaterialKind.Raw);
        Assert.Equal((await ProductionMaterialSources.Load(check, BatchId, MaterialKind.Raw)).Value.SourceHash, configuration.SourceHash);
    }

    [MaterialRepairFact]
    public async Task Repair_is_denied_after_the_operator_moves_to_another_department()
    {
        await Seed();
        ProductionMaterialRepairPreview preview;
        await using (var read = Context()) preview = await Preview(read);
        await using (var edit = Context())
        {
            var other = new Department { Id = Guid.NewGuid(), Name = "Other production", Type = DepartmentType.Production };
            edit.Departments.Add(other);
            (await edit.Users.SingleAsync(item => item.Id == Actor)).DepartmentId = other.Id;
            await edit.SaveChangesAsync();
        }
        await using var db = Context();
        var result = await ProductionMaterialRepairs.Apply(db, Approvals(db), ActivityId, Actor, MaterialKind.Raw, Request(preview));
        Assert.Equal("Repair.Department", result.Error.Code);
        Assert.Empty(await db.ProductionMaterialRepairs.ToListAsync());
    }

    [MaterialRepairFact]
    public async Task Production_notifications_are_deferred_until_commit_and_discarded_on_rollback()
    {
        await Seed();
        await using var db = Context();
        var published = false;
        await using (var scope = await ProductionMaterialTransaction.Begin(db))
        {
            Assert.True(ProductionMaterialTransaction.DeferUntilCommit(db, () => { published = true; return Task.CompletedTask; }));
            Assert.False(published);
            await scope.CommitAsync();
            Assert.True(published);
        }
        published = false;
        await using (var rollback = await ProductionMaterialTransaction.Begin(db))
            Assert.True(ProductionMaterialTransaction.DeferUntilCommit(db, () => { published = true; return Task.CompletedTask; }));
        Assert.False(published);
    }

    [MaterialRepairFact]
    public async Task A_failed_audit_insert_rolls_back_allocations_configuration_and_reapproval()
    {
        await Seed();
        await using var db = Context(); var preview = await Preview(db);
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"ProductionMaterialRepairs\" ADD CONSTRAINT \"FailRepairAudit\" CHECK (false)");
        var result = await ProductionMaterialRepairs.Apply(db, Approvals(db), ActivityId, Actor, MaterialKind.Raw, Request(preview));
        Assert.True(result.IsFailure);
        await using var check = Context();
        Assert.Equal(10, await check.MaterialBatchReservedQuantities.Where(item => item.MaterialBatchId == RawBatch).Select(item => item.Quantity).SingleAsync());
        Assert.Empty(await check.ProductionMaterialConfigurations.ToListAsync());
        Assert.True((await check.Requisitions.SingleAsync()).Approved);
        Assert.Single(await check.RequisitionApprovals.IgnoreQueryFilters().ToListAsync());
    }

    [MaterialRepairFact]
    public async Task Open_purchase_work_blocks_repair_and_new_supply_requests_respect_the_adopted_quantity()
    {
        await Seed();
        var purchaseId = Guid.NewGuid();
        await using (var edit = Context())
        {
            edit.Requisitions.Add(new Requisition { Id = purchaseId, Code = "PR-OPEN", RequestedById = Actor, DepartmentId = DepartmentId,
                RequisitionType = RequisitionType.Purchase, ProductionScheduleProductId = BatchId, Status = RequestStatus.New,
                Items = [new RequisitionItem { MaterialId = MaterialId, UoMId = UnitId, Quantity = 20, Status = RequestStatus.Pending }] });
            await edit.SaveChangesAsync();
        }
        await using (var read = Context()) Assert.Contains((await Preview(read)).Blockers, item => item.Contains("purchase requisition"));
        await using (var close = Context())
        {
            var purchase = await close.Requisitions.Include(item => item.Items).SingleAsync(item => item.Id == purchaseId);
            purchase.Status = RequestStatus.Completed; foreach (var item in purchase.Items) item.Status = RequestStatus.Completed;
            await close.SaveChangesAsync();
        }
        await using var db = Context(); var preview = await Preview(db); Assert.Empty(preview.Blockers);
        var repaired = await ProductionMaterialRepairs.Apply(db, Approvals(db), ActivityId, Actor, MaterialKind.Raw, Request(preview));
        Assert.True(repaired.IsSuccess, repaired.IsFailure ? repaired.Error.Description : null);
        var stale = await ProductionMaterialRequisitionRules.ValidateProcurement(db, BatchId,
            [new CreateRequisitionItemRequest { MaterialId = MaterialId, UomId = UnitId, Quantity = 21 }]);
        Assert.Equal("Procurement.StaleConfiguration", stale.Error.Code);
        var current = await ProductionMaterialRequisitionRules.ValidateProcurement(db, BatchId,
            [new CreateRequisitionItemRequest { MaterialId = MaterialId, UomId = UnitId, Quantity = 20 }]);
        Assert.True(current.IsSuccess);
    }

    [MaterialRepairFact]
    public async Task Stock_swaps_take_at_most_the_current_allocation_and_cannot_retarget_issued_stock()
    {
        await Seed();
        await using (var apply = Context())
        {
            var result = await ProductionMaterialRepairs.Apply(apply, Approvals(apply), ActivityId, Actor, MaterialKind.Raw, Request(await Preview(apply)));
            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        }
        await using var db = Context();
        var first = await db.ShelfMaterialBatches.IgnoreQueryFilters().Include(item => item.WarehouseLocationShelf)
            .ThenInclude(item => item.WarehouseLocationRack).ThenInclude(item => item.WarehouseLocation)
            .SingleAsync(item => item.MaterialBatchId == RawBatch);
        var otherDepartment = new Department { Id = Guid.NewGuid(), Name = "Other production", Type = DepartmentType.Production };
        var warehouse = new Warehouse { Id = Guid.NewGuid(), DepartmentId = otherDepartment.Id, Type = WarehouseType.RawMaterialStorage, Name = "Replacement" };
        var location = new WarehouseLocation { Id = Guid.NewGuid(), WarehouseId = warehouse.Id, Name = "Location" };
        var rack = new WarehouseLocationRack { Id = Guid.NewGuid(), WarehouseLocationId = location.Id, Name = "Rack" };
        var shelf = new WarehouseLocationShelf { Id = Guid.NewGuid(), WarehouseLocationRackId = rack.Id, Name = "Shelf" };
        var physical = new MaterialBatch { Id = Guid.NewGuid(), MaterialId = MaterialId, UoMId = UnitId, BatchNumber = "REPLACEMENT",
            Status = BatchStatus.Available, TotalQuantity = 100, ExpiryDate = DateTime.UtcNow.AddYears(1) };
        var second = new ShelfMaterialBatch { Id = Guid.NewGuid(), MaterialBatchId = physical.Id, UoMId = UnitId, WarehouseLocationShelfId = shelf.Id, Quantity = 100 };
        db.Departments.Add(otherDepartment); db.Warehouses.Add(warehouse); db.WarehouseLocations.Add(location);
        db.WarehouseLocationRacks.Add(rack); db.WarehouseLocationShelves.Add(shelf); db.MaterialBatches.Add(physical); db.ShelfMaterialBatches.Add(second);
        await db.SaveChangesAsync();
        var swap = new CreateSwapRequest { StockRequisitionId = RequisitionId,
            FirstWarehouseId = first.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.WarehouseId, SecondWarehouseId = warehouse.Id,
            FirstSwapShelfMaterialBatches = [new CreateSwapShelfMaterialBatch { ShelfMaterialBatchId = first.Id, MaterialBatchId = RawBatch, UoMId = UnitId, Quantity = 10 }],
            SecondSwapShelfMaterialBatches = [new CreateSwapShelfMaterialBatch { ShelfMaterialBatchId = second.Id, MaterialBatchId = physical.Id, UoMId = UnitId, Quantity = 10 }] };
        // Part of the 20 held is allowed (approval splits the hold); more than is held is not.
        Assert.True((await ProductionMaterialSwapRules.Validate(db, swap)).IsSuccess);
        swap.FirstSwapShelfMaterialBatches[0].Quantity = 30; swap.SecondSwapShelfMaterialBatches[0].Quantity = 30;
        var stale = await ProductionMaterialSwapRules.Validate(db, swap);
        Assert.Equal("Swap.StaleAllocation", stale.Error.Code);
        swap.FirstSwapShelfMaterialBatches[0].Quantity = 20; swap.SecondSwapShelfMaterialBatches[0].Quantity = 20;
        var current = await ProductionMaterialSwapRules.Validate(db, swap); Assert.True(current.IsSuccess, current.IsFailure ? current.Error.Description : null);
        (await db.Requisitions.SingleAsync()).Status = RequestStatus.Completed; await db.SaveChangesAsync();
        var issued = await ProductionMaterialSwapRules.Validate(db, swap); Assert.Equal("Swap.Issued", issued.Error.Code);
        Assert.Equal(100, first.Quantity); Assert.Equal(100, second.Quantity);
        Assert.Empty(await db.MassMaterialBatchMovements.ToListAsync());
    }

    [MaterialRepairFact]
    public async Task A_started_batch_can_swap_its_reserved_lots_before_its_stock_is_requested()
    {
        await Seed();
        await using (var apply = Context())
        {
            var result = await ProductionMaterialRepairs.Apply(apply, Approvals(apply), ActivityId, Actor, MaterialKind.Raw, Request(await Preview(apply)));
            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        }
        await using var db = Context();
        var first = await db.ShelfMaterialBatches.IgnoreQueryFilters().Include(item => item.WarehouseLocationShelf)
            .ThenInclude(item => item.WarehouseLocationRack).ThenInclude(item => item.WarehouseLocation)
            .SingleAsync(item => item.MaterialBatchId == RawBatch);
        var otherDepartment = new Department { Id = Guid.NewGuid(), Name = "Other production", Type = DepartmentType.Production };
        var warehouse = new Warehouse { Id = Guid.NewGuid(), DepartmentId = otherDepartment.Id, Type = WarehouseType.RawMaterialStorage, Name = "Replacement" };
        var location = new WarehouseLocation { Id = Guid.NewGuid(), WarehouseId = warehouse.Id, Name = "Location" };
        var rack = new WarehouseLocationRack { Id = Guid.NewGuid(), WarehouseLocationId = location.Id, Name = "Rack" };
        var shelf = new WarehouseLocationShelf { Id = Guid.NewGuid(), WarehouseLocationRackId = rack.Id, Name = "Shelf" };
        var physical = new MaterialBatch { Id = Guid.NewGuid(), MaterialId = MaterialId, UoMId = UnitId, BatchNumber = "EARLIER",
            Status = BatchStatus.Available, TotalQuantity = 100, ExpiryDate = DateTime.UtcNow.AddMonths(3) };
        var second = new ShelfMaterialBatch { Id = Guid.NewGuid(), MaterialBatchId = physical.Id, UoMId = UnitId, WarehouseLocationShelfId = shelf.Id, Quantity = 100 };
        db.Departments.Add(otherDepartment); db.Warehouses.Add(warehouse); db.WarehouseLocations.Add(location);
        db.WarehouseLocationRacks.Add(rack); db.WarehouseLocationShelves.Add(shelf); db.MaterialBatches.Add(physical); db.ShelfMaterialBatches.Add(second);
        // Nothing requested yet: the batch has only started and reserved its lots.
        db.Requisitions.RemoveRange(await db.Requisitions.IgnoreQueryFilters().Where(item => item.Id == RequisitionId).ToListAsync());
        await db.SaveChangesAsync();
        var swap = new CreateSwapRequest { ProductionScheduleProductId = BatchId,
            FirstWarehouseId = first.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.WarehouseId, SecondWarehouseId = warehouse.Id,
            FirstSwapShelfMaterialBatches = [new CreateSwapShelfMaterialBatch { ShelfMaterialBatchId = first.Id, MaterialBatchId = RawBatch, UoMId = UnitId, Quantity = 10 }],
            SecondSwapShelfMaterialBatches = [new CreateSwapShelfMaterialBatch { ShelfMaterialBatchId = second.Id, MaterialBatchId = physical.Id, UoMId = UnitId, Quantity = 10 }] };
        // Up to the current allocation, and from one source only.
        Assert.True((await ProductionMaterialSwapRules.Validate(db, swap)).IsSuccess);
        swap.FirstSwapShelfMaterialBatches[0].Quantity = 21; swap.SecondSwapShelfMaterialBatches[0].Quantity = 21;
        Assert.Equal("Swap.StaleAllocation", (await ProductionMaterialSwapRules.Validate(db, swap)).Error.Code);
        swap.FirstSwapShelfMaterialBatches[0].Quantity = 20; swap.SecondSwapShelfMaterialBatches[0].Quantity = 20;
        var current = await ProductionMaterialSwapRules.Validate(db, swap); Assert.True(current.IsSuccess, current.IsFailure ? current.Error.Description : null);
        Assert.Equal("Swap.Source", (await ProductionMaterialSwapRules.Validate(db, new CreateSwapRequest { ProductionScheduleProductId = BatchId, StockRequisitionId = RequisitionId,
            FirstWarehouseId = swap.FirstWarehouseId, SecondWarehouseId = swap.SecondWarehouseId })).Error.Code);
    }

    [MaterialRepairTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Approving_a_partial_swap_splits_the_hold_and_preserves_both_history_lines(bool mixedUnits)
    {
        var replacementUnit = mixedUnits ? Guid.NewGuid() : UnitId;
        var replacementQuantity = mixedUnits ? 0.00987654320988m : 8m; // 8 mg at 0.81 g/mL.
        await Seed();
        await using (var apply = Context())
        {
            var result = await ProductionMaterialRepairs.Apply(apply, Approvals(apply), ActivityId, Actor, MaterialKind.Raw, Request(await Preview(apply)));
            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        }
        Guid firstShelf, secondShelf, earlier;
        await using (var db = Context())
        {
            var first = await db.ShelfMaterialBatches.IgnoreQueryFilters().Include(item => item.WarehouseLocationShelf)
                .ThenInclude(item => item.WarehouseLocationRack).ThenInclude(item => item.WarehouseLocation)
                .SingleAsync(item => item.MaterialBatchId == RawBatch);
            firstShelf = first.WarehouseLocationShelfId;
            var otherDepartment = new Department { Id = Guid.NewGuid(), Name = "Other production", Type = DepartmentType.Production };
            var warehouse = new Warehouse { Id = Guid.NewGuid(), DepartmentId = otherDepartment.Id, Type = WarehouseType.RawMaterialStorage, Name = "Replacement" };
            var location = new WarehouseLocation { Id = Guid.NewGuid(), WarehouseId = warehouse.Id, Name = "Location" };
            var rack = new WarehouseLocationRack { Id = Guid.NewGuid(), WarehouseLocationId = location.Id, Name = "Rack" };
            var shelf = new WarehouseLocationShelf { Id = Guid.NewGuid(), WarehouseLocationRackId = rack.Id, Name = "Shelf" };
            secondShelf = shelf.Id;
            if (mixedUnits) db.UnitOfMeasures.Add(new UnitOfMeasure { Id = replacementUnit, Name = "Milliliter", Symbol = "ml" });
            var material = await db.Materials.SingleAsync(item => item.Id == MaterialId);
            var physical = new MaterialBatch { Id = Guid.NewGuid(), MaterialId = MaterialId, UoMId = replacementUnit, BatchNumber = "EARLIER",
                Status = BatchStatus.Available, TotalQuantity = replacementQuantity, QuantityAssigned = replacementQuantity, ExpiryDate = DateTime.UtcNow.AddMonths(3) };
            earlier = physical.Id;
            db.Departments.Add(otherDepartment); db.Warehouses.Add(warehouse); db.WarehouseLocations.Add(location);
            db.WarehouseLocationRacks.Add(rack); db.WarehouseLocationShelves.Add(shelf); db.MaterialBatches.Add(physical);
            var second = new ShelfMaterialBatch { Id = Guid.NewGuid(), MaterialBatchId = physical.Id, UoMId = replacementUnit, WarehouseLocationShelfId = shelf.Id, Quantity = replacementQuantity };
            db.ShelfMaterialBatches.Add(second);
            var roleId = (await db.UserRoles.SingleAsync(item => item.UserId == Actor)).RoleId;
            db.RoleClaims.Add(new() { Id = 720, RoleId = roleId, ClaimType = AppConstants.Permission,
                ClaimValue = PermissionKeys.CanIssueRawMaterialRequisitions });
            db.PermissionTypes.Add(new() { Id = Guid.NewGuid(), RoleClaimId = 720, Key = PermissionKeys.CanIssueRawMaterialRequisitions, Type = "Access" });
            if (!mixedUnits)
                db.Requisitions.RemoveRange(await db.Requisitions.IgnoreQueryFilters().Where(item => item.Id == RequisitionId).ToListAsync());
            await db.SaveChangesAsync();
            var repository = new WarehouseRepository(db, null!, null!, NullLogger<WarehouseRepository>.Instance);
            var request = new CreateSwapRequest { ProductionScheduleProductId = mixedUnits ? null : BatchId,
                StockRequisitionId = mixedUnits ? RequisitionId : null,
                FirstWarehouseId = first.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.WarehouseId, SecondWarehouseId = warehouse.Id,
                FirstSwapShelfMaterialBatches = [new CreateSwapShelfMaterialBatch { ShelfMaterialBatchId = first.Id, MaterialBatchId = RawBatch, UoMId = UnitId, Quantity = 8 }],
                SecondSwapShelfMaterialBatches = [new CreateSwapShelfMaterialBatch { ShelfMaterialBatchId = second.Id, MaterialBatchId = physical.Id, UoMId = replacementUnit, Quantity = replacementQuantity }] };
            if (mixedUnits)
            {
                var noDensity = await repository.CreateSwapRequest(request, Actor);
                Assert.Equal("Swap.Units", noDensity.Error.Code);
                material.DensityGramsPerMilliliter = 0.81m;
                await db.SaveChangesAsync();
                request.SecondSwapShelfMaterialBatches[0].Quantity = replacementQuantity / 2;
                var unbalanced = await repository.CreateSwapRequest(request, Actor);
                Assert.Equal("Swap.QuantityMismatch", unbalanced.Error.Code);
                request.SecondSwapShelfMaterialBatches[0].Quantity = replacementQuantity;
            }
            await TestWorkflow.Set(db, nameof(SwapRequest), Actor);
            var created = await repository.CreateSwapRequest(request, Actor);
            Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Description : null);
        }
        await using (var db = Context())
        {
            var swapId = await db.SwapRequests.Select(item => item.Id).SingleAsync();
            var denied = await new WarehouseRepository(db, null!, null!, NullLogger<WarehouseRepository>.Instance)
                .ApproveSwapRequest(swapId, Guid.NewGuid());
            Assert.Equal("Swap.Permission", denied.Error.Code);
        }
        await using (var db = Context())
        {
            var swapId = await db.SwapRequests.IgnoreQueryFilters().Select(item => item.Id).SingleAsync();
            var own = await new WarehouseRepository(db, null!, null!, NullLogger<WarehouseRepository>.Instance).ApproveSwapRequest(swapId, Actor);
            Assert.True(own.IsFailure);
            await db.SwapRequests.IgnoreQueryFilters().ExecuteUpdateAsync(set => set.SetProperty(item => item.CreatedById, (Guid?)null));
            // The store that gives the stock decides, and production people decide only for their own department.
            var elsewhere = await new WarehouseRepository(db, null!, null!, NullLogger<WarehouseRepository>.Instance).ApproveSwapRequest(swapId, Actor);
            Assert.Equal("Approval.Department", elsewhere.Error.Code);
            var giving = await db.SwapRequests.IgnoreQueryFilters().Select(item => item.SecondWarehouse.DepartmentId).SingleAsync();
            await db.Users.Where(user => user.Id == Actor).ExecuteUpdateAsync(set => set.SetProperty(user => user.DepartmentId, giving));
            db.ChangeTracker.Clear();
            var approved = await new WarehouseRepository(db, null!, null!, NullLogger<WarehouseRepository>.Instance).ApproveSwapRequest(swapId, Actor);
            Assert.True(approved.IsSuccess, approved.IsFailure ? approved.Error.Description : null);
        }
        await using (var db = Context())
        {
            var holds = await db.MaterialBatchReservedQuantities.IgnoreQueryFilters().Include(hold => hold.UoM)
                .Include(hold => hold.MaterialBatch)
                .Where(item => item.ProductionScheduleProductId == BatchId && item.DeletedAt == null && item.ReleasedAt == null).ToListAsync();
            // The 20 held is now 12 on the original lot and 8 on the earlier lot, both on the batch's own shelf.
            Assert.Equal(12, holds.Single(item => item.MaterialBatchId == RawBatch).Quantity);
            var moved = holds.Single(item => item.MaterialBatchId == earlier);
            Assert.Equal((replacementQuantity, (Guid?)firstShelf, replacementUnit), (moved.Quantity, moved.WarehouseLocationShelfId, moved.UoMId));
            if (mixedUnits) Assert.Equal(0.81m, moved.DensityGramsPerMilliliter);
            var issue = new Requisition { Items = [new RequisitionItem { MaterialId = MaterialId, UoMId = UnitId,
                UoM = new UnitOfMeasure { Symbol = "mg" }, Quantity = 20 }] };
            var validIssue = StockIssueQuantityValidator.Validate(issue, holds.Where(hold => hold.MaterialBatch.MaterialId == MaterialId).ToList());
            Assert.True(validIssue.IsSuccess, validIssue.IsFailure ? validIssue.Error.Description : null);
            var onFirstShelf = await db.ShelfMaterialBatches.IgnoreQueryFilters().Where(item => item.WarehouseLocationShelfId == firstShelf && item.DeletedAt == null).ToListAsync();
            Assert.Equal(replacementQuantity, onFirstShelf.Single(item => item.MaterialBatchId == earlier).Quantity);
            Assert.Equal(8, (await db.ShelfMaterialBatches.IgnoreQueryFilters().SingleAsync(item => item.WarehouseLocationShelfId == secondShelf && item.MaterialBatchId == RawBatch)).Quantity);

            var depleted = await db.ShelfMaterialBatches.IgnoreQueryFilters().SingleAsync(item =>
                item.WarehouseLocationShelfId == secondShelf && item.MaterialBatchId == earlier);
            Assert.Equal(0m, depleted.Quantity);
            Assert.NotNull(depleted.DeletedAt);
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddHttpContextAccessor();
            services.AddSingleton(db);
            services.AddAutoMapper(configuration => { }, typeof(OryxMapper));
            using var provider = services.BuildServiceProvider();
            var mapper = provider.GetRequiredService<IMapper>();
            var repository = new WarehouseRepository(db, mapper, null!, NullLogger<WarehouseRepository>.Instance);
            var id = await db.SwapRequests.Select(item => item.Id).SingleAsync();
            var detail = (await repository.GetSwapRequestDetails(id)).Value;
            var listed = Assert.Single((await repository.GetSwapRequests(new GetSwapRequestsFilter { Page = 1, PageSize = 50 })).Value.Data);
            foreach (var saved in new[] { detail, listed })
            {
                Assert.Equal(SwapRequestStatus.Approved, saved.Status);
                var first = Assert.Single(saved.FirstSwapShelfMaterialBatches);
                var second = Assert.Single(saved.SecondSwapShelfMaterialBatches);
                Assert.Equal(8m, first.Quantity);
                Assert.Equal(replacementQuantity, second.Quantity);
                Assert.Equal(firstShelf, first.WarehouseLocationShelf.Id);
                Assert.Equal(secondShelf, second.WarehouseLocationShelf.Id);
            }

        }
    }

    [MaterialRepairFact]
    public async Task An_issue_committed_while_repair_waits_invalidates_the_preview()
    {
        await Seed(); ProductionMaterialRepairPreview preview;
        await using (var read = Context()) preview = await Preview(read);
        await using var issuing = Context();
        await using var issue = await ProductionMaterialTransaction.Begin(issuing);
        await using var repair = Context();
        var task = ProductionMaterialRepairs.Apply(repair, Approvals(repair), ActivityId, Actor, MaterialKind.Raw, Request(preview));
        var request = await issuing.Requisitions.SingleAsync(); request.Status = RequestStatus.Completed; await issuing.SaveChangesAsync();
        await issue.CommitAsync();
        var result = await task;
        Assert.Equal("Repair.StalePreview", result.Error.Code);
        Assert.Empty(await repair.ProductionMaterialRepairs.ToListAsync());
    }
}

public sealed class MaterialRepairFactAttribute : FactAttribute
{
    public MaterialRepairFactAttribute()
    { if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(ProductionMaterialRepairPostgresTests.Variable))) Skip = "Set the dedicated local disposable material-repair fixture connection."; }
}

public sealed class MaterialRepairTheoryAttribute : TheoryAttribute
{
    public MaterialRepairTheoryAttribute()
    { if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(ProductionMaterialRepairPostgresTests.Variable))) Skip = "Set the dedicated local disposable material-repair fixture connection."; }
}
