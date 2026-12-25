using APP.Services.Reviews;
using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.Shipping;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Shipping;

public sealed partial class ShippingService
{
    /// <summary>Generate Waybill: one per loading record, from the packs actually loaded. Moves no stock.</summary>
    public Task<Result<ShippingCreatedDto>> IssueWaybill(IssueWaybillRequest request) =>
        FinishedGoodsStock.Write(context, PermissionKeys.CanCreateWaybillForFgw, null, async () =>
        {
            if (request is null || !Enum.IsDefined(request.DeliveryMethod)) return Error.Validation("Waybill.Method", "Choose the delivery method.");
            var record = await context.LoadingRecords.Include(item => item.Lines).Include(item => item.CommercialTransaction).FirstOrDefaultAsync(item => item.Id == request.LoadingRecordId);
            if (record is null) return Error.NotFound("Waybill.Loading", "Loading record not found.");
            if (NotYetApproved(record) is { } early) return early;
            if (await context.ShipmentWaybills.AnyAsync(item => item.LoadingRecordId == record.Id))
                return Error.Conflict("Waybill.Exists", "This loading record already has its waybill.");
            var lines = record.Lines.Where(line => line.LoadedPacks > 0).ToList();
            if (lines.Count == 0) return Error.Validation("Waybill.Empty", "Nothing was loaded on this record.");
            var waybill = new ShipmentWaybill
            {
                Id = Guid.NewGuid(), Code = await NextCode("WB", context.ShipmentWaybills.IgnoreQueryFilters().Select(item => item.Code)),
                LoadingRecordId = record.Id, DeliveryMethod = request.DeliveryMethod, Status = ShipmentWaybillStatus.ReadyForDispatch,
                IssuedAt = Now, IssuedById = context.CurrentActorId,
                Lines = lines.Select(line => new ShipmentWaybillLine { Id = Guid.NewGuid(), LoadingRecordLineId = line.Id, LoadedPacks = line.LoadedPacks }).ToList(),
            };
            context.ShipmentWaybills.Add(waybill);
            var saved = await Save(PermissionKeys.CanCreateWaybillForFgw);
            return saved.IsFailure ? saved.Error : Result.Success(new ShippingCreatedDto { Id = waybill.Id, Code = waybill.Code });
        });

    /// <summary>A vehicle may be loaded before the order is approved, but nothing leaves until it is.</summary>
    private static Error NotYetApproved(LoadingRecord record) => record.CommercialTransaction?.Status == DOMAIN.Entities.CommercialTransactions.CommercialTransactionStatus.Approved ? null
        : Error.Validation("Shipping.NotApproved", $"{record.CommercialTransaction?.Code} is not approved to customer orders yet. The goods stay loaded; the waybill and dispatch wait for the approval.");

    /// <summary>Dispatch: the goods leave. Issues the loaded packs from stock, batch by batch, once.</summary>
    public async Task<Result> Dispatch(Guid id)
    {
        // Only a company that chose to stop deliveries of customers on hold can refuse here.
        if (credit is not null && await credit.Refused(FinanceDeliveryKind.Waybill, id) is { } held) return held;
        return await Leave(id);
    }

    private Task<Result> Leave(Guid id) => FinishedGoodsStock.Write(context, PermissionKeys.CanDispatchFinishedGoods, null, async () =>
    {
        var waybill = await context.ShipmentWaybills.Include(item => item.LoadingRecord).ThenInclude(item => item.CommercialTransaction)
            .Include(item => item.Lines).ThenInclude(line => line.LoadingRecordLine).FirstOrDefaultAsync(item => item.Id == id);
        if (waybill is null) return Error.NotFound("Waybill.NotFound", "Waybill not found.");
        if (waybill.Status != ShipmentWaybillStatus.ReadyForDispatch) return Error.Conflict("Waybill.Dispatched", "This waybill has already been dispatched.");
        if (NotYetApproved(waybill.LoadingRecord) is { } early) return early;
        var actor = context.CurrentActorId ?? Guid.Empty;
        foreach (var group in waybill.Lines.GroupBy(line => line.LoadingRecordLine.FinishedGoodsTransferNoteId))
        {
            var note = await context.FinishedGoodsTransferNotes.Include(item => item.BatchManufacturingRecord).ThenInclude(item => item.ProductionScheduleProduct)
                .FirstAsync(item => item.Id == group.Key);
            var problem = FinishedGoodsStock.Eligible(note);
            if (problem is not null) return problem;
            var quantity = group.Sum(line => line.LoadedPacks * line.LoadingRecordLine.UnitsPerPack);
            if (quantity <= 0 || quantity > note.ReservedQuantity || quantity > note.PhysicalQuantity)
                return Error.Validation("Waybill.Stock", $"Batch {note.BatchManufacturingRecord?.BatchNumber} no longer holds the loaded packs. Reconcile it before dispatch.");
            note.DispatchedQuantity += quantity;
            await FinishedGoodsStock.Post(context, note, -quantity, "FgDispatch", waybill.Id.ToString(), actor,
                $"Dispatch {waybill.Code}; loading {waybill.LoadingRecord.Code}", waybill.Code);
        }
        (waybill.Status, waybill.DispatchedAt, waybill.DispatchedById, waybill.ShipmentStatus) = (ShipmentWaybillStatus.Dispatched, Now, context.CurrentActorId, ShipmentStatus.InTransit);
        await context.SaveChangesAsync();
        await MarkLists(waybill.Lines.Select(line => line.LoadingRecordLine.AllocateProductionOrderId).Distinct().ToList());
        return await Save(PermissionKeys.CanDispatchFinishedGoods);
    });

    /// <summary>
    /// Record POD: the shipment status and the customer's receipt, per line. In Transit only updates the status; any other status
    /// closes the waybill as delivered. Delivered means every pack arrived; a partial delivery or exception says what went wrong.
    /// </summary>
    public Task<Result> RecordPod(Guid id, RecordPodRequest request) => FinishedGoodsStock.Write(context, PermissionKeys.CanDeliverFinishedGoods, null, async () =>
    {
        if (request is null || !Enum.IsDefined(request.ShipmentStatus))
            return Error.Validation("Pod.Status", "Choose the shipment status.");
        var waybill = await context.ShipmentWaybills.Include(item => item.Lines).ThenInclude(line => line.LoadingRecordLine).FirstOrDefaultAsync(item => item.Id == id);
        if (waybill is null) return Error.NotFound("Waybill.NotFound", "Waybill not found.");
        if (waybill.Status == ShipmentWaybillStatus.ReadyForDispatch) return Error.Validation("Pod.NotDispatched", "Dispatch the waybill before recording its proof of delivery.");
        if (waybill.ShipmentStatus == ShipmentStatus.Closed) return Error.Conflict("Pod.Closed", "This shipment is closed.");
        var reference = request.PodReference?.Trim(); var receiver = request.ReceivedBy?.Trim(); var notes = request.DeliveryNotes?.Trim();
        if (string.IsNullOrEmpty(reference) || reference.Length > 100 || string.IsNullOrEmpty(receiver) || receiver.Length > 200)
            return Error.Validation("Pod.Proof", "Enter the POD reference and who received the goods.");
        if (notes?.Length > 2000) return Error.Validation("Pod.Notes", "Keep the delivery notes within 2,000 characters.");
        var lines = request.Lines ?? [];
        if (lines.Count != waybill.Lines.Count || waybill.Lines.Any(line => lines.Count(item => item.LineId == line.Id) != 1))
            return Error.Validation("Pod.Lines", "Record the packs received for every batch on the waybill.");
        foreach (var line in waybill.Lines)
        {
            var delivered = lines.Single(item => item.LineId == line.Id).DeliveredPacks;
            if (delivered < 0 || delivered > line.LoadedPacks || delivered != decimal.Truncate(delivered))
                return Error.Validation("Pod.Packs", "Delivered packs are whole and at most the packs dispatched.");
            line.DeliveredPacks = delivered;
        }
        var total = waybill.Lines.Sum(line => line.DeliveredPacks ?? 0); var sent = waybill.Lines.Sum(line => line.LoadedPacks);
        if (request.ShipmentStatus == ShipmentStatus.Delivered && total != sent)
            return Error.Validation("Pod.Delivered", "Delivered means every pack dispatched was received. Use Partially Delivered or Delivery Exceptions.");
        if (request.ShipmentStatus == ShipmentStatus.PartiallyDelivered && (total == 0 || total == sent))
            return Error.Validation("Pod.Partial", "Partially Delivered means some, not all, of the packs were received.");
        if (request.ShipmentStatus is ShipmentStatus.DeliveryExceptions or ShipmentStatus.PartiallyDelivered && string.IsNullOrEmpty(notes))
            return Error.Validation("Pod.Notes", "Describe what was short or wrong in the delivery notes.");
        (waybill.ShipmentStatus, waybill.PodReference, waybill.ReceivedBy, waybill.DeliveryNotes) = (request.ShipmentStatus, reference, receiver, string.IsNullOrEmpty(notes) ? null : notes);
        (waybill.PodRecordedAt, waybill.PodRecordedById) = (Now, context.CurrentActorId);
        if (request.ShipmentStatus != ShipmentStatus.InTransit) waybill.Status = ShipmentWaybillStatus.Delivered;
        await context.SaveChangesAsync();
        await MarkLists(waybill.Lines.Select(line => line.LoadingRecordLine.AllocateProductionOrderId).Distinct().ToList());
        return await Save(PermissionKeys.CanDeliverFinishedGoods);
    });

    /// <summary>A packing list is Dispatched once all its packs have left, and Delivered once every waybill carrying it has its POD.</summary>
    private async Task MarkLists(List<Guid> ids)
    {
        var lists = await context.AllocateProductionOrders.IgnoreAutoIncludes().Include(list => list.Products).ThenInclude(product => product.FulfilledQuantities)
            .Where(list => ids.Contains(list.Id)).ToListAsync();
        var carried = await context.ShipmentWaybillLines.Where(line => ids.Contains(line.LoadingRecordLine.AllocateProductionOrderId))
            .Select(line => new { line.LoadingRecordLine.AllocateProductionOrderId, line.LoadedPacks, line.ShipmentWaybill.Status }).ToListAsync();
        // Packs damaged while loading and not replaced yet still have to go out.
        var owed = (await Unreplaced(ids)).Select(item => item.AllocateProductionOrderId!.Value).ToHashSet();
        foreach (var list in lists)
        {
            if (owed.Contains(list.Id)) continue;
            var packs = list.Products.SelectMany(product => product.FulfilledQuantities).Sum(line => line.Quantity);
            var mine = carried.Where(line => line.AllocateProductionOrderId == list.Id).ToList();
            var gone = mine.Where(line => line.Status != ShipmentWaybillStatus.ReadyForDispatch).Sum(line => line.LoadedPacks);
            if (gone < packs) continue;
            if (list.DispatchedAt is null) (list.DispatchedAt, list.DispatchedById, list.Status) = (Now, context.CurrentActorId, AllocateProductionOrderStatus.Dispatched);
            if (mine.All(line => line.Status == ShipmentWaybillStatus.Delivered) && list.DeliveredAt is null)
                (list.DeliveredAt, list.Status) = (Now, AllocateProductionOrderStatus.Delivered);
        }
    }

    /// <summary>Tab 3: waybills, newest first, with dispatch and proof of delivery.</summary>
    public async Task<Paginateable<IEnumerable<ShipmentWaybillDto>>> Waybills(Guid? customerId, int page, int pageSize, string search)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var query = context.ShipmentWaybills.AsNoTracking().Where(item => customerId == null || item.LoadingRecord.CustomerId == customerId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(item => item.Code.ToLower().Contains(term) || item.LoadingRecord.Code.ToLower().Contains(term) || item.LoadingRecord.Customer.Name.ToLower().Contains(term));
        }
        var result = await Page(query.OrderByDescending(item => item.IssuedAt).Select(item => new ShipmentWaybillDto
        {
            Id = item.Id, Code = item.Code, LoadingRecordCode = item.LoadingRecord.Code, CommercialTransactionCode = item.LoadingRecord.CommercialTransaction.Code,
            CustomerName = item.LoadingRecord.Customer.Name, CustomerAddress = item.LoadingRecord.Customer.ShippingAddress ?? item.LoadingRecord.Customer.Address,
            DeliveryMethod = item.DeliveryMethod, Status = item.Status, ShipmentStatus = item.ShipmentStatus,
            Vehicle = item.LoadingRecord.Vehicle, ContainerReference = item.LoadingRecord.ContainerReference,
            DriverName = item.LoadingRecord.DriverName, DriverPhone = item.LoadingRecord.DriverPhone,
            IssuedAt = item.IssuedAt, DispatchedAt = item.DispatchedAt, PodReference = item.PodReference, ReceivedBy = item.ReceivedBy, DeliveryNotes = item.DeliveryNotes,
            TotalLoaded = item.Lines.Sum(line => line.LoadedPacks), TotalDelivered = item.Lines.Sum(line => line.DeliveredPacks ?? 0),
            Lines = item.Lines.OrderBy(line => line.LoadingRecordLine.AllocateProductionOrder.Code).Select(line => new ShipmentWaybillLineDto
            {
                Id = line.Id, PackingListCode = line.LoadingRecordLine.AllocateProductionOrder.Code, ProductId = line.LoadingRecordLine.ProductId,
                ProductName = line.LoadingRecordLine.Product.Name, PackingStyle = line.LoadingRecordLine.ProductPacking.Name,
                PacksPerShipper = line.LoadingRecordLine.ProductPacking.PackPerShipper,
                BatchNumber = line.LoadingRecordLine.FinishedGoodsTransferNote.BatchManufacturingRecord.BatchNumber,
                ManufacturingDate = line.LoadingRecordLine.FinishedGoodsTransferNote.BatchManufacturingRecord.ManufacturingDate,
                ExpiryDate = line.LoadingRecordLine.FinishedGoodsTransferNote.BatchManufacturingRecord.ExpiryDate,
                LoadedPacks = line.LoadedPacks, DeliveredPacks = line.DeliveredPacks,
            }).ToList(),
        }), page, pageSize);
        var rows = result.Data.ToList();
        var signers = await DocumentSigners.OfWaybills(context, rows.Select(row => row.Id).ToList());
        foreach (var row in rows) row.Signers = signers.GetValueOrDefault(row.Id, []);
        result.Data = rows;
        return result;
    }
}
