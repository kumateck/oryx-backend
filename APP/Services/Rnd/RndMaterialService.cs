using APP.Extensions;
using APP.IRepository;
using APP.Repository;
using APP.Services.NotificationService;
using APP.Services.QcWorksheets;
using APP.Utils;
using DOMAIN.Entities.BinCards;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.RndDeviations;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndMaterials;
using DOMAIN.Entities.RndTrialBatches;
using DOMAIN.Entities.Warehouses;
using DOMAIN.Entities.Notifications;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Rnd;

/// <inheritdoc />
public sealed class RndMaterialService(ApplicationDbContext context, IQcSignatureService signatures, IApprovalRepository approvals) : IRndMaterialService
{
    /// <summary>A loss above this share of the issued amount raises a deviation. Anything smaller needs a note only.</summary>
    internal const decimal VarianceTolerancePercent = 1;

    internal static IQueryable<RndMaterialLot> Lots(ApplicationDbContext context) => context.RndMaterialLots.AsNoTracking().IgnoreQueryFilters().AsSplitQuery()
        .Include(item => item.RndTrialBatch).Include(item => item.Requisition).Include(item => item.Warehouse)
        .Include(item => item.RequestedBy).Include(item => item.IssuedBy).Include(item => item.ReconciledBy)
        .Include(item => item.Weighings).ThenInclude(item => item.Check);

    /// <summary>The weights in force. A corrected weight no longer counts.</summary>
    internal static List<RndWeighing> Current(RndMaterialLot lot)
    {
        var replaced = lot.Weighings.Where(item => item.CorrectsId.HasValue).Select(item => item.CorrectsId.Value).ToHashSet();
        return lot.Weighings.Where(item => !replaced.Contains(item.Id)).OrderBy(item => item.WeighedAt).ToList();
    }

    internal static RndMaterialLotDto Read(RndMaterialLot item)
    {
        var current = Current(item);
        return new RndMaterialLotDto
        {
            Id = item.Id, RndTrialBatchId = item.RndTrialBatchId, BatchCode = item.RndTrialBatch?.BatchCode, RequisitionId = item.RequisitionId, RequisitionCode = item.Requisition?.Code, RequisitionApproved = item.Requisition?.Approved ?? false,
            MaterialId = item.MaterialId, Kind = item.Kind, MaterialName = item.MaterialName, MaterialCode = item.MaterialCode, LotNumber = item.LotNumber, WarehouseName = item.Warehouse?.Name,
            Unit = item.Unit, UsableUntil = item.UsableUntil, Quantity = item.Quantity, Status = item.Status, RequestedBy = RndPeople.Person(item.RequestedBy),
            RequestedAt = item.RequestedAt, IssuedAt = item.IssuedAt, IssuedBy = RndPeople.Person(item.IssuedBy), RefusalReason = item.RefusalReason,
            Weighed = current.Sum(weight => weight.Net), ReturnedQuantity = item.ReturnedQuantity, DestroyedQuantity = item.DestroyedQuantity, Variance = item.Variance,
            ReconciliationNote = item.ReconciliationNote, ReconciledAt = item.ReconciledAt, ReconciledBy = RndPeople.Person(item.ReconciledBy),
            Weighings = item.Weighings.OrderBy(weight => weight.WeighedAt).Select(weight => new RndWeighingDto
            {
                Id = weight.Id, Gross = weight.Gross, Tare = weight.Tare, Net = weight.Net, Balance = weight.Balance, CalibrationValidUntil = weight.CalibrationValidUntil,
                CorrectsId = weight.CorrectsId, CorrectionReason = weight.CorrectionReason, IsCorrected = !current.Contains(weight), WeighedByName = weight.WeighedByName,
                WeighedAt = weight.WeighedAt, CheckedByName = weight.Check?.CheckedByName, CheckedAt = weight.Check?.CheckedAt,
            }).ToList(),
        };
    }

    internal static string Name(RndMaterialLot lot) => $"{lot.MaterialName}, lot {lot.LotNumber}";
    internal static string Amount(decimal quantity, string unit) => $"{RndStageRules.Number(quantity)} {unit}".Trim();
    internal static DateTime? Until(MaterialBatch batch, DateTime now) => MaterialValidity.EffectiveDate(batch, now) is { } date && date != DateTime.MinValue ? date : null;

    private static readonly Error NotStarted = RndTrialErrors.State("NotStarted", "Start the trial before asking for its materials.");
    private static readonly Error NoDepartment = RndTrialErrors.State("NoDepartment", "Choose the department that supplies this trial first.");

    public async Task<Result<List<RndTrialStockDto>>> GetStock(Guid trialId)
    {
        var trial = await context.RndTrialBatches.AsNoTracking().Include(item => item.FormulaLines).SingleOrDefaultAsync(item => item.Id == trialId);
        if (trial is null) return RndTrialErrors.TrialNotFound;
        if (trial.StartedAt is null) return NotStarted;
        if (trial.DepartmentId is not { } department) return NoDepartment;
        var formula = trial.FormulaLines.Select(item => item.MaterialId).ToHashSet();
        var stock = (await RndShelfStock.Load(context, department, formula, withPackaging: true, DateTime.UtcNow)).ToLookup(item => item.Batch.MaterialId);
        var ids = formula.Concat(stock.Select(item => item.Key)).Distinct().ToList();
        var materials = await context.Materials.IgnoreQueryFilters().AsNoTracking().Where(item => ids.Contains(item.Id) && !item.IsUnlimited)
            .OrderBy(item => item.Kind).ThenBy(item => item.Name).ToListAsync();
        var units = (await context.MaterialDepartments.IgnoreQueryFilters().AsNoTracking().Where(item => item.DepartmentId == department && ids.Contains(item.MaterialId) && item.DeletedAt == null && item.UoMId != null)
            .Select(item => new { item.MaterialId, item.UoM.Id, item.UoM.Symbol }).ToListAsync()).ToLookup(item => item.MaterialId, item => (Id: (Guid?)item.Id, item.Symbol));
        var asked = (await context.RndMaterialLots.AsNoTracking().Where(item => item.RndTrialBatchId == trialId && item.Status != RndMaterialLotStatus.Refused && item.Status != RndMaterialLotStatus.Cancelled)
            .Select(item => new { item.MaterialId, Quantity = item.Quantity - (item.ReturnedQuantity ?? 0), item.Unit }).ToListAsync()).ToLookup(item => item.MaterialId);
        return materials.Select(material =>
        {
            var rows = stock[material.Id].ToList();
            var (unitId, unit) = rows.Count > 0 ? (rows[0].Batch.UoMId, rows[0].Batch.UoM?.Symbol) : units[material.Id].FirstOrDefault();
            decimal? Convert(decimal quantity, string from) => MaterialDensity.Convert(quantity, from, unit, material.DensityGramsPerMilliliter);
            var needs = trial.FormulaLines.Where(item => item.MaterialId == material.Id)
                .Select(item => item.PrescribedQuantity is { } quantity ? Convert(quantity, item.PrescribedUnit) : null).ToList();
            return new RndTrialStockDto
            {
                MaterialId = material.Id, MaterialCode = material.Code, MaterialName = material.Name, Kind = material.Kind, UoMId = unitId, Unit = unit, InFormula = formula.Contains(material.Id),
                Needed = needs.Count > 0 && needs.All(item => item.HasValue) ? needs.Sum() : null,
                Asked = asked[material.Id].Sum(item => Convert(item.Quantity, item.Unit) ?? 0), Available = rows.Sum(item => item.In(unit) ?? 0),
            };
        }).ToList();
    }

    private static async Task<Result> Plain(Task<Result<bool>> change)
    {
        var result = await change;
        return result.IsFailure ? Result.Failure(result.Errors) : Result.Success();
    }

    public Task<Result> Request(Guid trialId, RequestRndMaterialsRequest request, Guid userId) => Plain(MoveStock(async () =>
    {
        var raised = await RndTrialWork.Run<List<Requisition>>(context, trialId, userId, PermissionKeys.CanRequestRndMaterial, work => Raise(work, request));
        if (raised.IsFailure) return raised.Errors;
        foreach (var requisition in raised.Value)
            await approvals.CreateInitialApprovalsAsync(requisition.Items[0].Material.Kind == MaterialKind.Package ? "PackageStockRequisition" : "RawStockRequisition", requisition.Id, userId);
        return true;
    }));

    /// <summary>
    /// Sets stock aside on the shelves of the trial's department and raises one stock requisition for raw material and one for
    /// packaging, as Production does.
    /// </summary>
    private async Task<Result<List<Requisition>>> Raise(RndTrialWork work, RequestRndMaterialsRequest request)
    {
        var trial = work.Trial;
        if (work.Closed() is { } closed) return closed;
        if (trial.StartedAt is null) return NotStarted;
        if (trial.DepartmentId is not { } departmentId) return NoDepartment;
        if (request.Items.Count == 0) return RndTrialErrors.Invalid("Materials", "Choose at least one material.");
        if (request.Items.Any(item => item.Quantity <= 0)) return RndTrialErrors.Invalid("Quantity", "Every quantity must be more than zero.");
        var ids = request.Items.Select(item => item.MaterialId).ToHashSet();
        if (ids.Count != request.Items.Count) return RndTrialErrors.Invalid("MaterialTwice", "Enter each material once.");
        var materials = await context.Materials.Where(item => ids.Contains(item.Id)).ToDictionaryAsync(item => item.Id);
        if (materials.Count != ids.Count) return RndTrialErrors.Invalid("Materials", "A chosen material is no longer in the material list.");
        if (materials.Values.FirstOrDefault(item => item.IsUnlimited) is { } water) return RndTrialErrors.State("Unlimited", $"{water.Name} is not kept in the store. Record what was used in the stage.");
        var formula = (await context.RndTrialFormulaLines.Where(item => item.RndTrialBatchId == trial.Id).Select(item => item.MaterialId).ToListAsync()).ToHashSet();
        if (materials.Values.FirstOrDefault(item => item.Kind == MaterialKind.Raw && !formula.Contains(item.Id)) is { } outside)
            return RndTrialErrors.State("NotInFormula", $"{outside.Name} is not in the trial's formula.");
        var unitIds = request.Items.Select(item => item.UoMId).Distinct().ToList();
        var units = await context.UnitOfMeasures.Where(item => unitIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id);
        if (units.Count != unitIds.Count) return RndTrialErrors.Invalid("Unit", "Choose a unit for every material.");
        var department = await context.Departments.IgnoreQueryFilters().SingleAsync(item => item.Id == departmentId);

        var stock = (await RndShelfStock.Load(context, departmentId, ids, withPackaging: false, work.Now)).ToLookup(item => item.Batch.MaterialId);
        var requisitions = new List<Requisition>();
        var shortages = new List<string>();
        foreach (var kind in request.Items.GroupBy(item => materials[item.MaterialId].Kind).OrderBy(item => item.Key))
        {
            var requisition = new Requisition
            {
                Id = Guid.NewGuid(), Code = await StockRequisitionCode.Next(context, kind.Key, department.Division), RequestedById = work.Actor.Id, DepartmentId = departmentId,
                RequisitionType = RequisitionType.Stock, Status = RequestStatus.New, RndTrialBatchId = trial.Id, Comments = $"R&D trial {trial.BatchCode}", Approvals = [], Items = [],
            };
            foreach (var asked in kind)
            {
                var (material, unit) = (materials[asked.MaterialId], units[asked.UoMId]);
                requisition.Items.Add(new RequisitionItem { Id = Guid.NewGuid(), MaterialId = material.Id, Material = material, UoMId = unit.Id, Quantity = asked.Quantity, Status = RequestStatus.New });
                var left = asked.Quantity;
                foreach (var row in stock[material.Id])
                {
                    if (left <= 0) break;
                    if (row.In(unit.Symbol) is not > 0) continue;
                    var free = row.In(unit.Symbol).Value;
                    // The whole shelf is taken as it stands, so converting there and back cannot leave a trace behind.
                    var quantity = free <= left ? row.Free : MaterialDensity.Convert(left, unit.Symbol, row.Batch.UoM?.Symbol, material.DensityGramsPerMilliliter).GetValueOrDefault();
                    left -= Math.Min(left, free);
                    if (quantity > 0) SetAside(work, requisition, row, quantity);
                }
                if (left > 0) shortages.Add($"{material.Name}: {Amount(asked.Quantity - left, unit.Symbol)} free, {Amount(left, unit.Symbol)} short");
            }
            requisitions.Add(requisition);
        }
        if (shortages.Count > 0)
            return RndTrialErrors.State("Shortage", $"The {department.Name} store does not have enough released stock. {string.Join("; ", shortages)}. Transfer stock to that store, or ask for less.");
        foreach (var requisition in requisitions)
        {
            context.Requisitions.Add(requisition);
            work.Log(RndAction.MaterialRequested, $"Raised requisition {requisition.Code} to the {department.Name} store: {string.Join(", ", requisition.Items.Select(item => $"{item.Material.Name} {Amount(item.Quantity, units[item.UoMId!.Value].Symbol)}"))}.");
        }
        new AlertRequestStager(context).Stage($"Stock requisition {string.Join(" and ", requisitions.Select(item => item.Code))} created for R&D trial {trial.BatchCode}", NotificationType.StockRequisitionCreated, departmentId);
        return requisitions;
    }

    private void SetAside(RndTrialWork work, Requisition requisition, RndShelfStock row, decimal quantity)
    {
        var batch = row.Batch;
        var lot = new RndMaterialLot
        {
            Id = Guid.NewGuid(), RndTrialBatchId = work.Trial.Id, RequisitionId = requisition.Id, MaterialId = batch.MaterialId, Kind = batch.Material.Kind, MaterialBatchId = batch.Id, SourceShelfId = row.Shelf.Id,
            WarehouseId = row.Shelf.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.WarehouseId, UoMId = batch.UoMId, MaterialName = batch.Material.Name, MaterialCode = batch.Material.Code,
            LotNumber = batch.BatchNumber, Unit = batch.UoM?.Symbol, UsableUntil = Until(batch, work.Now), Quantity = quantity, RequestedById = work.Actor.Id, RequestedAt = work.Now,
        };
        context.RndMaterialLots.Add(lot);
        context.MaterialBatchReservedQuantities.Add(new MaterialBatchReservedQuantity
        {
            Id = Guid.NewGuid(), RndMaterialLotId = lot.Id, MaterialBatchId = batch.Id, WarehouseId = lot.WarehouseId, WarehouseLocationShelfId = row.Shelf.WarehouseLocationShelfId,
            UoMId = batch.UoMId, Quantity = quantity,
        });
    }

    public Task<Result> Cancel(Guid trialId, Guid requisitionId, RndTrialReasonRequest request, Guid userId) =>
        Plain(MoveStock(() => RndTrialWork.Run<bool>(context, trialId, userId, PermissionKeys.CanRequestRndMaterial, async work =>
        {
            var requisition = (await RndStockRequisitions.Open(context, trialId)).SingleOrDefault(item => item.Id == requisitionId);
            if (requisition is null) return RndTrialErrors.State("RequisitionStatus", "This requisition has already been issued, rejected or cancelled.");
            if (string.IsNullOrWhiteSpace(request.Reason)) return RndTrialErrors.Invalid("Reason", "Give a reason.");
            await RndStockRequisitions.Cancel(context, work, requisition, request.Reason);
            return true;
        })));

    /// <summary>Finds the lot's trial, locks it, and hands over the lot as it stands after the lock.</summary>
    private async Task<Result<T>> Change<T>(Guid lotId, Guid userId, string permission, Func<RndTrialWork, RndMaterialLot, Task<Result<T>>> change)
    {
        var trialId = await context.RndMaterialLots.Where(item => item.Id == lotId).Select(item => (Guid?)item.RndTrialBatchId).SingleOrDefaultAsync();
        if (trialId is null) return RndErrors.NotFound;
        return await RndTrialWork.Run<T>(context, trialId.Value, userId, permission, async work =>
        {
            if (work.Trial.RecordReviewedAt is not null) return RndTrialErrors.State("Reviewed", "The trial record has been reviewed and can no longer change.");
            return await change(work, await context.RndMaterialLots.Include(item => item.Weighings).ThenInclude(item => item.Check).SingleAsync(item => item.Id == lotId));
        });
    }

    /// <summary>Takes the same table locks as every other stock movement, before anything is read.</summary>
    private async Task<Result<bool>> MoveStock(Func<Task<Result<bool>>> change) => await ProductionMaterialTransaction.Run(context, change);

    /// <summary>
    /// Writes the bin card line and the consumption event. A return is a negative consumption, so every total that adds up
    /// consumption events still agrees with the batch.
    /// </summary>
    internal static async Task Post(ApplicationDbContext context, RndTrialWork work, List<(RndMaterialLot Lot, decimal Change)> rows, Requisition requisition)
    {
        var (materialId, warehouseId) = (rows[0].Lot.MaterialId, rows[0].Lot.WarehouseId);
        var balance = await context.BinCardInformation.IgnoreQueryFilters().Where(item => item.DeletedAt == null && item.MaterialBatch.MaterialId == materialId && item.WarehouseId == warehouseId)
            .SumAsync(item => item.QuantityReceived - item.QuantityIssued);
        foreach (var (lot, change) in rows)
        {
            balance += change;
            var source = await context.MaterialBatches.IgnoreQueryFilters().Where(item => item.Id == lot.MaterialBatchId)
                .Select(item => new { Supplier = item.Checklist.Supplier.Name, Manufacturer = item.Checklist.Manufacturer.Name }).SingleAsync();
            var arNumber = await context.MaterialSamplings.Where(item => item.MaterialBatchId == lot.MaterialBatchId).OrderByDescending(item => item.CreatedAt).Select(item => item.ArNumber).FirstOrDefaultAsync();
            context.MaterialBatchEvents.Add(new MaterialBatchEvent
            {
                Id = Guid.NewGuid(), BatchId = lot.MaterialBatchId, Quantity = -change, Type = EventType.Consumed, UserId = work.Actor.Id,
                ConsumptionWarehouseId = warehouseId, ConsumedAt = work.Now,
            });
            context.BinCardInformation.Add(new BinCardInformation
            {
                Id = Guid.NewGuid(), MaterialBatchId = lot.MaterialBatchId, WarehouseId = warehouseId, QuantityReceived = Math.Max(0, change), QuantityIssued = Math.Max(0, -change),
                BalanceQuantity = balance, UoMId = lot.UoMId, ProductId = work.Trial.RndProject.ProductId, ProductBatchNumber = work.Trial.BatchCode, RequisitionId = requisition.Id, RequisitionCode = requisition.Code,
                ArNumber = arNumber, Supplier = source.Supplier, Manufacturer = source.Manufacturer,
                Description = change < 0 ? $"R&D trial {work.Trial.BatchCode}" : $"Returned from R&D trial {work.Trial.BatchCode}",
            });
        }
    }

    public Task<Result<Guid>> Weigh(Guid lotId, WeighRndMaterialRequest request, Guid userId) =>
        Change<Guid>(lotId, userId, PermissionKeys.CanWeighRndMaterial, (work, lot) => Task.FromResult(AddWeight(work, lot, request)));

    private Result<Guid> AddWeight(RndTrialWork work, RndMaterialLot lot, WeighRndMaterialRequest request)
    {
        if (lot.Status != RndMaterialLotStatus.Issued) return RndTrialErrors.State("NotIssued", "Only issued material that is not yet accounted for can be weighed.");
        if (work.Closed() is { } closed) return closed;
        if (request.Tare < 0 || request.Gross <= request.Tare) return RndTrialErrors.Invalid("Weight", "The gross weight must be more than the tare weight.");
        // Cartons and bottles are counted, so only a raw material needs a balance in calibration.
        var counted = lot.Kind == MaterialKind.Package;
        if (counted && request.Tare != 0) return RndTrialErrors.Invalid("Tare", "Packaging is counted, so it has no tare.");
        if (!counted && string.IsNullOrWhiteSpace(request.Balance)) return RndTrialErrors.Invalid("Balance", "Enter the balance number.");
        if (!counted && request.CalibrationValidUntil is null) return RndTrialErrors.Invalid("Calibration", "Enter the date the balance's calibration ends.");
        if (!counted && request.CalibrationValidUntil.Value.Date < work.Now.Date) return RndTrialErrors.State("CalibrationExpired", "This balance is out of calibration, so it cannot be used.");
        var current = Current(lot);
        RndWeighing earlier = null;
        if (request.CorrectsId is { } corrects)
        {
            earlier = current.SingleOrDefault(item => item.Id == corrects);
            if (earlier is null) return RndTrialErrors.Invalid("Corrects", "The weight being corrected is no longer the latest one. Reload the trial.");
            if (string.IsNullOrWhiteSpace(request.CorrectionReason)) return RndTrialErrors.Invalid("CorrectionReason", "Say why the weight is being corrected.");
        }
        var net = request.Gross - request.Tare;
        if (current.Where(item => item != earlier).Sum(item => item.Net) + net > lot.Quantity)
            return RndTrialErrors.State("TooMuch", $"That is more than the {Amount(lot.Quantity, lot.Unit)} issued. Ask for another lot if more is needed.");
        var row = new RndWeighing
        {
            Id = Guid.NewGuid(), RndMaterialLotId = lot.Id, Gross = request.Gross, Tare = request.Tare, Net = net, Balance = counted ? null : request.Balance.Trim(),
            CalibrationValidUntil = counted ? null : DateTime.SpecifyKind(request.CalibrationValidUntil.Value, DateTimeKind.Utc), CorrectsId = earlier?.Id,
            CorrectionReason = earlier is null ? null : request.CorrectionReason.Trim(), WeighedById = work.Actor.Id, WeighedByName = work.ActorName, WeighedAt = work.Now,
        };
        context.RndWeighings.Add(row);
        work.Log(RndAction.MaterialWeighed, $"{(earlier is null ? counted ? "Counted" : "Weighed" : counted ? "Corrected the count to" : "Corrected the weight to")} {Amount(net, lot.Unit)} of {Name(lot)}.", row.CorrectionReason);
        return row.Id;
    }

    public async Task<Result> CheckWeighing(Guid lotId, Guid weighingId, SignRndRequest request, Guid userId)
    {
        var proof = await signatures.VerifyAsync(userId, request.Password);
        if (proof.IsFailure) return proof;
        return await Plain(Change<bool>(lotId, userId, PermissionKeys.CanCheckRndWeighing, (work, lot) => Task.FromResult(Check(work, lot, weighingId, request))));
    }

    private Result<bool> Check(RndTrialWork work, RndMaterialLot lot, Guid weighingId, SignRndRequest request)
    {
        var weight = Current(lot).SingleOrDefault(item => item.Id == weighingId);
        if (weight is null) return RndTrialErrors.State("WeightReplaced", "This weight was corrected. Check the latest one.");
        if (lot.Status != RndMaterialLotStatus.Issued) return RndTrialErrors.State("NotIssued", "This material has already been accounted for.");
        if (weight.Check is not null) return RndTrialErrors.State("Checked", "This weight has already been checked.");
        if (weight.WeighedById == work.Actor.Id) return RndTrialErrors.State("CheckOwn", "You weighed this, so someone else must check it.");
        context.RndWeighingChecks.Add(new RndWeighingCheck { Id = Guid.NewGuid(), RndWeighingId = weight.Id, CheckedById = work.Actor.Id, CheckedByName = work.ActorName, CheckedAt = work.Now });
        work.Sign(RndSignatureMeaning.WeighingChecked, new { lot.MaterialCode, lot.MaterialName, lot.LotNumber, lot.Unit, weight.Gross, weight.Tare, weight.Net, weight.Balance, weight.CalibrationValidUntil, weight.WeighedByName, weight.WeighedAt, Comment = request.Comment?.Trim() });
        work.Log(RndAction.MaterialWeighingChecked, $"Checked the weight of {Amount(weight.Net, lot.Unit)} of {Name(lot)}.", request.Comment?.Trim());
        return true;
    }

    /// <summary>Where a return goes. A store row that other issues have emptied since is put back into use.</summary>
    private async Task<ShelfMaterialBatch> ReturnShelf(RndMaterialLot lot)
    {
        var place = await context.ShelfMaterialBatches.IgnoreQueryFilters().Where(item => item.Id == lot.SourceShelfId).Select(item => item.WarehouseLocationShelfId).SingleAsync();
        var rows = await context.ShelfMaterialBatches.IgnoreQueryFilters().IgnoreAutoIncludes().Include(item => item.MaterialBatch)
            .Where(item => item.MaterialBatchId == lot.MaterialBatchId && item.WarehouseLocationShelfId == place && item.MaterialBatch.DeletedAt == null && item.WarehouseLocationShelf.DeletedAt == null).ToListAsync();
        var shelf = rows.FirstOrDefault(item => item.DeletedAt is null) ?? rows.FirstOrDefault(item => item.Id == lot.SourceShelfId && item.Quantity == 0);
        if (shelf is not null) shelf.DeletedAt = null;
        return shelf;
    }

    public Task<Result> Reconcile(Guid lotId, ReconcileRndMaterialRequest request, Guid userId) =>
        Plain(MoveStock(() => Change<bool>(lotId, userId, PermissionKeys.CanReconcileRndMaterial, async (work, lot) =>
        {
            if (lot.Status != RndMaterialLotStatus.Issued) return RndTrialErrors.State("LotStatus", "Only issued material can be accounted for, and only once.");
            if (request.ReturnedQuantity < 0 || request.DestroyedQuantity < 0) return RndTrialErrors.Invalid("Quantity", "Quantities cannot be negative.");
            var weights = Current(lot);
            if (work.Trial.IsStrict && weights.Any(item => item.Check is null)) return RndTrialErrors.State("WeightUnchecked", $"Every weight of {Name(lot)} must be checked by a second person first.");
            var variance = lot.Quantity - weights.Sum(item => item.Net) - request.ReturnedQuantity - request.DestroyedQuantity;
            if (variance < 0) return RndTrialErrors.Invalid("TooMuch", $"That accounts for {Amount(-variance, lot.Unit)} more than was issued.");
            if (variance != 0 && string.IsNullOrWhiteSpace(request.Note)) return RndTrialErrors.Invalid("Note", $"Explain the missing {Amount(variance, lot.Unit)}.");
            if (request.ReturnedQuantity > 0)
            {
                var shelf = await ReturnShelf(lot);
                if (shelf is null || shelf.MaterialBatch.Status != BatchStatus.Available || MaterialValidity.IsExpired(shelf.MaterialBatch, work.Now))
                    return RndTrialErrors.State("CannotReturn", $"{Name(lot)} can no longer go back to stock. Record it as destroyed.");
                shelf.Quantity += request.ReturnedQuantity;
                shelf.MaterialBatch.ConsumedQuantity -= request.ReturnedQuantity;
                shelf.MaterialBatch.QuantityAssigned += request.ReturnedQuantity;
                await Post(context, work, [(lot, request.ReturnedQuantity)], await context.Requisitions.IgnoreQueryFilters().SingleAsync(item => item.Id == lot.RequisitionId));
            }
            (lot.Status, lot.ReturnedQuantity, lot.DestroyedQuantity, lot.Variance) = (RndMaterialLotStatus.Reconciled, request.ReturnedQuantity, request.DestroyedQuantity, variance);
            (lot.ReconciliationNote, lot.ReconciledAt, lot.ReconciledById) = (request.Note?.Trim(), work.Now, userId);
            work.Log(RndAction.MaterialReconciled, $"Accounted for {Name(lot)}: {Amount(request.ReturnedQuantity, lot.Unit)} returned, {Amount(request.DestroyedQuantity, lot.Unit)} destroyed, {Amount(variance, lot.Unit)} missing.", lot.ReconciliationNote);
            if (variance / lot.Quantity * 100 > VarianceTolerancePercent)
                await work.Deviate(RndDeviationSource.MaterialVariance, $"{Amount(variance, lot.Unit)} of {Name(lot)} is missing, out of {Amount(lot.Quantity, lot.Unit)} issued. {lot.ReconciliationNote}");
            return true;
        })));
}
