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
    /// </summary>
    public Task<Result<ShippingCreatedDto>> CreateLoadingRecord(CreateLoadingRecordRequest request) =>
        FinishedGoodsStock.Write(context, PermissionKeys.CanLoadFinishedGoods, null, async () =>
        {
            if (request is null) return Error.Validation("Loading.Request", "Send the loading record.");
            var transaction = await context.CommercialTransactions.Include(item => item.PackingLists).FirstOrDefaultAsync(item => item.Id == request.CommercialTransactionId);
            if (transaction is null) return Error.NotFound("Loading.Transaction", "Commercial transaction not found.");
            if (transaction.Status != CommercialTransactionStatus.Approved)
                return Error.Validation("Loading.NotApproved", "Only a transaction approved to customer orders can be loaded.");
            var vehicle = request.Vehicle?.Trim(); var driver = request.DriverName?.Trim(); var phone = request.DriverPhone?.Trim();
            if (string.IsNullOrEmpty(vehicle) || vehicle.Length > 100 || string.IsNullOrEmpty(driver) || driver.Length > 200 || string.IsNullOrEmpty(phone) || phone.Length > 50)
                return Error.Validation("Loading.Transport", "Enter the vehicle or truck, the driver's name and telephone.");
            if (request.ContainerReference?.Trim().Length > 100) return Error.Validation("Loading.Container", "Use a container reference of at most 100 characters.");
            if (!await context.Users.AnyAsync(user => user.Id == request.LoadingSupervisorId))
                return Error.Validation("Loading.Supervisor", "Choose the loading supervisor.");
            var plan = (await Loadable(transaction)).ToDictionary(line => (line.AllocateProductionOrderId, line.FinishedGoodsTransferNoteId));
            var lines = request.Lines ?? [];
            if (lines.Count == 0 || lines.Select(line => (line.AllocateProductionOrderId, line.FinishedGoodsTransferNoteId)).Distinct().Count() != lines.Count)
                return Error.Validation("Loading.Lines", "Record each planned line once.");
            var records = new List<LoadingRecordLine>();
            foreach (var line in lines)
            {
                if (!plan.TryGetValue((line.AllocateProductionOrderId, line.FinishedGoodsTransferNoteId), out var planned))
                    return Error.Validation("Loading.Line", "A line is not on this transaction or is already loaded.");
                if (line.LoadedPacks < 0 || line.LoadedPacks != decimal.Truncate(line.LoadedPacks) || line.LoadedPacks > planned.PlannedPacks)
                    return Error.Validation("Loading.Packs", $"Load whole packs, at most the {planned.PlannedPacks:0.####} planned for {planned.PackingListCode} batch {planned.BatchNumber}.");
                var reason = line.ShortageReason?.Trim();
                if (line.LoadedPacks < planned.PlannedPacks && string.IsNullOrEmpty(reason))
                    return Error.Validation("Loading.Shortage", $"Give the shortage reason for {planned.PackingListCode} batch {planned.BatchNumber}.");
                if (reason?.Length > 500) return Error.Validation("Loading.Shortage", "Keep the shortage reason within 500 characters.");
                var note = await context.FinishedGoodsTransferNotes.Include(item => item.ProductPacking).ThenInclude(item => item.PackingLists).ThenInclude(item => item.Uom)
                    .FirstAsync(item => item.Id == line.FinishedGoodsTransferNoteId);
                var unitsPerPack = FinishedGoodsUnits.UnitsPerPack(note);
                if (unitsPerPack is not > 0) return Error.Validation("Loading.Packing", PackConversion.CannotConvert(note.ProductPacking));
                records.Add(new LoadingRecordLine
                {
                    Id = Guid.NewGuid(), AllocateProductionOrderId = line.AllocateProductionOrderId, ProductId = planned.ProductId, ProductPackingId = planned.ProductPackingId,
                    FinishedGoodsTransferNoteId = line.FinishedGoodsTransferNoteId, PlannedPacks = planned.PlannedPacks, LoadedPacks = line.LoadedPacks,
                    UnitsPerPack = unitsPerPack.Value, ShortageReason = string.IsNullOrEmpty(reason) ? null : reason,
                });
            }
            if (records.All(line => line.LoadedPacks == 0)) return Error.Validation("Loading.Empty", "Load at least one pack.");
            var record = new LoadingRecord
            {
                Id = Guid.NewGuid(), Code = await NextCode("LD", context.LoadingRecords.IgnoreQueryFilters().Select(item => item.Code)),
                CommercialTransactionId = transaction.Id, CustomerId = transaction.CustomerId, Vehicle = vehicle,
                ContainerReference = string.IsNullOrWhiteSpace(request.ContainerReference) ? null : request.ContainerReference.Trim(),
                LoadingSupervisorId = request.LoadingSupervisorId, DriverName = driver, DriverPhone = phone, CompletedAt = Now, Lines = records,
            };
            context.LoadingRecords.Add(record);
            var listIds = records.Where(line => line.LoadedPacks > 0).Select(line => line.AllocateProductionOrderId).Distinct().ToList();
            foreach (var list in await context.AllocateProductionOrders.IgnoreAutoIncludes().Where(item => listIds.Contains(item.Id) && item.LoadedAt == null).ToListAsync())
                (list.LoadedAt, list.Status) = (Now, AllocateProductionOrderStatus.Loaded);
            var saved = await Save(PermissionKeys.CanLoadFinishedGoods);
            return saved.IsFailure ? saved.Error : Result.Success(new ShippingCreatedDto { Id = record.Id, Code = record.Code });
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
            Id = item.Id, Code = item.Code, CommercialTransactionCode = item.CommercialTransaction.Code, CustomerName = item.Customer.Name,
            Vehicle = item.Vehicle, ContainerReference = item.ContainerReference,
            LoadingSupervisorName = item.LoadingSupervisor.FirstName + " " + item.LoadingSupervisor.LastName,
            DriverName = item.DriverName, DriverPhone = item.DriverPhone, CompletedAt = item.CompletedAt,
            WaybillCode = waybills.Where(waybill => waybill.LoadingRecordId == item.Id).Select(waybill => waybill.Code).FirstOrDefault(),
            TotalLoaded = item.Lines.Sum(line => line.LoadedPacks),
            Lines = item.Lines.OrderBy(line => line.AllocateProductionOrder.Code).Select(line => new LoadingRecordLineDto
            {
                Id = line.Id, PackingListCode = line.AllocateProductionOrder.Code, ProductName = line.Product.Name, PackingStyle = line.ProductPacking.Name,
                PacksPerShipper = line.ProductPacking.PackPerShipper, BatchNumber = line.FinishedGoodsTransferNote.BatchManufacturingRecord.BatchNumber,
                PlannedPacks = line.PlannedPacks, LoadedPacks = line.LoadedPacks, ShortageReason = line.ShortageReason,
            }).ToList(),
        }), page, pageSize);
        foreach (var record in paged.Data) record.Status = record.WaybillCode is null ? "Loaded" : "Waybill Issued";
        return paged;
    }
}
