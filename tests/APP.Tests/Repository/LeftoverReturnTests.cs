using APP.Repository;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.Warehouses;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>Leftovers production returns after a batch, when everything issued is already counted as used.</summary>
public sealed class LeftoverReturnTests
{
    private static async Task<MaterialReturnNote> Seed(ScheduleStockFixture f, decimal quantity, UnitOfMeasure? unit = null, decimal used = 30, bool grant = true)
    {
        await f.Seed(); var db = f.Harness.Db;
        f.Lot.TotalQuantity = 100; f.Lot.QuantityAssigned = 70; f.Shelf.Quantity = 70; f.Lot.ConsumedQuantity = used;
        if (unit is not null) db.UnitOfMeasures.Add(unit);
        db.MaterialBatchReservedQuantities.Add(new() { MaterialBatchId = f.Lot.Id, WarehouseId = f.Production.Id, ProductionScheduleProductId = f.Batch.Id,
            WarehouseLocationShelfId = f.Shelf.WarehouseLocationShelfId, Quantity = 30, UoMId = f.Lot.UoMId, DeletedAt = DateTime.UtcNow });
        db.MaterialBatchEvents.Add(new() { BatchId = f.Lot.Id, Quantity = 30, Type = EventType.Consumed, ConsumptionWarehouseId = f.Production.Id,
            ConsumedAt = DateTime.UtcNow, UserId = f.Actor.Id, ProductionScheduleProductId = f.Batch.Id });
        var note = new MaterialReturnNote { ProductionScheduleProductId = f.Batch.Id, ReturnDate = DateTime.UtcNow, PartialReturns = [new() {
            MaterialId = f.Lot.MaterialId, MaterialBatchId = f.Lot.Id, Quantity = quantity, UoMId = unit?.Id ?? f.Lot.UoMId, DestinationWarehouseId = f.Storage.Id }] };
        db.MaterialReturnNotes.Add(note);
        await db.SaveChangesAsync();
        if (grant) await SharedDensityTransferTests.Grant(db, f.Actor.Id, PermissionKeys.CanAssignRawMaterialsStockToShelves);
        db.ChangeTracker.Clear();
        return note;
    }

    private static Task<Result> Receive(ScheduleStockFixture f, MaterialReturnNote note, decimal quantity, Guid? unit = null) =>
        new MaterialRepository(f.Harness.Db, f.Mapper).SupplyMaterialBatchToWarehouse(new() { MaterialBatchId = f.Lot.Id, MaterialReturnNoteId = note.Id,
            ShelfMaterialBatches = [new() { WarehouseLocationShelfId = f.Shelf.WarehouseLocationShelfId, Quantity = quantity, UomId = unit ?? f.Lot.UoMId }] }, f.Actor.Id);

    private static Task<MaterialBatch> Lot(ScheduleStockFixture f) => f.Harness.Db.MaterialBatches.IgnoreAutoIncludes().AsNoTracking().SingleAsync(row => row.Id == f.Lot.Id);

    [Fact]
    public async Task A_leftover_goes_back_on_the_shelf_and_comes_off_what_was_used_once()
    {
        using var f = new ScheduleStockFixture(); var note = await Seed(f, 5); var db = f.Harness.Db;
        var received = await Receive(f, note, 5);
        Assert.True(received.IsSuccess, received.Error.Description);
        var lot = await Lot(f);
        Assert.Equal((100m, 25m, 75m), (lot.TotalQuantity, lot.ConsumedQuantity, lot.QuantityAssigned));
        Assert.Equal(75, (await db.ShelfMaterialBatches.AsNoTracking().SingleAsync()).Quantity);
        Assert.Equal(25, await db.MaterialBatchEvents.Where(row => row.Type == EventType.Consumed).SumAsync(row => row.Quantity));
        Assert.Equal(5, Assert.Single(await db.BinCardInformation.ToListAsync()).QuantityReceived);
        var movement = Assert.Single(await db.MassMaterialBatchMovements.ToListAsync());
        Assert.Equal((f.Production.Id, f.Storage.Id, 5m), (movement.FromWarehouseId!.Value, movement.ToWarehouseId!.Value, movement.Quantity));
        Assert.Equal(MaterialReturnStatus.Completed, (await db.MaterialReturnNotes.AsNoTracking().SingleAsync()).Status);

        db.ChangeTracker.Clear();
        Assert.Equal("LeftoverReturn.Received", (await Receive(f, note, 5)).Error.Code);
        Assert.Equal(75, (await Lot(f)).QuantityAssigned);
    }

    [Fact]
    public async Task A_leftover_in_another_unit_is_shelved_in_the_lots_own_unit()
    {
        using var f = new ScheduleStockFixture(); var gram = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Gram", Symbol = "g" };
        var note = await Seed(f, 0.005m, gram);
        Assert.Equal("LeftoverReturn.Quantity", (await Receive(f, note, 0.005m)).Error.Code);
        var received = await Receive(f, note, 0.005m, gram.Id);
        Assert.True(received.IsSuccess, received.Error.Description);
        var lot = await Lot(f);
        Assert.Equal((25m, 75m), (lot.ConsumedQuantity, lot.QuantityAssigned));
    }

    [Fact]
    public async Task A_different_quantity_or_more_than_was_used_is_refused_without_changes()
    {
        using var f = new ScheduleStockFixture(); var note = await Seed(f, 5);
        Assert.Equal("LeftoverReturn.Quantity", (await Receive(f, note, 4)).Error.Code);
        Assert.Equal("LeftoverReturn.Quantity", (await Receive(f, note, 6)).Error.Code);
        Assert.Equal((30m, 70m), ((await Lot(f)).ConsumedQuantity, (await Lot(f)).QuantityAssigned));

        using var unused = new ScheduleStockFixture(); var other = await Seed(unused, 5, used: 4);
        Assert.Equal("LeftoverReturn.NotUsed", (await Receive(unused, other, 5)).Error.Code);
        Assert.Equal(70, (await Lot(unused)).QuantityAssigned);
    }

    [Fact]
    public async Task Receiving_a_leftover_needs_the_shelving_key_for_the_material_kind()
    {
        using var f = new ScheduleStockFixture(); var note = await Seed(f, 5, grant: false);
        Assert.Equal(ErrorType.Forbidden, (await Receive(f, note, 5)).Error.Type);
        await SharedDensityTransferTests.Grant(f.Harness.Db, f.Actor.Id, PermissionKeys.CanAssignPackagingMaterialsStockToShelves);
        Assert.Equal(ErrorType.Forbidden, (await Receive(f, note, 5)).Error.Type);
        Assert.Equal(30, (await Lot(f)).ConsumedQuantity);
        await SharedDensityTransferTests.Grant(f.Harness.Db, f.Actor.Id, PermissionKeys.CanAssignRawMaterialsStockToShelves);
        Assert.True((await Receive(f, note, 5)).IsSuccess);
    }

    [RepairPostgresFact]
    public async Task Issue_use_return_and_receipt_reconcile_and_the_correction_tool_keeps_the_result()
    {
        await using var f = new IssuedMaterialRepairFixture(); await f.Seed(); await using var db = f.Open();
        var actor = f.Actor.UserId!.Value;
        await SharedDensityTransferTests.Grant(db, actor, PermissionKeys.CanUpdateProductionStep, PermissionKeys.CanAssignPackagingMaterialsStockToShelves);
        var repository = new MaterialRepository(db, null!);
        var allocation = await db.MaterialBatchReservedQuantities.IgnoreAutoIncludes().AsNoTracking().OrderBy(row => row.Quantity).FirstAsync();
        var used = await repository.ConsumeMaterialAtLocation(allocation.MaterialBatchId, allocation.WarehouseId, allocation.Quantity, actor, allocation.Id);
        Assert.True(used.IsSuccess, used.Error.Description);
        var material = await db.MaterialBatches.IgnoreAutoIncludes().Where(row => row.Id == allocation.MaterialBatchId).Select(row => row.Material).SingleAsync();
        var gram = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Gram", Symbol = "g" }; db.UnitOfMeasures.Add(gram); await db.SaveChangesAsync();
        var schedules = new ProductionScheduleRepository(db, null!, null!, null!, null!, null!, new NoOpProductionActivityStepEventPublisher());
        var raised = await schedules.ReturnLeftOverStockAfterProductionEnds(f.BatchId, [new() { MaterialId = material.Id, Quantity = 0.0125m, UoMId = gram.Id }]);
        Assert.True(raised.IsSuccess, raised.Error.Description);
        var note = await db.MaterialReturnNotes.SingleAsync();
        db.ChangeTracker.Clear();
        var received = await repository.SupplyMaterialBatchToWarehouse(new() { MaterialBatchId = allocation.MaterialBatchId, MaterialReturnNoteId = note.Id,
            ShelfMaterialBatches = [new() { WarehouseLocationShelfId = allocation.WarehouseLocationShelfId!.Value, Quantity = 0.0125m, UomId = gram.Id }] }, actor);
        Assert.True(received.IsSuccess, received.Error.Description);

        async Task Check()
        {
            db.ChangeTracker.Clear();
            var lot = await db.MaterialBatches.IgnoreAutoIncludes().SingleAsync(row => row.Id == allocation.MaterialBatchId);
            Assert.Equal(allocation.Quantity - 12.5m, lot.ConsumedQuantity);
            Assert.Equal(lot.TotalQuantity - lot.ConsumedQuantity, lot.QuantityAssigned);
            var trace = await MaterialStockTraceQuery.Load(db, material, f.Actor.DepartmentId!.Value, DateTime.UtcNow.Date.AddDays(-1), DateTime.UtcNow);
            Assert.True(trace.IsSuccess, trace.Error.Description); Assert.Empty(trace.Value.Gaps);
            Assert.Equal(0, trace.Value.ProductionFloorStock); Assert.Equal(lot.ConsumedQuantity, trace.Value.ConsumedStock);
            Assert.Equal(lot.QuantityAssigned, trace.Value.StoreStock);
        }
        await Check();
        var resolved = await repository.ResolveInconsistencies();
        Assert.True(resolved.IsSuccess, resolved.Error.Description);
        await Check();
    }
}
