using APP.Repository;
using APP.Services.Reviews;
using APP.Utils;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.Reviews;
using DOMAIN.Entities.Shipping;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Costing;

public sealed partial class CreditNoteService
{
    private sealed record Sent(Guid ListId, Guid NoteId, Guid ProductId, Guid? PackingId, decimal Packs);
    private sealed record Charged(string Number, DateTime At, decimal? Price, Guid? CurrencyId);

    /// <summary>The batches a customer was sent, found by batch number, product or invoice number. The latest invoice comes first.</summary>
    public async Task<Paginateable<IEnumerable<SoldBatchDto>>> SoldBatches(Guid customerId, int page, int pageSize, string search)
    {
        var rows = await Sold(customerId);
        if (!string.IsNullOrWhiteSpace(search))
            rows = rows.Where(row => new[] { row.BatchNumber, row.ProductName, row.InvoiceNumber }
                .Any(text => text?.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase) == true)).ToList();
        rows = rows.Where(row => row.SoldPacks > row.CreditedPacks)
            .OrderByDescending(row => row.InvoicedAt).ThenBy(row => row.ProductName).ThenBy(row => row.BatchNumber).ToList();
        (page, pageSize) = (Math.Max(1, page), Math.Clamp(pageSize, 1, 100));
        return Paged(rows.Skip((page - 1) * pageSize).Take(pageSize).ToList(), rows.Count, page, pageSize);
    }

    private async Task<List<SoldBatchDto>> Sold(Guid customerId)
    {
        using var allProducts = db.SeeProductsOfAllDepartments();
        // Goods sent on a waybill: what the customer confirmed, or what was loaded while the proof of delivery is still to come.
        var onWaybills = await db.ShipmentWaybills.AsNoTracking()
            .Where(item => item.LoadingRecord.CustomerId == customerId && item.Status != ShipmentWaybillStatus.ReadyForDispatch)
            .SelectMany(item => item.Lines).Select(line => new
            {
                line.LoadingRecordLine.AllocateProductionOrderId, line.LoadingRecordLine.FinishedGoodsTransferNoteId, line.LoadingRecordLine.ProductId,
                line.LoadingRecordLine.ProductPackingId, Packs = line.ShipmentWaybill.Status == ShipmentWaybillStatus.Delivered ? line.DeliveredPacks ?? line.LoadedPacks : line.LoadedPacks,
            }).ToListAsync();
        var sent = onWaybills.Select(line => new Sent(line.AllocateProductionOrderId, line.FinishedGoodsTransferNoteId, line.ProductId, line.ProductPackingId, line.Packs)).ToList();
        var loaded = sent.Select(line => line.ListId).Distinct().ToList();
        // Goods dispatched on the packing list itself, before loading records and waybills.
        var lists = await db.AllocateProductionOrders.IgnoreAutoIncludes().AsNoTracking().AsSplitQuery()
            .Include(item => item.Products).ThenInclude(item => item.FulfilledQuantities)
            .Where(item => item.ProductionOrder.CustomerId == customerId && item.DispatchedAt != null && item.CancelledAt == null && !loaded.Contains(item.Id)).ToListAsync();
        sent.AddRange(lists.SelectMany(list => list.Products.SelectMany(product => product.FulfilledQuantities.Select(quantity =>
            new Sent(list.Id, quantity.FinishedGoodsTransferNoteId, product.ProductId, product.ProductPackingId, quantity.Quantity)))));
        sent = sent.GroupBy(line => (line.ListId, line.NoteId))
            .Select(group => group.First() with { Packs = group.Sum(line => line.Packs) }).Where(line => line.Packs > 0).ToList();
        if (sent.Count == 0) return [];

        var listIds = sent.Select(line => line.ListId).Distinct().ToList();
        var noteIds = sent.Select(line => line.NoteId).Distinct().ToList();
        var productIds = sent.Select(line => line.ProductId).Distinct().ToList();
        var packingIds = sent.Select(line => line.PackingId).OfType<Guid>().Distinct().ToList();
        // A product or style deleted since was still sold.
        var batches = await db.FinishedGoodsTransferNotes.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Where(item => noteIds.Contains(item.Id))
            .Select(item => new { item.Id, item.BatchManufacturingRecord.BatchNumber }).ToDictionaryAsync(item => item.Id, item => item.BatchNumber);
        var products = await db.Products.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Where(item => productIds.Contains(item.Id))
            .Select(item => new { item.Id, item.Name }).ToDictionaryAsync(item => item.Id, item => item.Name);
        var styles = await db.Set<DOMAIN.Entities.Products.ProductPacking>().IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Where(item => packingIds.Contains(item.Id))
            .Select(item => new { item.Id, item.Name }).ToDictionaryAsync(item => item.Id, item => item.Name);
        var charged = await Prices(listIds);
        var credited = (await db.CreditNoteLines.AsNoTracking()
                .Where(line => line.Type == CreditNoteType.SalesReturn && listIds.Contains(line.AllocateProductionOrderId)
                    && (line.CreditNote.Status == CreditNoteStatus.AwaitingApproval || line.CreditNote.Status == CreditNoteStatus.Approved))
                .Select(line => new { line.AllocateProductionOrderId, line.FinishedGoodsTransferNoteId, line.Quantity }).ToListAsync())
            .GroupBy(line => (line.AllocateProductionOrderId, line.FinishedGoodsTransferNoteId)).ToDictionary(group => group.Key, group => group.Sum(line => line.Quantity));
        var currencies = await CustomerPricingResolver.CurrencyLabelsAsync(db);
        return sent.Select(line =>
        {
            var invoice = charged.GetValueOrDefault((line.ListId, line.ProductId, line.PackingId));
            return new SoldBatchDto
            {
                PackingListId = line.ListId, TransferNoteId = line.NoteId, ProductId = line.ProductId, ProductPackingId = line.PackingId,
                BatchNumber = batches.GetValueOrDefault(line.NoteId), ProductName = products.GetValueOrDefault(line.ProductId),
                PackingStyle = line.PackingId is { } style ? styles.GetValueOrDefault(style) : null,
                InvoiceNumber = invoice?.Number, InvoicedAt = invoice?.At, UnitPrice = invoice?.Price, CurrencyId = invoice?.CurrencyId,
                Currency = Symbol(currencies, invoice?.CurrencyId), SoldPacks = line.Packs, CreditedPacks = credited.GetValueOrDefault((line.ListId, line.NoteId)),
            };
        }).ToList();
    }

    /// <summary>What each packing list line was invoiced at: on its commercial transaction, or on an invoice of the earlier proforma route.</summary>
    private async Task<Dictionary<(Guid List, Guid Product, Guid? Packing), Charged>> Prices(List<Guid> listIds)
    {
        var prices = new Dictionary<(Guid, Guid, Guid?), Charged>();
        var priced = await db.CommercialTransactionLines.AsNoTracking()
            .Where(line => listIds.Contains(line.AllocateProductionOrderId) && line.CommercialTransaction.Status == CommercialTransactionStatus.Approved
                && line.CommercialTransaction.InvoiceCode != null && line.CommercialTransaction.InvoiceGeneratedAt != null)
            .Select(line => new
            {
                line.AllocateProductionOrderId, line.ProductId, line.ProductPackingId, line.UnitPrice, line.DiscountPercent, line.CurrencyId,
                line.CommercialTransaction.InvoiceCode, At = line.CommercialTransaction.InvoiceGeneratedAt.Value,
            }).ToListAsync();
        foreach (var line in priced)
            prices[(line.AllocateProductionOrderId, line.ProductId, line.ProductPackingId)] =
                new(line.InvoiceCode, line.At, line.UnitPrice * (1 - line.DiscountPercent / 100m), line.CurrencyId);

        var rest = listIds.Except(priced.Select(line => line.AllocateProductionOrderId)).ToList();
        var proformas = await db.ProformaInvoices.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
            .Where(item => item.DeletedAt == null && rest.Contains(item.AllocateProductionOrderId))
            .Select(item => new
            {
                item.Id, item.AllocateProductionOrderId,
                Lines = item.Products.Where(line => line.DeletedAt == null).Select(line => new { line.ProductId, line.ProductPackingId, line.UnitPrice, line.PriceCurrencyId }).ToList(),
            }).ToListAsync();
        var ids = proformas.Select(item => item.Id).ToList();
        var invoices = (await db.Invoices.IgnoreAutoIncludes().AsNoTracking().Where(item => !item.Voided && ids.Contains(item.ProformaInvoiceId))
            .Select(item => new { item.ProformaInvoiceId, item.Code, item.CreatedAt }).ToListAsync()).ToLookup(item => item.ProformaInvoiceId);
        foreach (var proforma in proformas)
            if (invoices[proforma.Id].OrderByDescending(item => item.CreatedAt).FirstOrDefault() is { } invoice)
                foreach (var line in proforma.Lines)
                    prices[(proforma.AllocateProductionOrderId, line.ProductId, line.ProductPackingId)] = new(invoice.Code, invoice.CreatedAt, line.UnitPrice, line.PriceCurrencyId);
        return prices;
    }

    public async Task<Paginateable<IEnumerable<CreditNoteSummaryDto>>> List(CreditNoteStatus? status, Guid? customerId, int page, int pageSize, string search)
    {
        var query = db.CreditNotes.AsNoTracking();
        if (status.HasValue) query = query.Where(item => item.Status == status);
        if (customerId.HasValue) query = query.Where(item => item.CustomerId == customerId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(item => item.Number.ToLower().Contains(term) || item.CustomerName.ToLower().Contains(term) || item.WaybillNumbers.ToLower().Contains(term)
                || item.Lines.Any(line => line.BatchNumber.ToLower().Contains(term) || line.ProductName.ToLower().Contains(term)));
        }
        (page, pageSize) = (Math.Max(1, page), Math.Clamp(pageSize, 1, 100));
        var total = await query.CountAsync();
        var notes = await query.OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Include(item => item.Lines).ToListAsync();
        var people = await People(notes);
        var currencies = await CustomerPricingResolver.CurrencyLabelsAsync(db);
        return Paged(notes.Select(note => Fill(new CreditNoteSummaryDto(), note, people, currencies)).ToList(), total, page, pageSize);
    }

    public async Task<Result<CreditNoteDetailDto>> Get(Guid id)
    {
        var note = await db.CreditNotes.AsNoTracking().Include(item => item.Lines).FirstOrDefaultAsync(item => item.Id == id);
        if (note is null) return Missing;
        var detail = Fill(new CreditNoteDetailDto
        {
            CustomerAddress = note.CustomerAddress, RejectedAt = note.RejectedAt, RejectionReason = note.RejectionReason,
            CancelledAt = note.CancelledAt, CancellationReason = note.CancellationReason,
            Lines = note.Lines.OrderBy(line => line.Order).Select(line => new CreditNoteLineDto
            {
                Id = line.Id, Type = line.Type, Unit = line.Unit, ProductId = line.ProductId, ProductPackingId = line.ProductPackingId, BatchNumber = line.BatchNumber,
                ProductName = line.ProductName, PackingStyle = line.PackingStyle, InvoiceNumber = line.InvoiceNumber, InvoicedAt = line.InvoicedAt,
                Quantity = line.Quantity, UnitPrice = line.UnitPrice, Amount = line.Amount,
            }).ToList(),
            Signers = await DocumentSigners.Resolve(db, [new(DocumentSignerRole.Prepared, note.CreatedById, note.CreatedAt),
                new(DocumentSignerRole.Approved, note.ApprovedById, note.ApprovedAt)]),
        }, note, await People([note]), await CustomerPricingResolver.CurrencyLabelsAsync(db));
        return detail;
    }

    private static T Fill<T>(T row, CreditNote note, Dictionary<Guid, string> people, Dictionary<Guid, DOMAIN.Entities.Currencies.CurrencyDto> currencies) where T : CreditNoteSummaryDto
    {
        (row.Id, row.Number, row.CustomerId, row.CustomerName, row.WaybillNumbers) = (note.Id, note.Number, note.CustomerId, note.CustomerName, note.WaybillNumbers);
        (row.Status, row.TotalAmount, row.CreatedAt, row.ApprovedAt, row.Version) = (note.Status, note.TotalAmount, note.CreatedAt, note.ApprovedAt, note.Version);
        row.Currency = Symbol(currencies, note.CurrencyId);
        row.TotalQuantity = note.Lines.Sum(line => line.Quantity);
        row.CreatedBy = note.CreatedById is { } maker ? people.GetValueOrDefault(maker) : null;
        return row;
    }

    private static string Symbol(Dictionary<Guid, DOMAIN.Entities.Currencies.CurrencyDto> currencies, Guid? id) =>
        CustomerPricingResolver.Label(currencies, id) is { } currency ? string.IsNullOrWhiteSpace(currency.Symbol) ? currency.Name : currency.Symbol : null;

    private async Task<Dictionary<Guid, string>> People(IEnumerable<CreditNote> notes)
    {
        var ids = notes.Select(note => note.CreatedById).OfType<Guid>().Distinct().ToList();
        return await db.Users.IgnoreQueryFilters().AsNoTracking().Where(user => ids.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => (user.FirstName + " " + user.LastName).Trim());
    }

    private static Paginateable<IEnumerable<T>> Paged<T>(List<T> rows, int total, int page, int pageSize)
    {
        var pages = (int)Math.Ceiling(total / (double)pageSize);
        return new() { Data = rows, PageIndex = page, PageCount = pages, TotalRecordCount = total, NumberOfPagesToShow = pageSize, StartPageIndex = 1, StopPageIndex = Math.Max(1, pages) };
    }
}
