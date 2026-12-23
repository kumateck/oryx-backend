using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.FinishedGoods;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinishedGoods;

public sealed partial class FinishedGoodsExceptions
{
    private static readonly Error NoShipment = Error.NotFound("ReturnShipment.NotFound", "The shipment was not found.");

    /// <summary>Loads finished packs for the customer who returned them, and issues the waybill. There is nothing to invoice.</summary>
    public Task<Result<Guid>> Load(LoadReturnedGoodsRequest request) => FinishedGoodsStock.Write<Guid>(db, PermissionKeys.CanLoadFinishedGoods, null, async () =>
    {
        var vehicle = request?.Vehicle?.Trim(); var driver = request?.DriverName?.Trim(); var phone = request?.DriverPhone?.Trim();
        if (string.IsNullOrEmpty(vehicle) || vehicle.Length > 100 || string.IsNullOrEmpty(driver) || driver.Length > 200 || string.IsNullOrEmpty(phone) || phone.Length > 50)
            return Error.Validation("Loading.Transport", "Enter the vehicle or truck, the driver's name and telephone.");
        if (!await db.Users.AnyAsync(user => user.Id == request.LoadingSupervisorId)) return Error.Validation("Loading.Supervisor", "Choose the loading supervisor.");
        var lines = request.Lines ?? [];
        if (lines.Count == 0 || lines.Select(line => line.ExceptionId).Distinct().Count() != lines.Count) return Error.Validation("Loading.Lines", "Load at least one record, each once.");
        var shipment = new ReturnedGoodsShipment
        {
            Id = Guid.NewGuid(), Code = await CustomerHoldings.NextCode("RLD", db.ReturnedGoodsShipments.IgnoreQueryFilters().Select(item => item.Code)),
            WaybillCode = await CustomerHoldings.NextCode("RWB", db.ReturnedGoodsShipments.IgnoreQueryFilters().Select(item => item.WaybillCode)),
            CustomerId = request.CustomerId, Vehicle = vehicle, DriverName = driver, DriverPhone = phone, LoadingSupervisorId = request.LoadingSupervisorId, LoadedAt = Now, CreatedById = Actor, CreatedAt = Now,
        };
        foreach (var line in lines)
        {
            var record = await Find(line.ExceptionId);
            if (record is null) return Missing;
            if (record.CustomerId != request.CustomerId) return Error.Validation("Loading.Customer", $"{record.Code} belongs to another customer.");
            if (!Whole(line.Packs) || line.Packs > record.ReadyPacks) return Error.Validation("Loading.Packs", $"{record.Code}: load whole packs, at most the {record.ReadyPacks:0.####} ready to send back.");
            if (FinishedGoodsStock.Eligible(record.FinishedGoodsTransferNote) is { } problem) return problem;
            record.ReadyPacks -= line.Packs;
            record.LoadedPacks += line.Packs;
            shipment.Lines.Add(new ReturnedGoodsShipmentLine { Id = Guid.NewGuid(), FinishedGoodsExceptionId = record.Id, Packs = line.Packs });
        }
        db.ReturnedGoodsShipments.Add(shipment);
        await db.SaveChangesAsync();
        return shipment.Id;
    });

    /// <summary>Takes the packs off a vehicle that has not left. The loading and its waybill are withdrawn.</summary>
    public Task<Result> Unload(Guid id, UnloadReturnedGoodsRequest request) => FinishedGoodsStock.Write(db, PermissionKeys.CanUnloadFinishedGoods, null, async () =>
    {
        var reason = request?.Reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > 500) return Error.Validation("Loading.UnloadReason", "Give the reason for unloading, within 500 characters.");
        var shipment = await db.ReturnedGoodsShipments.Include(item => item.Lines).FirstOrDefaultAsync(item => item.Id == id);
        if (shipment is null) return NoShipment;
        if (shipment.Status != ReturnedGoodsShipmentStatus.Loaded) return Error.Conflict("Loading.Dispatched", "This vehicle has already been dispatched and can no longer be unloaded.");
        foreach (var line in shipment.Lines)
        {
            var record = await db.FinishedGoodsExceptions.FirstAsync(item => item.Id == line.FinishedGoodsExceptionId);
            record.LoadedPacks -= line.Packs;
            record.ReadyPacks += line.Packs;
        }
        (shipment.UnloadReason, shipment.DeletedAt, shipment.LastDeletedById) = (reason, Now, Actor);
        await db.SaveChangesAsync();
        return Result.Success();
    });

    /// <summary>The vehicle leaves: the packs go out of restricted stock and are with the customer again.</summary>
    public Task<Result> Dispatch(Guid id) => FinishedGoodsStock.Write(db, PermissionKeys.CanDispatchFinishedGoods, null, async () =>
    {
        var shipment = await db.ReturnedGoodsShipments.Include(item => item.Lines).FirstOrDefaultAsync(item => item.Id == id);
        if (shipment is null) return NoShipment;
        if (shipment.Status != ReturnedGoodsShipmentStatus.Loaded) return Error.Conflict("ReturnShipment.Dispatched", "This vehicle has already been dispatched.");
        foreach (var line in shipment.Lines)
        {
            var record = await Find(line.FinishedGoodsExceptionId);
            if (FinishedGoodsStock.Eligible(record.FinishedGoodsTransferNote) is { } problem) return problem;
            await Release(record, line.Packs, $"sent back to the customer on {shipment.WaybillCode}", shipment.WaybillCode);
            record.LoadedPacks -= line.Packs;
            record.SentBackPacks += line.Packs;
        }
        (shipment.Status, shipment.DispatchedAt, shipment.DispatchedById) = (ReturnedGoodsShipmentStatus.Dispatched, Now, Actor);
        await db.SaveChangesAsync();
        return Result.Success();
    });

    /// <summary>The proof of delivery. Packs that arrive short or damaged are recorded as a new Transport Damage.</summary>
    public Task<Result> Deliver(Guid id, DeliverReturnedGoodsRequest request) => FinishedGoodsStock.Write(db, PermissionKeys.CanDeliverFinishedGoods, null, async () =>
    {
        var reference = request?.PodReference?.Trim(); var receiver = request?.ReceivedBy?.Trim(); var notes = request?.Notes?.Trim();
        if (string.IsNullOrEmpty(reference) || reference.Length > 100 || string.IsNullOrEmpty(receiver) || receiver.Length > 200)
            return Error.Validation("Pod.Proof", "Enter the POD reference and who received the goods.");
        if (notes?.Length > 2000) return Error.Validation("Pod.Notes", "Keep the delivery notes within 2,000 characters.");
        var shipment = await db.ReturnedGoodsShipments.FirstOrDefaultAsync(item => item.Id == id);
        if (shipment is null) return NoShipment;
        if (shipment.Status != ReturnedGoodsShipmentStatus.Dispatched)
            return Error.Conflict("Pod.State", shipment.Status == ReturnedGoodsShipmentStatus.Loaded ? "Dispatch the vehicle before recording its proof of delivery." : "The proof of delivery is already recorded.");
        (shipment.Status, shipment.DeliveredAt, shipment.DeliveredById) = (ReturnedGoodsShipmentStatus.Delivered, Now, Actor);
        (shipment.PodReference, shipment.ReceivedBy, shipment.DeliveryNotes) = (reference, receiver, string.IsNullOrEmpty(notes) ? null : notes);
        await db.SaveChangesAsync();
        return Result.Success();
    });

    public async Task<Paginateable<IEnumerable<ReturnedGoodsShipmentDto>>> Shipments(ReturnedGoodsShipmentStatus? status, int page, int pageSize, string search)
    {
        using var allProducts = db.SeeProductsOfAllDepartments();
        var query = db.ReturnedGoodsShipments.AsNoTracking();
        if (status.HasValue) query = query.Where(item => item.Status == status);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(item => item.Code.ToLower().Contains(term) || item.WaybillCode.ToLower().Contains(term) || item.Customer.Name.ToLower().Contains(term) || item.Vehicle.ToLower().Contains(term)
                || item.Lines.Any(line => line.FinishedGoodsException.Code.ToLower().Contains(term) || line.FinishedGoodsException.BatchManufacturingRecord.BatchNumber.ToLower().Contains(term)));
        }
        (page, pageSize) = (Math.Max(1, page), Math.Clamp(pageSize, 1, 100));
        var total = await query.CountAsync();
        var rows = await query.OrderByDescending(item => item.LoadedAt).ThenBy(item => item.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Include(item => item.Customer).Include(item => item.LoadingSupervisor).Include(item => item.Lines).ThenInclude(line => line.FinishedGoodsException).AsSplitQuery().ToListAsync();
        var noteIds = rows.SelectMany(item => item.Lines).Select(line => line.FinishedGoodsException.FinishedGoodsTransferNoteId).Distinct().ToList();
        var notes = await CustomerHoldings.Notes(db).AsNoTracking().Where(item => noteIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id);
        return Paged(rows.Select(item => new ReturnedGoodsShipmentDto
        {
            Id = item.Id, Code = item.Code, WaybillCode = item.WaybillCode, Status = item.Status, CustomerId = item.CustomerId, CustomerName = item.Customer?.Name, CustomerPhone = item.Customer?.Phone,
            DeliveryAddress = string.IsNullOrWhiteSpace(item.Customer?.ShippingAddress) ? item.Customer?.Address : item.Customer.ShippingAddress,
            Vehicle = item.Vehicle, DriverName = item.DriverName, DriverPhone = item.DriverPhone, LoadingSupervisorName = Name(item.LoadingSupervisor), LoadedAt = item.LoadedAt,
            DispatchedAt = item.DispatchedAt, DeliveredAt = item.DeliveredAt, PodReference = item.PodReference, ReceivedBy = item.ReceivedBy, DeliveryNotes = item.DeliveryNotes,
            Lines = item.Lines.OrderBy(line => line.FinishedGoodsException.Code).Select(line =>
            {
                var note = notes.GetValueOrDefault(line.FinishedGoodsException.FinishedGoodsTransferNoteId);
                return new ReturnedGoodsShipmentLineDto
                {
                    ExceptionId = line.FinishedGoodsExceptionId, ExceptionCode = line.FinishedGoodsException.Code, ProductName = note?.BatchManufacturingRecord?.ProductionScheduleProduct?.Product?.Name,
                    PackingStyle = CustomerHoldings.Style(note), PacksPerShipper = Shipper(note), BatchNumber = note?.BatchManufacturingRecord?.BatchNumber,
                    ExpiryDate = note?.BatchManufacturingRecord?.ExpiryDate, Packs = line.Packs,
                };
            }).ToList(),
        }).ToList(), total, page, pageSize);
    }
}
