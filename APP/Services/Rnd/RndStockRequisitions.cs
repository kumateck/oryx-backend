using APP.Repository;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.RndMaterials;
using DOMAIN.Entities.RndTrialBatches;
using DOMAIN.Entities.Warehouses;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Rnd;

/// <summary>
/// The store's side of a trial. A trial asks for material with the same stock requisitions as Production, so approval, rejection
/// and issue all arrive through the ordinary requisition screens. These are the steps that also keep the trial's record right.
/// Every caller holds the stock table locks.
/// </summary>
internal static class RndStockRequisitions
{
    internal static string IssueKey(MaterialKind kind) =>
        kind == MaterialKind.Package ? PermissionKeys.CanIssuePackagingMaterialRequisitions : PermissionKeys.CanIssueRawMaterialRequisitions;

    internal static readonly Error OnTrial = RndTrialErrors.State("Requisition", "This requisition belongs to an R&D trial. Change or cancel it on the trial, under Materials.");

    /// <summary>Says which trial each requisition is for.</summary>
    internal static async Task Describe(ApplicationDbContext context, IMapper mapper, List<RequisitionDto> requisitions)
    {
        var ids = requisitions.Select(item => item.Id).ToList();
        var trials = await context.Requisitions.IgnoreQueryFilters().Where(item => ids.Contains(item.Id) && item.RndTrialBatchId != null).Select(item => new
        {
            item.Id, Trial = new RequisitionTrialDto
            {
                Id = item.RndTrialBatch.Id, BatchCode = item.RndTrialBatch.BatchCode, ProjectTitle = item.RndTrialBatch.RndProject.Title, ProductName = item.RndTrialBatch.RndProject.Product.Name,
            },
        }).ToDictionaryAsync(item => item.Id, item => item.Trial);
        foreach (var requisition in requisitions) requisition.Trial = trials.GetValueOrDefault(requisition.Id);
    }

    /// <summary>Shows the store the shelves the stock was set aside on, before the issue and after it.</summary>
    internal static async Task ShowLots(ApplicationDbContext context, IMapper mapper, RequisitionDto requisition)
    {
        var lots = await context.RndMaterialLots.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().AsSplitQuery().Where(item => item.RequisitionId == requisition.Id)
            .Include(item => item.MaterialBatch).ThenInclude(item => item.UoM).Include(item => item.MaterialBatch).ThenInclude(item => item.Material)
            .Include(item => item.MaterialBatch).ThenInclude(item => item.Checklist).ThenInclude(item => item.Supplier)
            .Include(item => item.MaterialBatch).ThenInclude(item => item.Checklist).ThenInclude(item => item.Manufacturer)
            .Include(item => item.SourceShelf).ThenInclude(item => item.WarehouseLocationShelf).ThenInclude(item => item.WarehouseLocationRack).OrderBy(item => item.LotNumber).ToListAsync();
        foreach (var line in requisition.Items)
            line.Batches = lots.Where(item => item.MaterialId == line.Material.Id).Select(item => new BatchToSupply
            {
                Batch = mapper.Map<MaterialBatchListDto>(item.MaterialBatch), QuantityToTake = item.Quantity, WarehouseLocationShelfId = item.SourceShelf.WarehouseLocationShelfId,
                WarehouseLocationShelf = mapper.Map<MaterialWarehouseLocationShelfDto>(item.SourceShelf.WarehouseLocationShelf),
            }).ToList();
    }

    /// <summary>Takes the stock off the shelves it was set aside on, and puts the issue on the trial's record.</summary>
    internal static async Task<Result<StockRequisitionIssue>> Issue(ApplicationDbContext context, Requisition requisition, Guid userId)
    {
        var (requisitionId, trialId, kind) = (requisition.Id, requisition.RndTrialBatchId!.Value, requisition.Items[0].Material.Kind);
        return await RndTrialWork.Run<StockRequisitionIssue>(context, trialId, userId, IssueKey(kind), async work =>
        {
            if (work.Closed() is { } closed) return closed;
            if (requisition.Status == RequestStatus.Rejected) return RndTrialErrors.State("Rejected", "This requisition was rejected or cancelled, so nothing can be issued for it.");
            if (work.Actor.DepartmentId != requisition.DepartmentId)
                return Error.Forbidden("RndTrial.Store", "Only the store of the trial's department can issue its material.");
            if (requisition.RequestedById == userId) return RndTrialErrors.State("IssueOwn", "You asked for this material, so someone else must issue it.");

            var lots = await Waiting(context, requisitionId);
            if (lots.Count == 0) return RndTrialErrors.State("LotStatus", "Nothing is waiting to be issued for this requisition.");
            var holds = await Holds(context, lots);
            var shelfIds = lots.Select(item => item.SourceShelfId).ToList();
            var shelves = await context.ShelfMaterialBatches.IgnoreQueryFilters().IgnoreAutoIncludes().Include(item => item.MaterialBatch)
                .Where(item => shelfIds.Contains(item.Id) && item.DeletedAt == null).ToListAsync();
            foreach (var lot in lots)
            {
                var shelf = shelves.SingleOrDefault(item => item.Id == lot.SourceShelfId);
                if (shelf is null || shelf.MaterialBatchId != lot.MaterialBatchId || shelf.Quantity < lot.Quantity || holds.Count(item => item.RndMaterialLotId == lot.Id && item.Quantity == lot.Quantity) != 1
                    || shelf.MaterialBatch.Status != BatchStatus.Available || MaterialValidity.IsExpired(shelf.MaterialBatch, work.Now))
                    return RndTrialErrors.State("StockMoved", $"{RndMaterialService.Name(lot)}, can no longer be issued from the shelf it was set aside on. Reject this requisition so that the trial can ask again.");
                shelf.Quantity -= lot.Quantity;
                shelf.MaterialBatch.ConsumedQuantity += lot.Quantity;
                shelf.MaterialBatch.QuantityAssigned = Math.Max(0, shelf.MaterialBatch.QuantityAssigned - lot.Quantity);
                (lot.Status, lot.IssuedAt, lot.IssuedById, lot.UsableUntil) = (RndMaterialLotStatus.Issued, work.Now, userId, RndMaterialService.Until(shelf.MaterialBatch, work.Now));
                work.Log(RndAction.MaterialIssued, $"Issued {RndMaterialService.Amount(lot.Quantity, lot.Unit)} of {RndMaterialService.Name(lot)}, on requisition {requisition.Code}.");
            }
            foreach (var material in lots.GroupBy(item => (item.MaterialId, item.WarehouseId)))
                await RndMaterialService.Post(context, work, [.. material.Select(item => (item, -item.Quantity))], requisition);
            foreach (var hold in holds) hold.ReleasedAt = work.Now;

            requisition.Status = RequestStatus.Completed;
            foreach (var line in requisition.Items) line.Status = RequestStatus.Completed;
            var issue = new StockRequisitionIssue { Id = Guid.NewGuid(), RequisitionId = requisitionId, IssuedById = userId, IssuedAt = work.Now, CreatedById = userId };
            context.StockRequisitionIssues.Add(issue);
            RndAlerts.Tell(context, requisition.RequestedById, userId, $"{work.Trial.BatchCode}: the store issued requisition {requisition.Code}.");
            return issue;
        });
    }

    /// <summary>The requisition will not be issued. Its stock goes back to free stock and its lines on the trial close.</summary>
    internal static async Task Withdraw(ApplicationDbContext context, Requisition requisition, RndMaterialLotStatus status, string reason, Guid actorId, DateTime now)
    {
        var lots = await Waiting(context, requisition.Id);
        foreach (var lot in lots) (lot.Status, lot.RefusalReason) = (status, reason.Trim());
        foreach (var hold in await Holds(context, lots)) hold.ReleasedAt = now;
        var projectId = await context.RndTrialBatches.IgnoreQueryFilters().Where(item => item.Id == requisition.RndTrialBatchId).Select(item => item.RndProjectId).SingleAsync();
        var refused = status == RndMaterialLotStatus.Refused;
        var row = RndLedger.Event(projectId, await context.Users.SingleAsync(item => item.Id == actorId), now, refused ? RndAction.MaterialRefused : RndAction.MaterialCancelled,
            $"{(refused ? "Rejected" : "Cancelled")} requisition {requisition.Code}: {string.Join(", ", lots.Select(item => item.MaterialName).Distinct())}.", reason.Trim());
        row.RndTrialBatchId = requisition.RndTrialBatchId;
        context.RndEvents.Add(row);
    }

    /// <summary>Withdraws a requisition from the trial's side. The store and the approvers stop seeing it.</summary>
    internal static async Task Cancel(ApplicationDbContext context, RndTrialWork work, Requisition requisition, string reason)
    {
        await Withdraw(context, requisition, RndMaterialLotStatus.Cancelled, reason, work.Actor.Id, work.Now);
        StockRequisitionRejection.Apply(requisition);
    }

    /// <summary>Requisitions of the trial that the store has not answered.</summary>
    internal static Task<List<Requisition>> Open(ApplicationDbContext context, Guid trialId) => context.Requisitions.AsSplitQuery()
        .Include(item => item.Items).Include(item => item.Approvals)
        .Where(item => item.RndTrialBatchId == trialId && item.RequisitionType == RequisitionType.Stock
            && item.Status != RequestStatus.Completed && item.Status != RequestStatus.Rejected).OrderBy(item => item.Code).ToListAsync();

    private static Task<List<RndMaterialLot>> Waiting(ApplicationDbContext context, Guid requisitionId) =>
        context.RndMaterialLots.Where(item => item.RequisitionId == requisitionId && item.Status == RndMaterialLotStatus.Requested).OrderBy(item => item.MaterialName).ToListAsync();

    private static async Task<List<MaterialBatchReservedQuantity>> Holds(ApplicationDbContext context, List<RndMaterialLot> lots)
    {
        var ids = lots.Select(item => (Guid?)item.Id).ToList();
        return await context.MaterialBatchReservedQuantities.IgnoreQueryFilters().IgnoreAutoIncludes()
            .Where(item => ids.Contains(item.RndMaterialLotId) && item.DeletedAt == null && item.ReleasedAt == null).ToListAsync();
    }
}

/// <summary>One shelf of one lot that may be set aside, with what other work already holds taken off.</summary>
internal sealed record RndShelfStock(ShelfMaterialBatch Shelf, decimal Free)
{
    internal MaterialBatch Batch => Shelf.MaterialBatch;

    /// <summary>The free quantity in another unit. Null when the two units cannot be compared.</summary>
    internal decimal? In(string unit) => MaterialDensity.Convert(Free, Batch.UoM?.Symbol, unit, Batch.Material.DensityGramsPerMilliliter);

    /// <summary>
    /// Released, unexpired stock in the department's raw and packaging stores. Returned stock goes first and then the earliest
    /// expiry, as Production takes it. A lot never gives more than its own remaining quantity, whatever its shelves say.
    /// </summary>
    internal static async Task<List<RndShelfStock>> Load(ApplicationDbContext context, Guid departmentId, IReadOnlyCollection<Guid> materialIds, bool withPackaging, DateTime now)
    {
        var shelves = await context.ShelfMaterialBatches.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().AsSplitQuery()
            .Include(item => item.MaterialBatch).ThenInclude(item => item.Material).Include(item => item.MaterialBatch).ThenInclude(item => item.UoM)
            .Include(item => item.WarehouseLocationShelf).ThenInclude(item => item.WarehouseLocationRack).ThenInclude(item => item.WarehouseLocation).ThenInclude(item => item.Warehouse)
            .Where(item => item.DeletedAt == null && item.Quantity > 0 && item.UoMId == item.MaterialBatch.UoMId && item.MaterialBatch.DeletedAt == null && item.MaterialBatch.Status == BatchStatus.Available
                && item.MaterialBatch.Material.DeletedAt == null && !item.MaterialBatch.Material.IsUnlimited && item.WarehouseLocationShelf.DeletedAt == null
                && item.WarehouseLocationShelf.WarehouseLocationRack.DeletedAt == null && item.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.DeletedAt == null
                && item.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse.DeletedAt == null
                && item.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse.DepartmentId == departmentId
                && (materialIds.Contains(item.MaterialBatch.MaterialId) || withPackaging && item.MaterialBatch.Material.Kind == MaterialKind.Package)
                && (item.MaterialBatch.Material.Kind == MaterialKind.Raw && item.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse.Type == WarehouseType.RawMaterialStorage
                    || item.MaterialBatch.Material.Kind == MaterialKind.Package && item.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse.Type == WarehouseType.PackagedStorage))
            .ToListAsync();
        var batchIds = shelves.Select(item => item.MaterialBatchId).Distinct().ToList();
        var holds = (await ProductionMaterialAllocator.UnissuedReservations(context).IgnoreAutoIncludes().AsNoTracking().Where(item => batchIds.Contains(item.MaterialBatchId))
            .Select(item => new { item.MaterialBatchId, item.WarehouseLocationShelfId, item.UoMId, item.Quantity }).ToListAsync()).ToLookup(item => item.MaterialBatchId);
        var rows = new List<RndShelfStock>();
        foreach (var lot in shelves.Where(item => !MaterialValidity.IsExpired(item.MaterialBatch, now)).GroupBy(item => item.MaterialBatchId))
        {
            var batch = lot.First().MaterialBatch;
            // A hold in another unit cannot be taken off safely, so the whole lot is left alone.
            if (holds[lot.Key].Any(item => item.UoMId != batch.UoMId)) continue;
            var left = batch.TotalQuantity - batch.ConsumedQuantity - holds[lot.Key].Sum(item => item.Quantity);
            foreach (var shelf in lot.OrderBy(item => item.Id))
            {
                var free = Math.Min(left, shelf.Quantity - holds[lot.Key].Where(item => item.WarehouseLocationShelfId == shelf.WarehouseLocationShelfId).Sum(item => item.Quantity));
                if (free <= 0) continue;
                left -= free;
                rows.Add(new RndShelfStock(shelf, free));
            }
        }
        return rows.OrderBy(item => item.Batch.ReturnDate is null).ThenBy(item => item.Batch.ReturnDate)
            .ThenBy(item => RndMaterialService.Until(item.Batch, now) ?? DateTime.MaxValue).ThenBy(item => item.Shelf.Id).ToList();
    }
}
