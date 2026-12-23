using APP.Utils;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.FinishedGoods;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.Users;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinishedGoods;

public sealed partial class FinishedGoodsExceptions
{
    private const int BatchChoices = 20;

    /// <summary>Batches the store has received, by batch number.</summary>
    public async Task<List<ExceptionBatchDto>> Batches(string search)
    {
        if (string.IsNullOrWhiteSpace(search)) return [];
        using var allProducts = db.SeeProductsOfAllDepartments();
        var term = search.Trim().ToLower();
        var batches = await BatchDetails.Where(item => item.BatchNumber.ToLower().Contains(term)
                && db.FinishedGoodsTransferNotes.Any(note => note.BatchManufacturingRecordId == item.Id && note.IsApproved))
            .OrderBy(item => item.BatchNumber.Length).ThenBy(item => item.BatchNumber).ThenBy(item => item.Id).Take(BatchChoices).ToListAsync();
        var recalls = await Recalls(batches.Select(item => item.Id).ToList());
        return batches.Select(item => Fill(new ExceptionBatchDto(), item, recalls.GetValueOrDefault(item.Id))).ToList();
    }

    /// <summary>Everything about one batch: stock, consignments, who has it, exceptions and customer transfers.</summary>
    public async Task<Result<ExceptionBatchHistoryDto>> History(Guid batchId)
    {
        using var allProducts = db.SeeProductsOfAllDepartments();
        var batch = await BatchDetails.FirstOrDefaultAsync(item => item.Id == batchId);
        if (batch is null) return Error.NotFound("Exception.Batch", "The batch was not found.");
        var notes = await CustomerHoldings.Notes(db).AsNoTracking().Where(item => item.BatchManufacturingRecordId == batchId && item.IsApproved).OrderBy(item => item.CreatedAt).ToListAsync();
        var byId = notes.ToDictionary(item => item.Id);
        var consignments = await CustomerHoldings.Consignments(db, byId.Keys);
        var holdings = await CustomerHoldings.Load(db, byId.Keys, consignments);
        var customers = await Customers(holdings.Select(item => item.CustomerId).ToList());
        var listIds = consignments.Select(item => item.PackingListId).Distinct().ToList();
        var lists = await db.AllocateProductionOrders.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Where(item => listIds.Contains(item.Id))
            .Select(item => new { item.Id, item.Code }).ToDictionaryAsync(item => item.Id, item => item.Code);
        var invoices = await Invoices(listIds);
        foreach (var row in consignments)
        {
            var note = byId[row.FinishedGoodsTransferNoteId];
            (row.CustomerName, row.PackingListCode, row.InvoiceNumber) = (customers.GetValueOrDefault(row.CustomerId), lists.GetValueOrDefault(row.PackingListId), invoices.GetValueOrDefault(row.PackingListId));
            (row.PackingStyle, row.PacksPerShipper) = (CustomerHoldings.Style(note), Shipper(note));
        }
        var history = Fill(new ExceptionBatchHistoryDto
        {
            Stocks = notes.Select(note =>
            {
                var units = FinishedGoodsUnits.UnitsPerPack(note);
                decimal Packs(decimal quantity) => units is > 0 ? quantity / units.Value : 0;
                return new BatchStockDto
                {
                    FinishedGoodsTransferNoteId = note.Id, TransferNoteNumber = note.TransferNoteNumber, PackingStyle = CustomerHoldings.Style(note), PacksPerShipper = Shipper(note),
                    ReceivedPacks = Packs(note.QuantityReceived), FreePacks = decimal.Truncate(Packs(note.RemainingQuantity)), ReservedPacks = Packs(note.ReservedQuantity), RestrictedPacks = Packs(note.QuarantinedReturnQuantity),
                };
            }).ToList(),
            Consignments = consignments.OrderByDescending(item => item.DispatchedAt).ToList(),
            Holdings = holdings.Select(item => Describe(item, byId[item.NoteId], customers)).OrderBy(item => item.CustomerName, StringComparer.Ordinal).ToList(),
            Exceptions = await Describe(await db.FinishedGoodsExceptions.AsNoTracking().Where(item => item.BatchManufacturingRecordId == batchId).OrderByDescending(item => item.CreatedAt).ToListAsync()),
            Transfers = await CustomerStockTransfers.Describe(db, db.CustomerStockTransfers.Where(item => item.BatchManufacturingRecordId == batchId).OrderByDescending(item => item.TransferredAt)),
        }, batch, (await Recalls([batchId])).GetValueOrDefault(batchId));
        return history;
    }

    /// <summary>The records, newest first. `open` keeps those with packs still on site (true) or finished and cancelled ones (false).</summary>
    public async Task<Paginateable<IEnumerable<FinishedGoodsExceptionDto>>> List(FinishedGoodsExceptionType? type, bool? open, int page, int pageSize, string search)
    {
        using var allProducts = db.SeeProductsOfAllDepartments();
        var query = db.FinishedGoodsExceptions.AsNoTracking();
        if (type.HasValue) query = query.Where(item => item.Type == type);
        if (open == true) query = query.Where(item => item.CancelledAt == null && item.Packs > item.SentBackPacks + item.DestroyedPacks + item.ReturnedToDepartmentPacks);
        if (open == false) query = query.Where(item => item.CancelledAt != null || item.Packs <= item.SentBackPacks + item.DestroyedPacks + item.ReturnedToDepartmentPacks);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(item => item.Code.ToLower().Contains(term) || item.BatchManufacturingRecord.BatchNumber.ToLower().Contains(term) || item.Customer.Name.ToLower().Contains(term)
                || item.OriginalWaybill.ToLower().Contains(term) || item.BatchManufacturingRecord.ProductionScheduleProduct.Product.Name.ToLower().Contains(term));
        }
        (page, pageSize) = (Math.Max(1, page), Math.Clamp(pageSize, 1, 100));
        var total = await query.CountAsync();
        return Paged(await Describe(await query.OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync()), total, page, pageSize);
    }

    public async Task<Result<FinishedGoodsExceptionDto>> Get(Guid id)
    {
        using var allProducts = db.SeeProductsOfAllDepartments();
        var record = await db.FinishedGoodsExceptions.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
        return record is null ? Missing : (await Describe([record])).Single();
    }

    /// <summary>A customer's packs ready to go back, to load together.</summary>
    public async Task<List<FinishedGoodsExceptionDto>> Ready(Guid customerId)
    {
        using var allProducts = db.SeeProductsOfAllDepartments();
        return await Describe(await db.FinishedGoodsExceptions.AsNoTracking().Where(item => item.CustomerId == customerId && item.CancelledAt == null && item.ReadyPacks > 0).OrderBy(item => item.CreatedAt).ToListAsync());
    }

    private async Task<List<FinishedGoodsExceptionDto>> Describe(IReadOnlyCollection<FinishedGoodsException> records)
    {
        if (records.Count == 0) return [];
        var ids = records.Select(item => item.Id).ToList();
        var noteIds = records.Select(item => item.FinishedGoodsTransferNoteId).Distinct().ToList();
        var notes = await CustomerHoldings.Notes(db).AsNoTracking().Where(item => noteIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id);
        var customers = await Customers(records.Select(item => item.CustomerId).OfType<Guid>().ToList());
        var listIds = records.Select(item => item.AllocateProductionOrderId).OfType<Guid>().Distinct().ToList();
        var lists = await db.AllocateProductionOrders.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Where(item => listIds.Contains(item.Id)).Select(item => new { item.Id, item.Code }).ToDictionaryAsync(item => item.Id, item => item.Code);
        var recalls = await Recalls(records.Select(item => item.BatchManufacturingRecordId).Distinct().ToList());
        var makers = records.Select(item => item.CreatedById).OfType<Guid>().Distinct().ToList();
        var people = await db.Users.IgnoreQueryFilters().AsNoTracking().Where(item => makers.Contains(item.Id)).ToDictionaryAsync(item => item.Id, Name);
        var work = (await db.FinishedGoodsRepackagings.IgnoreAutoIncludes().AsNoTracking().Where(item => item.FinishedGoodsExceptionId != null && ids.Contains(item.FinishedGoodsExceptionId.Value)).OrderBy(item => item.CreatedAt).ToListAsync())
            .ToLookup(item => item.FinishedGoodsExceptionId);
        var shipments = (await db.ReturnedGoodsShipmentLines.AsNoTracking().Where(line => ids.Contains(line.FinishedGoodsExceptionId) && line.ReturnedGoodsShipment.DeletedAt == null).OrderBy(line => line.ReturnedGoodsShipment.LoadedAt)
            .Select(line => new { line.FinishedGoodsExceptionId, line.Packs, line.ReturnedGoodsShipment.Id, line.ReturnedGoodsShipment.WaybillCode, line.ReturnedGoodsShipment.Status }).ToListAsync()).ToLookup(line => line.FinishedGoodsExceptionId);
        return records.Select(item =>
        {
            var note = notes.GetValueOrDefault(item.FinishedGoodsTransferNoteId);
            var batch = note?.BatchManufacturingRecord;
            var product = batch?.ProductionScheduleProduct?.Product;
            return new FinishedGoodsExceptionDto
            {
                Id = item.Id, Code = item.Code, Type = item.Type, Status = StatusOf(item), BatchManufacturingRecordId = item.BatchManufacturingRecordId, BatchNumber = batch?.BatchNumber, ProductName = product?.Name,
                PackingStyle = CustomerHoldings.Style(note), PacksPerShipper = Shipper(note), DepartmentName = product?.Department?.Name, CustomerId = item.CustomerId,
                CustomerName = item.CustomerId is { } customer ? customers.GetValueOrDefault(customer) : null, PackingListCode = item.AllocateProductionOrderId is { } list ? lists.GetValueOrDefault(list) : null,
                OriginalWaybill = item.OriginalWaybill, Recalled = recalls.ContainsKey(item.BatchManufacturingRecordId), Packs = item.Packs, RestrictedPacks = item.RestrictedPacks, WithDepartmentPacks = item.WithDepartmentPacks,
                ReadyPacks = item.ReadyPacks, LoadedPacks = item.LoadedPacks, SentBackPacks = item.SentBackPacks, DestroyedPacks = item.DestroyedPacks, ReturnedToDepartmentPacks = item.ReturnedToDepartmentPacks,
                Reason = item.Reason, Notes = item.Notes, DestructionEvidence = item.DestructionEvidence, DestroyedAt = item.DestroyedAt, CancellationReason = item.CancellationReason, CreatedAt = item.CreatedAt,
                CreatedByName = item.CreatedById is { } maker ? people.GetValueOrDefault(maker) : null,
                Repackagings = work[item.Id].Select(row => new ExceptionRepackagingDto
                {
                    Id = row.Id, Code = row.Code, Rework = row.Rework, Packs = row.Quantity / row.UnitsPerPack, CreatedAt = row.CreatedAt, CompletedAt = row.CompletedAt,
                    RepackedPacks = row.CompletedAt.HasValue ? row.RepackedQuantity / row.UnitsPerPack : null,
                }).ToList(),
                Shipments = shipments[item.Id].Select(row => new ExceptionShipmentDto { Id = row.Id, WaybillCode = row.WaybillCode, Status = row.Status, Packs = row.Packs }).ToList(),
            };
        }).ToList();
    }

    private static FinishedGoodsExceptionStatus StatusOf(FinishedGoodsException item) => item.CancelledAt.HasValue ? FinishedGoodsExceptionStatus.Cancelled
        : item.RestrictedPacks > 0 ? FinishedGoodsExceptionStatus.Restricted : item.WithDepartmentPacks > 0 ? FinishedGoodsExceptionStatus.WithDepartment
        : item.ReadyPacks > 0 ? FinishedGoodsExceptionStatus.ReadyToSendBack : item.LoadedPacks > 0 ? FinishedGoodsExceptionStatus.Loaded : FinishedGoodsExceptionStatus.Closed;

    private IQueryable<BatchManufacturingRecord> BatchDetails => db.BatchManufacturingRecords.IgnoreAutoIncludes().AsNoTracking()
        .Include(item => item.ProductionScheduleProduct).ThenInclude(item => item.Product).ThenInclude(item => item.Department);

    private static T Fill<T>(T row, BatchManufacturingRecord batch, FinishedGoodsRecall recall) where T : ExceptionBatchDto
    {
        var product = batch.ProductionScheduleProduct?.Product;
        (row.BatchManufacturingRecordId, row.BatchNumber, row.ManufacturingDate, row.ExpiryDate, row.Status) = (batch.Id, batch.BatchNumber, batch.ManufacturingDate, batch.ExpiryDate, batch.Status);
        (row.ProductId, row.ProductName, row.ProductCode, row.DepartmentName) = (product?.Id ?? Guid.Empty, product?.Name, product?.Code, product?.Department?.Name);
        (row.RecallCode, row.RecallOpen) = (recall?.Code, recall is { Closed: false });
        return row;
    }

    private Task<Dictionary<Guid, FinishedGoodsRecall>> Recalls(List<Guid> batchIds) => db.FinishedGoodsRecalls.IgnoreAutoIncludes().AsNoTracking().Where(item => batchIds.Contains(item.BatchManufacturingRecordId))
        .ToDictionaryAsync(item => item.BatchManufacturingRecordId);

    private Task<Dictionary<Guid, string>> Customers(List<Guid> ids) => db.Customers.IgnoreQueryFilters().AsNoTracking().Where(item => ids.Contains(item.Id))
        .Select(item => new { item.Id, item.Name }).ToDictionaryAsync(item => item.Id, item => item.Name);

    /// <summary>The invoice each packing list was sold on: its commercial transaction's, or the invoice of the earlier proforma route.</summary>
    private async Task<Dictionary<Guid, string>> Invoices(List<Guid> listIds)
    {
        var numbers = (await db.CommercialTransactionLines.AsNoTracking().Where(line => listIds.Contains(line.AllocateProductionOrderId) && line.CommercialTransaction.Status == CommercialTransactionStatus.Approved
                && line.CommercialTransaction.InvoiceCode != null).Select(line => new { line.AllocateProductionOrderId, line.CommercialTransaction.InvoiceCode }).Distinct().ToListAsync())
            .GroupBy(line => line.AllocateProductionOrderId).ToDictionary(group => group.Key, group => group.First().InvoiceCode);
        var earlier = await db.Invoices.IgnoreAutoIncludes().AsNoTracking().Where(item => !item.Voided && listIds.Contains(item.ProformaInvoice.AllocateProductionOrderId))
            .OrderBy(item => item.CreatedAt).Select(item => new { item.ProformaInvoice.AllocateProductionOrderId, item.Code }).ToListAsync();
        foreach (var invoice in earlier) numbers.TryAdd(invoice.AllocateProductionOrderId, invoice.Code);
        return numbers;
    }

    internal static CustomerHoldingDto Describe(CustomerHoldings.Holding item, FinishedGoodsTransferNote note, IReadOnlyDictionary<Guid, string> customers) => new()
    {
        BatchManufacturingRecordId = note.BatchManufacturingRecordId, BatchNumber = note.BatchManufacturingRecord?.BatchNumber, ExpiryDate = note.BatchManufacturingRecord?.ExpiryDate,
        ProductName = note.BatchManufacturingRecord?.ProductionScheduleProduct?.Product?.Name, FinishedGoodsTransferNoteId = note.Id, PackingStyle = CustomerHoldings.Style(note), PacksPerShipper = Shipper(note),
        CustomerId = item.CustomerId, CustomerName = customers.GetValueOrDefault(item.CustomerId), DispatchedPacks = item.Dispatched, ReturnedPacks = item.Returned, SentBackPacks = item.SentBack,
        TransferredInPacks = item.In, TransferredOutPacks = item.Out, HeldPacks = item.Held, RefusablePacks = item.Refusable,
    };

    internal static decimal? Shipper(FinishedGoodsTransferNote note) => note is not null && FinishedGoodsUnits.PacksPerShipper(note) is > 0 and var size ? size : null;

    private static string Name(User user) => user is null ? null : $"{user.FirstName} {user.LastName}".Trim();

    internal static Paginateable<IEnumerable<T>> Paged<T>(List<T> rows, int total, int page, int pageSize)
    {
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        return new() { Data = rows, PageIndex = page, PageCount = pages, TotalRecordCount = total, NumberOfPagesToShow = pageSize, StartPageIndex = 1, StopPageIndex = pages };
    }
}
