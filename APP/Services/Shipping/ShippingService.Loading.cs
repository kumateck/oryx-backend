using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.Shipping;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Shipping;

public sealed partial class ShippingService
{
    /// <summary>
    /// Complete Loading: records what was loaded against each planned line and generates the loading ref. Loaded packs are whole,
    /// never more than planned; a short line needs its reason. Packs not loaded stay on the transaction for a later loading.
    /// Packs damaged while loading leave the stock and go back to the department that made them for repackaging. They can be
    /// replaced from stock now, from the same batch or another, or later: until then the packing list is still owed them.
    /// </summary>
    public Task<Result<ShippingCreatedDto>> CreateLoadingRecord(CreateLoadingRecordRequest request) =>
        FinishedGoodsStock.Write(context, PermissionKeys.CanLoadFinishedGoods, null, async () =>
        {
            if (request is null) return Error.Validation("Loading.Request", "Send the loading record.");
            var transaction = await context.CommercialTransactions.Include(item => item.PackingLists).FirstOrDefaultAsync(item => item.Id == request.CommercialTransactionId);
            if (transaction is null) return Error.NotFound("Loading.Transaction", "Commercial transaction not found.");
            // Goods can be loaded before or after the order is approved; only dispatch waits for the approval.
            if (transaction.Status == CommercialTransactionStatus.Cancelled)
                return Error.Validation("Loading.Cancelled", "This commercial transaction was cancelled.");
            var vehicle = request.Vehicle?.Trim(); var driver = request.DriverName?.Trim(); var phone = request.DriverPhone?.Trim();
            if (string.IsNullOrEmpty(vehicle) || vehicle.Length > 100 || string.IsNullOrEmpty(driver) || driver.Length > 200 || string.IsNullOrEmpty(phone) || phone.Length > 50)
                return Error.Validation("Loading.Transport", "Enter the vehicle or truck, the driver's name and telephone.");
            if (request.ContainerReference?.Trim().Length > 100) return Error.Validation("Loading.Container", "Use a container reference of at most 100 characters.");
            if (!await context.Users.AnyAsync(user => user.Id == request.LoadingSupervisorId))
                return Error.Validation("Loading.Supervisor", "Choose the loading supervisor.");
            var plan = (await Loadable(transaction)).ToDictionary(line => (line.AllocateProductionOrderId, line.FinishedGoodsTransferNoteId));
            var lines = request.Lines ?? [];
            var replacements = request.Replacements ?? [];
            if (lines.Count + replacements.Count == 0 || lines.Select(line => (line.AllocateProductionOrderId, line.FinishedGoodsTransferNoteId)).Distinct().Count() != lines.Count)
                return Error.Validation("Loading.Lines", "Record each planned batch once.");
            var records = new List<LoadingRecordLine>();
            foreach (var line in lines)
            {
                if (!plan.TryGetValue((line.AllocateProductionOrderId, line.FinishedGoodsTransferNoteId), out var planned))
                    return Error.Validation("Loading.Line", "A batch is not on this transaction or is already loaded.");
                if (line.DamagedPacks < 0 || line.DamagedPacks != decimal.Truncate(line.DamagedPacks) || line.LoadedPacks + line.DamagedPacks > planned.PlannedPacks && line.LoadedPacks <= planned.PlannedPacks)
                    return Error.Validation("Loading.Damaged", $"Damaged packs are whole, and with the loaded packs at most the {planned.PlannedPacks:0.####} planned for {planned.PackingListCode} batch {planned.BatchNumber}.");
                if (line.DamageNotes?.Trim().Length > 500) return Error.Validation("Loading.Damaged", "Keep the damage notes within 500 characters.");
                if (line.LoadedPacks < 0 || line.LoadedPacks != decimal.Truncate(line.LoadedPacks) || line.LoadedPacks > planned.PlannedPacks)
                    return Error.Validation("Loading.Packs", $"Load whole packs, at most the {planned.PlannedPacks:0.####} planned for {planned.PackingListCode} batch {planned.BatchNumber}.");
                var reason = line.ShortageReason?.Trim();
                if (line.LoadedPacks + line.DamagedPacks < planned.PlannedPacks && string.IsNullOrEmpty(reason))
                    return Error.Validation("Loading.Shortage", $"Give the shortage reason for {planned.PackingListCode} batch {planned.BatchNumber}.");
                if (reason?.Length > 500) return Error.Validation("Loading.Shortage", "Keep the shortage reason within 500 characters.");
                var note = await context.FinishedGoodsTransferNotes.Include(item => item.ProductPacking).ThenInclude(item => item.PackingLists).ThenInclude(item => item.Uom)
                    .FirstAsync(item => item.Id == line.FinishedGoodsTransferNoteId);
                var unitsPerPack = FinishedGoodsUnits.UnitsPerPack(note);
                if (unitsPerPack is not > 0) return Error.Validation("Loading.Packing", PackConversion.CannotConvert(note.ProductPacking));
                records.Add(new LoadingRecordLine
                {
                    Id = Guid.NewGuid(), AllocateProductionOrderId = line.AllocateProductionOrderId, ProductId = planned.ProductId, ProductPackingId = planned.ProductPackingId,
                    FinishedGoodsTransferNoteId = line.FinishedGoodsTransferNoteId, PlannedPacks = planned.PlannedPacks, LoadedPacks = line.LoadedPacks, DamagedPacks = line.DamagedPacks,
                    UnitsPerPack = unitsPerPack.Value, ShortageReason = string.IsNullOrEmpty(reason) ? null : reason,
                });
            }
            if (replacements.Count == 0 && records.All(line => line.LoadedPacks == 0 && line.DamagedPacks == 0)) return Error.Validation("Loading.Empty", "Load at least one pack.");
            var record = new LoadingRecord
            {
                Id = Guid.NewGuid(), Code = await NextCode("LD", context.LoadingRecords.IgnoreQueryFilters().Select(item => item.Code)),
                CommercialTransactionId = transaction.Id, CustomerId = transaction.CustomerId, Vehicle = vehicle,
                ContainerReference = string.IsNullOrWhiteSpace(request.ContainerReference) ? null : request.ContainerReference.Trim(),
                LoadingSupervisorId = request.LoadingSupervisorId, DriverName = driver, DriverPhone = phone, CompletedAt = Now, Lines = records,
            };
            context.LoadingRecords.Add(record);
            if (await SendBackDamaged(record, lines) is { } damageProblem) return damageProblem;
            if (await Replace(record, transaction, replacements) is { } replacementProblem) return replacementProblem;
            var listIds = records.Where(line => line.LoadedPacks > 0).Select(line => line.AllocateProductionOrderId).Distinct().ToList();
            foreach (var list in await context.AllocateProductionOrders.IgnoreAutoIncludes().Where(item => listIds.Contains(item.Id) && item.LoadedAt == null).ToListAsync())
                (list.LoadedAt, list.Status) = (Now, AllocateProductionOrderStatus.Loaded);
            var saved = await Save(PermissionKeys.CanLoadFinishedGoods);
            return saved.IsFailure ? saved.Error : Result.Success(new ShippingCreatedDto { Id = record.Id, Code = record.Code });
        });

    /// <summary>
    /// Unloads a vehicle that has not been dispatched: the loading record and any waybill are withdrawn and the packs can be loaded
    /// again. Packs damaged while loading stay with their department, and replacements stay on the packing list.
    /// </summary>
    public Task<Result> Unload(Guid id, UnloadRequest request) => FinishedGoodsStock.Write(context, PermissionKeys.CanUnloadFinishedGoods, null, async () =>
    {
        var reason = request?.Reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > 500) return Error.Validation("Loading.UnloadReason", "Give the reason for unloading, within 500 characters.");
        var record = await context.LoadingRecords.Include(item => item.Lines).FirstOrDefaultAsync(item => item.Id == id);
        if (record is null) return Error.NotFound("Loading.NotFound", "Loading record not found.");
        if (record.Lines.All(line => line.LoadedPacks == 0)) return Error.Validation("Loading.Empty", "Nothing is loaded on this record.");
        var waybill = await context.ShipmentWaybills.FirstOrDefaultAsync(item => item.LoadingRecordId == id);
        if (waybill is not null && waybill.Status != ShipmentWaybillStatus.ReadyForDispatch)
            return Error.Conflict("Loading.Dispatched", "This vehicle has already been dispatched and can no longer be unloaded.");
        record.UnloadReason = reason;
        // Marked as deleted rather than removed: removing would also erase the lines and the link to any damaged packs.
        (record.DeletedAt, record.LastDeletedById) = (Now, context.CurrentActorId);
        if (waybill is not null) (waybill.DeletedAt, waybill.LastDeletedById) = (Now, context.CurrentActorId);
        var listIds = record.Lines.Where(line => line.LoadedPacks > 0).Select(line => line.AllocateProductionOrderId).Distinct().ToList();
        var stillLoaded = await context.LoadingRecordLines.Where(line => listIds.Contains(line.AllocateProductionOrderId) && line.LoadingRecordId != id
            && line.LoadingRecord.DeletedAt == null && line.LoadedPacks > 0).Select(line => line.AllocateProductionOrderId).Distinct().ToListAsync();
        foreach (var list in await context.AllocateProductionOrders.IgnoreAutoIncludes().Where(item => listIds.Contains(item.Id) && !stillLoaded.Contains(item.Id) && item.DispatchedAt == null).ToListAsync())
            (list.LoadedAt, list.Status) = (null, AllocateProductionOrderStatus.Pending);
        return await Save(PermissionKeys.CanUnloadFinishedGoods);
    });

    /// <summary>Active users, by name, to name as loading supervisor.</summary>
    public Task<List<LoadingSupervisorDto>> LoadingSupervisors(string search)
    {
        var query = context.Users.AsNoTracking().Where(user => !user.IsDisabled && user.DeletedAt == null);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(user => (user.FirstName + " " + user.LastName).ToLower().Contains(term));
        }
        return query.OrderBy(user => user.FirstName).ThenBy(user => user.LastName).Take(50)
            .Select(user => new LoadingSupervisorDto { Id = user.Id, Name = user.FirstName + " " + user.LastName, DepartmentName = user.Department.Name }).ToListAsync();
    }

    /// <summary>Tab 2: loading records, newest first, with their waybill once issued.</summary>
    public async Task<Paginateable<IEnumerable<LoadingRecordDto>>> LoadingRecords(Guid? customerId, int page, int pageSize, string search)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var query = context.LoadingRecords.AsNoTracking().Where(item => customerId == null || item.CustomerId == customerId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(item => item.Code.ToLower().Contains(term) || item.Vehicle.ToLower().Contains(term) || item.Customer.Name.ToLower().Contains(term));
        }
        var waybills = context.ShipmentWaybills.AsNoTracking();
        var paged = await Page(query.OrderByDescending(item => item.CompletedAt).Select(item => new LoadingRecordDto
        {
            Id = item.Id, Code = item.Code, CommercialTransactionCode = item.CommercialTransaction.Code,
            OrderApproved = item.CommercialTransaction.Status == CommercialTransactionStatus.Approved,
            Dispatched = waybills.Any(waybill => waybill.LoadingRecordId == item.Id && waybill.Status != ShipmentWaybillStatus.ReadyForDispatch), CustomerName = item.Customer.Name,
            Vehicle = item.Vehicle, ContainerReference = item.ContainerReference,
            LoadingSupervisorName = item.LoadingSupervisor.FirstName + " " + item.LoadingSupervisor.LastName,
            DriverName = item.DriverName, DriverPhone = item.DriverPhone, CompletedAt = item.CompletedAt,
            WaybillCode = waybills.Where(waybill => waybill.LoadingRecordId == item.Id).Select(waybill => waybill.Code).FirstOrDefault(),
            TotalLoaded = item.Lines.Sum(line => line.LoadedPacks),
            Lines = item.Lines.OrderBy(line => line.AllocateProductionOrder.Code).Select(line => new LoadingRecordLineDto
            {
                Id = line.Id, PackingListCode = line.AllocateProductionOrder.Code, ProductName = line.Product.Name, PackingStyle = line.ProductPacking.Name,
                PacksPerShipper = line.ProductPacking.PackPerShipper, BatchNumber = line.FinishedGoodsTransferNote.BatchManufacturingRecord.BatchNumber,
                PlannedPacks = line.PlannedPacks, LoadedPacks = line.LoadedPacks, DamagedPacks = line.DamagedPacks, IsReplacement = line.IsReplacement, ShortageReason = line.ShortageReason,
            }).ToList(),
        }), page, pageSize);
        foreach (var record in paged.Data) record.Status = record.WaybillCode is not null ? "Waybill Issued" : record.TotalLoaded > 0 ? "Loaded" : "Damage Only";
        return paged;
    }
}
