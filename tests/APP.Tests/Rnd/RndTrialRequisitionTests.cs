using APP.Repository;
using APP.Services.Rnd;
using APP.Utils;
using DOMAIN.Entities.Alerts;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.RndMaterials;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndTrialBatches;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;
using static APP.Tests.Rnd.RndTrialDatabase;

namespace APP.Tests.Rnd;

/// <summary>
/// A trial asks for material as Production does: an RM or PM stock requisition to the department it names, stock set aside first
/// to expire first out, the same approval, and the same issue by that department's store.
/// </summary>
[Collection(RndTrialDatabase.Shared)]
public class RndTrialRequisitionTests(RndTrialDatabase lab)
{
    private const RndTrialBatchScaleType Scale = RndTrialBatchScaleType.LabScale;

    private Task<decimal> Held() => lab.On(db => ProductionMaterialAllocator.UnissuedReservations(db).Where(item => item.MaterialBatch.MaterialId == lab.Material).SumAsync(item => item.Quantity));
    private Task<Requisition> Find(Guid id) => lab.On(db => db.Requisitions.AsNoTracking().Include(item => item.Items).SingleAsync(item => item.Id == id));
    private Task<Result> Cancel(Guid trial, Guid requisition, string reason = "Not needed") =>
        lab.Materials(service => service.Cancel(trial, requisition, new RndTrialReasonRequest { Reason = reason }, lab.Scientist));

    [RndDatabaseFact]
    public async Task Raw_and_packaging_become_separate_numbered_requisitions_to_the_trials_department()
    {
        var trial = await lab.Started(Scale, "Blending");
        Ok(await lab.Materials(service => service.Request(trial, new RequestRndMaterialsRequest
        {
            Items = [new RequestRndMaterial { MaterialId = lab.Material, UoMId = lab.Unit, Quantity = 10 }, new RequestRndMaterial { MaterialId = lab.Carton, UoMId = lab.Unit, Quantity = 5 }],
        }, lab.Scientist)));
        var lots = (await lab.Record(trial)).Materials;
        Assert.Equal(2, lots.Select(item => item.RequisitionId).Distinct().Count());
        var (raw, packaging) = (lots.Single(item => item.MaterialId == lab.Material), lots.Single(item => item.MaterialId == lab.Carton));
        Assert.StartsWith($"RM/N/{DateTime.UtcNow:yy}/", raw.RequisitionCode);
        Assert.StartsWith($"PM/N/{DateTime.UtcNow:yy}/", packaging.RequisitionCode);
        Assert.Equal("Raw store", raw.WarehouseName);

        var stored = await Find(raw.RequisitionId);
        Assert.Equal((RequisitionType.Stock, lab.Department, (Guid?)trial, null), (stored.RequisitionType, stored.DepartmentId, stored.RndTrialBatchId, stored.ProductionScheduleProductId));
        // No approval workflow is set up here, so it is approved at once, exactly as Production's are.
        Assert.True(stored.Approved);
        var shown = (await lab.Requisitions(service => service.GetRequisition(raw.RequisitionId, lab.Store))).Value;
        Assert.Equal((trial, "Test tablet"), (shown.Trial.Id, shown.Trial.ProjectTitle));
        var batch = Assert.Single(Assert.Single(shown.Items).Batches);
        Assert.Equal(("Raw-LOT-1", 10m), (batch.Batch.BatchNumber, batch.QuantityToTake));
        var queue = (await lab.Requisitions(service => service.GetRequisitions(1, 200, null, null, RequisitionType.Stock, lab.Department, DOMAIN.Entities.Materials.MaterialKind.Raw, false))).Value;
        Assert.Contains(queue.Data, item => item.Id == raw.RequisitionId && item.Trial.Id == trial);
        Assert.DoesNotContain((await lab.Requisitions(service => service.GetRequisitions(1, 200, null, null, RequisitionType.Stock, lab.OtherDepartment, null, false))).Value.Data, item => item.Id == raw.RequisitionId);
        Assert.Contains(await lab.On(db => db.Set<AlertDispatchRequest>().AsNoTracking().Where(item => item.Type == NotificationType.StockRequisitionCreated).ToListAsync()),
            item => item.DepartmentId == lab.Department && item.Message.Contains(raw.RequisitionCode) && item.Message.Contains(packaging.RequisitionCode));

        // Packaging is counted: no balance, and a second person still checks the count.
        Refused("RndTrial.Permission", await lab.Issue(packaging.RequisitionId, lab.Store));
        Ok(await lab.Issue(packaging.RequisitionId, lab.PackagingStore));
        Refused("RndTrial.Tare", await lab.Weigh(packaging.Id, 4));
        var count = await lab.Materials(service => service.Weigh(packaging.Id, new WeighRndMaterialRequest { Gross = 4 }, lab.Scientist));
        Ok(count);
        Ok(await lab.CheckWeight(packaging.Id, count.Value));
        Ok(await lab.Materials(service => service.Reconcile(packaging.Id, new ReconcileRndMaterialRequest { ReturnedQuantity = 1 }, lab.Scientist)));
        Ok(await Cancel(trial, raw.RequisitionId));
    }

    [RndDatabaseFact]
    public async Task Only_released_unexpired_stock_of_the_formula_in_that_departments_store_can_be_asked_for()
    {
        var planned = await lab.Planned(await lab.Formula(), Scale, "Blending");
        Refused("RndTrial.NotStarted", await lab.Ask(planned, 1));
        var trial = await lab.Started(Scale, "Blending");
        Refused("RndTrial.Quantity", await lab.Ask(trial, 0));
        Refused("RndTrial.Shortage", await lab.Ask(trial, 1_000_000));
        try
        {
            // The other department still has the same material, but it does not supply this trial.
            await lab.Sql($"UPDATE \"MaterialBatches\" SET \"Status\" = {(int)BatchStatus.Quarantine} WHERE \"Id\" = '{lab.Lot}'");
            Refused("RndTrial.Shortage", await lab.Ask(trial, 1));
            Assert.Equal(0, (await lab.Materials(service => service.GetStock(trial))).Value.Single(item => item.MaterialId == lab.Material).Available);
        }
        finally
        {
            await lab.Sql($"UPDATE \"MaterialBatches\" SET \"Status\" = {(int)BatchStatus.Available} WHERE \"Id\" = '{lab.Lot}'");
        }
        Ok(await lab.Ask(trial, 4));
        var stock = (await lab.Materials(service => service.GetStock(trial))).Value.Single(item => item.MaterialId == lab.Material);
        Assert.Equal((true, 4m, "kg"), (stock.InFormula, stock.Asked, stock.Unit));
        Assert.True((await lab.Requisitions(service => service.DeleteRequisition((lab.Waiting(trial)).Result.RequisitionId, lab.Store))).IsFailure);
        Ok(await Cancel(trial, (await lab.Waiting(trial)).RequisitionId));
    }

    [RndDatabaseFact]
    public async Task Stock_is_set_aside_returned_first_then_by_expiry_and_freed_when_cancelled()
    {
        var trial = await lab.Started(Scale, "Blending");
        var (early, _) = await lab.Received("EARLY", 3, DateTime.UtcNow.AddMonths(2));
        var (returned, _) = await lab.Received("RETURNED", 2, DateTime.UtcNow.AddYears(1), DateTime.UtcNow.AddDays(-1));
        await lab.Received("OUT-OF-DATE", 50, DateTime.UtcNow.AddDays(-1));
        var before = await Held();
        Refused("RndTrial.Shortage", await lab.Ask(trial, 500_000));
        Assert.Equal(before, await Held());
        Ok(await lab.Ask(trial, 8));
        var lots = (await lab.Record(trial)).Materials;
        Assert.Equal([("EARLY", 3m), ("RETURNED", 2m), ("Raw-LOT-1", 3m)], lots.Select(item => (item.LotNumber, item.Quantity)).OrderBy(item => item.LotNumber, StringComparer.Ordinal));
        Assert.Equal(before + 8, await Held());

        // What one trial holds is not offered to the next.
        var second = await lab.Started(Scale, "Blending");
        Ok(await lab.Ask(second, 1));
        Assert.Equal("Raw-LOT-1", (await lab.Waiting(second)).LotNumber);

        var requisition = lots[0].RequisitionId;
        Refused("RndTrial.Reason", await Cancel(trial, requisition, " "));
        Ok(await Cancel(trial, requisition));
        Refused("RndTrial.RequisitionStatus", await Cancel(trial, requisition));
        Assert.Equal(before + 1, await Held());
        Assert.Equal(RequestStatus.Rejected, (await Find(requisition)).Status);
        Assert.True((await lab.Issue(requisition, lab.Store)).IsFailure);
        Ok(await lab.Trial(service => service.Abort(second, new AbortRndTrialRequest { Reason = "Stopped", Password = "right", ProductDisposition = RndProductDisposition.NothingMade }, lab.Scientist)));
        Assert.Equal(before, await Held());
        await lab.Sql($"UPDATE \"MaterialBatches\" SET \"Status\" = {(int)BatchStatus.Quarantine} WHERE \"Id\" IN ('{early}', '{returned}')");
    }

    [RndDatabaseFact]
    public async Task Production_does_not_see_a_trials_hold_as_free_stock_and_only_that_department_issues_it()
    {
        var trial = await lab.Started(Scale, "Blending");
        Ok(await lab.Ask(trial, 7));
        var lot = await lab.Waiting(trial);
        var hold = await lab.On(db => db.MaterialBatchReservedQuantities.AsNoTracking().SingleAsync(item => item.RndMaterialLotId == lot.Id));
        Assert.Equal((null, 7m, null), (hold.ProductionScheduleProductId, hold.Quantity, hold.ReleasedAt));
        // A hold belongs to a batch or to a trial, never to both or to nothing.
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => lab.Sql($"UPDATE \"MaterialBatchReservedQuantities\" SET \"RndMaterialLotId\" = NULL WHERE \"Id\" = '{hold.Id}'"));

        await lab.Sql($"UPDATE users SET \"DepartmentId\" = '{lab.OtherDepartment}' WHERE \"Id\" = '{lab.Store}'");
        try { Refused("RndTrial.Store", await lab.Issue(lot.RequisitionId, lab.Store)); }
        finally { await lab.Sql($"UPDATE users SET \"DepartmentId\" = '{lab.Department}' WHERE \"Id\" = '{lab.Store}'"); }
        await lab.Sql($"UPDATE \"Requisitions\" SET \"RequestedById\" = '{lab.Store}' WHERE \"Id\" = '{lot.RequisitionId}'");
        Refused("RndTrial.IssueOwn", await lab.Issue(lot.RequisitionId, lab.Store));
        await lab.Sql($"UPDATE \"Requisitions\" SET \"RequestedById\" = '{lab.Scientist}' WHERE \"Id\" = '{lot.RequisitionId}'");
        Ok(await lab.Issue(lot.RequisitionId, lab.Store));
        Assert.NotNull((await lab.On(db => db.MaterialBatchReservedQuantities.IgnoreQueryFilters().AsNoTracking().SingleAsync(item => item.Id == hold.Id))).ReleasedAt);
        var card = await lab.On(db => db.BinCardInformation.IgnoreQueryFilters().AsNoTracking().SingleAsync(item => item.RequisitionId == lot.RequisitionId));
        Assert.Equal((7m, lot.RequisitionCode), (card.QuantityIssued, card.RequisitionCode));
        Assert.Equal(lab.Store, (await lab.On(db => db.StockRequisitionIssues.AsNoTracking().SingleAsync(item => item.RequisitionId == lot.RequisitionId))).IssuedById);
        Assert.True((await Find(lot.RequisitionId)).Items.All(item => item.Status == RequestStatus.Completed));
    }

    [RndDatabaseFact]
    public async Task Approval_comes_before_issue_and_a_rejection_frees_the_stock()
    {
        var approval = new Approval { Id = Guid.NewGuid(), ItemType = "RawStockRequisition", ApprovalStages = [] };
        approval.ApprovalStages.Add(new ApprovalStage { Id = Guid.NewGuid(), ApprovalId = approval.Id, Order = 1, Required = true, UserId = lab.Store });
        await lab.On(async db => { db.Add(approval); return await db.SaveChangesAsync(); });
        try
        {
            var before = await Held();
            var trial = await lab.Started(Scale, "Blending");
            Ok(await lab.Ask(trial, 6));
            var first = await lab.Waiting(trial);
            Assert.False(first.RequisitionApproved);
            Assert.True((await lab.Issue(first.RequisitionId, lab.Store)).IsFailure);
            var pending = await lab.On(db => Approvals(db).GetEntitiesRequiringApproval(lab.Store, [], "StockRequisition"));
            Assert.Contains(pending, item => item.Id == first.RequisitionId && item.BatchNumber == first.BatchCode && item.ProductName == "Test tablet");
            Ok(await lab.On(db => Approvals(db).RejectItem("StockRequisition", first.RequisitionId, lab.Store, [], "None left")));
            Assert.Equal(before, await Held());
            var refused = (await lab.Record(trial)).Materials.Single();
            Assert.Equal((RndMaterialLotStatus.Refused, "None left"), (refused.Status, refused.RefusalReason));
            Assert.Contains((await lab.Record(trial)).Events, item => item.Action == RndAction.MaterialRefused && item.Reason == "None left");

            Ok(await lab.Ask(trial, 6));
            var next = await lab.Waiting(trial);
            Ok(await lab.On(db => Approvals(db).ApproveItem("StockRequisition", next.RequisitionId, lab.Store, [], "Go ahead")));
            Assert.True((await lab.Waiting(trial)).RequisitionApproved);
            Ok(await lab.Issue(next.RequisitionId, lab.Store));
        }
        finally
        {
            await lab.Sql($"DELETE FROM \"RequisitionApprovals\" WHERE \"ApprovalId\" = '{approval.Id}'; DELETE FROM \"ApprovalStages\" WHERE \"ApprovalId\" = '{approval.Id}'; DELETE FROM \"Approvals\" WHERE \"Id\" = '{approval.Id}'");
        }
    }

    [RndDatabaseFact]
    public async Task A_return_goes_back_to_a_shelf_that_was_emptied_meanwhile()
    {
        var trial = await lab.Started(Scale, "Blending");
        var (lotId, shelf) = await lab.Received("SMALL", 4, DateTime.UtcNow.AddDays(20));
        Ok(await lab.Ask(trial, 4));
        var lot = await lab.Waiting(trial);
        Assert.Equal("SMALL", lot.LotNumber);
        Ok(await lab.Issue(lot.RequisitionId, lab.Store));
        await lab.Sql($"UPDATE \"ShelfMaterialBatches\" SET \"DeletedAt\" = now() WHERE \"Id\" = '{shelf}'");
        Ok(await lab.Weigh(lot.Id, 1));
        Ok(await lab.Reconcile(lot.Id, returned: 3));
        Assert.Equal(3, await lab.On(db => db.ShelfMaterialBatches.Where(item => item.Id == shelf).Select(item => item.Quantity).SingleAsync()));
        await lab.Sql($"UPDATE \"MaterialBatches\" SET \"Status\" = {(int)BatchStatus.Quarantine} WHERE \"Id\" = '{lotId}'");
    }

    [RndDatabaseFact]
    public async Task A_trial_names_a_department_with_a_store_and_may_change_it_while_nothing_is_waiting()
    {
        var formula = await lab.Formula();
        Task<Result<Guid>> Create(Guid? department) => lab.On(db => new RndTrialBatchRepository(db, RndTestMapper.Create()).CreateTrialBatch(lab.Project,
            new CreateRndTrialBatchRequest { RndFormulationId = formula, BatchSize = 5, BatchSizeUoMId = lab.Unit, DepartmentId = department }, lab.Scientist));
        Refused("RndTrialBatch.Department", await Create(null));
        Refused("RndTrialBatch.Department", await Create(Guid.NewGuid()));
        Ok(await Create(lab.OtherDepartment));
        var choices = (await lab.On(db => new RndTrialBatchRepository(db, RndTestMapper.Create()).GetDepartments(lab.Project))).Value;
        Assert.Equal([("Capsules", true, false), ("Tablets", true, true)], choices.Select(item => (item.Name, item.HasRawStore, item.HasPackagingStore)).OrderBy(item => item.Name));
        // Capsules is not the maker, so the product's own department is offered first.
        await lab.Sql($"UPDATE \"RndProjects\" SET \"ProductId\" = '{lab.Product}' WHERE \"Id\" = '{lab.Project}'");
        try
        {
            var first = (await lab.On(db => new RndTrialBatchRepository(db, RndTestMapper.Create()).GetDepartments(lab.Project))).Value[0];
            Assert.Equal(("Tablets", true), (first.Name, first.MakesProduct));
        }
        finally { await lab.Sql($"UPDATE \"RndProjects\" SET \"ProductId\" = NULL WHERE \"Id\" = '{lab.Project}'"); }

        await lab.Sql($"UPDATE \"Departments\" SET \"Type\" = {(int)DepartmentType.NonProduction} WHERE \"Id\" = '{lab.OtherDepartment}'");
        try { Refused("RndTrialBatch.Department", await Create(lab.OtherDepartment)); }
        finally { await lab.Sql($"UPDATE \"Departments\" SET \"Type\" = {(int)DepartmentType.Production} WHERE \"Id\" = '{lab.OtherDepartment}'"); }

        var trial = await lab.Started(Scale, "Blending");
        Task<Result> Change(Guid department, string reason = null!, Guid? by = null) =>
            lab.Trial(service => service.ChangeDepartment(trial, new ChangeRndTrialDepartmentRequest { DepartmentId = department, Reason = reason }, by ?? lab.Scientist));
        Refused("RndTrial.Permission", await Change(lab.OtherDepartment, "Moved", lab.Outsider));
        Refused("RndTrial.Reason", await Change(lab.OtherDepartment));
        Refused("RndTrialBatch.Department", await Change(Guid.NewGuid(), "Moved"));
        Ok(await lab.Ask(trial, 1));
        Refused("RndTrial.MaterialRequested", await Change(lab.OtherDepartment, "Moved"));
        Ok(await Cancel(trial, (await lab.Waiting(trial)).RequisitionId));
        Ok(await Change(lab.OtherDepartment, "Moved"));
        Assert.Equal("Capsules", (await lab.Record(trial)).Department.Name);
        Ok(await lab.Ask(trial, 2));
        Assert.Equal("Other store", (await lab.Waiting(trial)).WarehouseName);
        Refused("RndTrial.Store", await lab.Issue((await lab.Waiting(trial)).RequisitionId, lab.Store));
        Ok(await Cancel(trial, (await lab.Waiting(trial)).RequisitionId));
    }
}
