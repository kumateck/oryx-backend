using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.FinishedGoods;
using Microsoft.EntityFrameworkCore;
using static APP.Services.FinanceLedger.FinanceDailyReading;

namespace APP.Services.FinanceLedger;

/// <summary>Finished goods, sales and credits.</summary>
internal sealed partial class FinanceDailyMapping
{
    private sealed record Note(Guid Id, string Number, Guid RecordId, Guid ProductionId, FinishedGoodsRepackagingSource? Repackaged);

    private async Task<Note> Transfer(Guid id) => await db.FinishedGoodsTransferNotes.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.Id == id)
        .Select(item => new Note(item.Id, item.TransferNoteNumber, item.BatchManufacturingRecordId, item.BatchManufacturingRecord.ProductionScheduleProductId, item.RepackagingId == null ? null : item.Repackaging.Source))
        .FirstOrDefaultAsync() ?? throw new FinanceDailyWait("The transfer note was not found.");

    private async Task<FinanceDailyReading> GoodsMoved()
    {
        var note = await Transfer(fact.SubjectId ?? Guid.Empty);
        var run = await Production(note.ProductionId);
        decimal change = fact.Says.Quantity ?? 0;
        var type = fact.Says.Status;
        // Packs damaged at receipt were never stock, so they are output when they come back. Others were stock already.
        if (type == "FgReceipt" && note.Repackaged is FinishedGoodsRepackagingSource.Loading or FinishedGoodsRepackagingSource.Warehouse)
            return Nothing("These packs were repackaged. They are already in finished stock.");
        if (change > 0 && type is "FgReceipt" or "FgReceiptAdjustment" && await Output(note, run, change) is { } output) return Send(output);
        return Send(await Correction($"goods-moved:{fact.SourceId}", run.Number, $"{run.Product}, batch {run.Number}, note {note.Number}", change, At(Made(run, Math.Abs(change)))));
    }

    private static FinanceEventLot At(FinanceEventLot lot) { lot.Place = FinanceAccountRole.FinishedStock; return lot; }

    private async Task<FinanceDailyReading> GoodsDestroyed()
    {
        var run = await Production((await Transfer(fact.SubjectId ?? Guid.Empty)).ProductionId);
        var made = Fact(FinanceEventType.StockWrittenOff, $"goods-destroyed:{fact.Id}", fact.Reference, $"{run.Product}, batch {run.Number}, destroyed");
        made.Stock = new() { Lots = [At(Made(run, fact.Says.Quantity ?? 0))] };
        return Send(made);
    }

    /// <summary>An output of a batch, or null when the batch already gave its last one: then the goods are simply found.</summary>
    private async Task<FinanceEvent> Output(Note note, Run run, decimal quantity)
    {
        var notes = await db.FinishedGoodsTransferNotes.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes()
            .Where(item => item.BatchManufacturingRecordId == note.RecordId && item.DeletedAt == null && (item.RepackagingId == null || item.Repackaging.Source == FinishedGoodsRepackagingSource.Receipt))
            .Select(item => new { item.Id, item.TotalQuantity, item.IsApproved, item.IsFulfilled, Returned = item.ReturnedAt != null, Again = item.RepackagingId != null }).ToListAsync();
        var ids = notes.Select(item => (Guid?)item.Id).ToList();
        var earlier = (await db.FinanceDailyFacts.AsNoTracking().Where(item => item.CompanyId == fact.CompanyId && item.Kind == FinanceDailyKind.GoodsMoved && ids.Contains(item.SubjectId) && item.CreatedAt < fact.CreatedAt)
            .Select(item => new { item.Status, item.Facts, item.Says }).ToListAsync());
        if (earlier.Any(item => item.Status == FinanceDailyStatus.Waiting && item.Says.Status == "FgReceipt")) throw new FinanceDailyWait($"An earlier receipt of {run.Number} is not read yet.");
        var keys = earlier.SelectMany(item => item.Facts).ToList();
        var outputs = (await db.FinanceEvents.AsNoTracking().Where(item => item.CompanyId == fact.CompanyId && keys.Contains(item.SourceKey) && item.Type == FinanceEventType.BatchCompleted && item.Status != FinanceEventStatus.Dismissed)
            .Select(item => item.Stock).ToListAsync());
        if (outputs.Any(item => !item.MoreToCome)) return null;

        // Still to come: sent and not received, packed and not sent, set aside at receipt and not sent again, or received since.
        var sent = notes.Where(item => !item.Returned).ToList();
        var toCome = sent.Where(item => !item.IsApproved).Sum(item => item.TotalQuantity);
        if (!sent.Any(item => item.IsFulfilled && !item.Again))
        {
            var packed = await db.FinalPackings.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.ProductionScheduleProductId == run.Id && item.DeletedAt == null)
                .OrderByDescending(item => item.CreatedAt).Select(item => item.TotalQuantityPacked).FirstOrDefaultAsync();
            toCome += Math.Max(0, packed - sent.Where(item => !item.Again).Sum(item => item.TotalQuantity));
        }
        var aside = await db.FinishedGoodsRepackagings.AsNoTracking().Where(item => item.BatchManufacturingRecordId == note.RecordId && item.Source == FinishedGoodsRepackagingSource.Receipt)
            .SumAsync(item => item.DamagedQuantity + item.NoLabelQuantity);
        toCome += Math.Max(0, aside - sent.Where(item => item.Again).Sum(item => item.TotalQuantity));
        toCome += (await db.FinanceDailyFacts.AsNoTracking().Where(item => item.CompanyId == fact.CompanyId && item.Kind == FinanceDailyKind.GoodsMoved && ids.Contains(item.SubjectId) && item.CreatedAt > fact.CreatedAt)
            .Select(item => item.Says).ToListAsync()).Where(item => item.Status == "FgReceipt").Sum(item => item.Quantity ?? 0);

        var made = Fact(FinanceEventType.BatchCompleted, $"goods-moved:{fact.SourceId}", note.Number, $"{run.Product}, batch {run.Number}, received into finished stock");
        made.Stock = new() { Batch = Made(run, quantity), MoreToCome = toCome > 0, ExpectedQuantity = toCome > 0 ? outputs.Sum(item => item.Batch.Quantity) + quantity + toCome : null };
        return made;
    }

    // ---- Sales ----

    private sealed record Sold(Guid ListId, Guid NoteId, decimal Yield, decimal Packs, decimal PackPrice, Guid Currency);

    private async Task<FinanceDailyReading> ListDelivered()
    {
        if (fact.Says.Lines.All(line => line.Quantity == 0)) return Nothing("The customer accepted nothing.");
        var list = await db.AllocateProductionOrders.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().FirstOrDefaultAsync(item => item.Id == fact.SourceId) ?? throw new FinanceDailyWait("The packing list was not found.");
        var invoice = await db.Invoices.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.ProformaInvoice.AllocateProductionOrderId == list.Id && !item.Voided && item.DeletedAt == null)
            .Select(item => new { item.Code, item.CustomerId, Customer = item.Customer.Name, item.DueDate, item.ProformaInvoiceId }).FirstOrDefaultAsync() ?? throw new FinanceDailyWait($"There is no invoice for packing list {list.Code} yet.");
        var prices = await db.ProformaInvoiceProducts.AsNoTracking().IgnoreQueryFilters().Where(item => item.ProformaInvoiceId == invoice.ProformaInvoiceId && item.DeletedAt == null)
            .Select(item => new { item.ProductId, item.ProductPackingId, item.UnitPrice, item.PriceCurrencyId }).ToListAsync();
        var sold = new List<Sold>();
        foreach (var line in fact.Says.Lines.Where(line => line.Quantity > 0))
        {
            var from = list.Products.SelectMany(product => product.FulfilledQuantities.Where(item => item.FinishedGoodsTransferNoteId == line.Id).Select(item => (Product: product, Taken: item))).ToList();
            var yield = from.Sum(item => item.Taken.YieldQuantity);
            if (yield <= 0) return Person("The packing list does not hold these goods in base units. Reconcile it, then try again.");
            foreach (var (product, taken) in from)
            {
                var price = prices.FirstOrDefault(item => item.ProductId == product.ProductId && item.ProductPackingId == product.ProductPackingId) ?? prices.FirstOrDefault(item => item.ProductId == product.ProductId && item.ProductPackingId is null);
                if (price is not { UnitPrice: { } each, PriceCurrencyId: { } currency }) throw new FinanceDailyWait($"Invoice {invoice.Code} has no price for some of the goods.");
                var part = FinanceStockCosting.Share(line.Quantity, taken.YieldQuantity, yield);
                sold.Add(new(list.Id, line.Id, part, FinanceStockCosting.Share(taken.Quantity, part, taken.YieldQuantity), each, currency));
            }
        }
        return Send(await Sales(sold, invoice.Code, invoice.CustomerId, invoice.Customer, invoice.DueDate is { } due ? DateOnly.FromDateTime(due) : null, _ => ""));
    }

    private async Task<FinanceDailyReading> WaybillDelivered()
    {
        var before = await db.FinanceDailyFacts.AsNoTracking().Where(item => item.CompanyId == fact.CompanyId && item.Kind == FinanceDailyKind.WaybillDelivered && item.SourceId == fact.SourceId && item.CreatedAt < fact.CreatedAt)
            .OrderByDescending(item => item.CreatedAt).Select(item => item.Says).ToListAsync();
        var known = before.FirstOrDefault()?.Lines.ToDictionary(line => line.Id, line => line.Quantity) ?? [];
        var more = fact.Says.Lines.Select(line => (line.Id, Packs: line.Quantity - known.GetValueOrDefault(line.Id))).Where(line => line.Packs != 0).ToList();
        if (more.Count == 0) return Nothing(before.Count == 0 ? "Nothing was delivered yet." : "The delivered quantities did not change.");
        if (more.Any(line => line.Packs < 0)) return Person("The proof of delivery was corrected to less than before. Correct the sale that was recorded.");
        var ids = more.Select(line => line.Id).ToList();
        var lines = await db.ShipmentWaybillLines.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => ids.Contains(item.Id))
            .Select(item => new { item.Id, item.LoadingRecordLine.AllocateProductionOrderId, item.LoadingRecordLine.ProductId, item.LoadingRecordLine.ProductPackingId, item.LoadingRecordLine.FinishedGoodsTransferNoteId,
                item.LoadingRecordLine.UnitsPerPack, item.LoadingRecordLine.LoadingRecord.CommercialTransactionId }).ToListAsync();
        var deal = lines.FirstOrDefault()?.CommercialTransactionId ?? throw new FinanceDailyWait("The waybill was not found.");
        var transaction = await db.CommercialTransactions.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.Id == deal)
            .Select(item => new { item.Code, item.InvoiceCode, item.CustomerId, Customer = item.Customer.Name, Days = item.Customer.TermsOfPayment.DueDays }).SingleAsync();
        if (string.IsNullOrWhiteSpace(transaction.InvoiceCode)) throw new FinanceDailyWait($"There is no invoice for {transaction.Code} yet.");
        var prices = await db.CommercialTransactionLines.AsNoTracking().Where(item => item.CommercialTransactionId == deal).ToListAsync();
        var sold = new List<Sold>();
        foreach (var line in more)
        {
            var loaded = lines.Single(item => item.Id == line.Id);
            var price = prices.FirstOrDefault(item => item.AllocateProductionOrderId == loaded.AllocateProductionOrderId && item.ProductId == loaded.ProductId && item.ProductPackingId == loaded.ProductPackingId)
                ?? prices.FirstOrDefault(item => item.ProductId == loaded.ProductId && item.ProductPackingId == loaded.ProductPackingId) ?? throw new FinanceDailyWait($"{transaction.Code} has no price for some of the goods.");
            // The amount of a line already has its discount taken off.
            sold.Add(new(loaded.AllocateProductionOrderId, loaded.FinishedGoodsTransferNoteId, line.Packs * loaded.UnitsPerPack, line.Packs, price.Quantity > 0 ? price.Amount / price.Quantity : price.UnitPrice, price.CurrencyId));
        }
        return Send(await Sales(sold, transaction.InvoiceCode, transaction.CustomerId, transaction.Customer, transaction.Days is { } days ? fact.Date.AddDays(days) : null, _ => $"{fact.SourceId}:{before.Count + 1}:"));
    }

    /// <summary>One sale for each packing list and currency: the goods leave stock with the money they bring.</summary>
    private async Task<FinanceEvent[]> Sales(List<Sold> sold, string invoice, Guid customer, string name, DateOnly? due, Func<Guid, string> part)
    {
        var runs = new Dictionary<Guid, Run>();
        foreach (var note in sold.Select(item => item.NoteId).Distinct()) runs[note] = await Production((await Transfer(note)).ProductionId);
        return [.. sold.GroupBy(item => (item.ListId, item.Currency)).Select(group =>
        {
            var made = Fact(FinanceEventType.GoodsDelivered, $"{FinanceDailyKeys.Delivery(group.Key.ListId)}{part(group.Key.ListId)}{group.Key.Currency}", invoice, $"Goods delivered to {name}, invoice {invoice}");
            var amount = Money(group.Sum(item => item.Packs * item.PackPrice));
            (made.Amounts, made.PartyKey, made.PartyName, made.DueDate) = (amount == 0 ? [] : Value(amount, group.Key.Currency, "sales"), FinanceDailyKeys.Customer(customer), Cut(name, 200), due);
            var batches = group.GroupBy(item => runs[item.NoteId]).Select(own => (Run: own.Key, Yield: own.Sum(item => item.Yield), Price: own.Sum(item => item.Packs * item.PackPrice))).ToList();
            // What each batch brought, so that the profit of a batch is its own.
            var brought = amount == 0 ? null : FinanceStockCosting.Split(amount, batches.Select(item => item.Price).ToList(), 2);
            made.Stock = new() { Lots = [.. batches.Select((item, index) => { var lot = Made(item.Run, item.Yield); lot.Amount = brought?[index]; return lot; })] };
            return made;
        })];
    }

    /// <summary>What a short or damaged delivery lost, once a person says so.</summary>
    internal async Task<FinanceEvent> LostInDelivery()
    {
        var lots = new List<FinanceEventLot>();
        foreach (var line in fact.Says.Lines) lots.Add(At(Made(await Production((await Transfer(line.Id)).ProductionId), line.Quantity)));
        var made = Fact(FinanceEventType.StockWrittenOff, $"delivery-short:{fact.Id}", fact.Reference, $"Goods of {fact.Reference} that did not reach the customer");
        made.Stock = new() { Lots = [.. lots.GroupBy(lot => lot.Key).Select(group => { group.First().Quantity = group.Sum(lot => lot.Quantity); return group.First(); })] };
        return made;
    }

    /// <summary>
    /// A credit note takes back revenue and what the customer owes. The cost stays with the sale: returned packs do not go back
    /// into stock that can be sold.
    /// </summary>
    private async Task<FinanceDailyReading> CreditApproved()
    {
        var note = await db.CreditNotes.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.Id == fact.SourceId)
            .Select(item => new { item.Number, item.CustomerId, item.CustomerName, item.CurrencyId, item.TotalAmount, Lists = item.Lines.Select(line => line.AllocateProductionOrderId).ToList() }).FirstOrDefaultAsync() ?? throw new FinanceDailyWait("The credit note was not found.");
        if (Money(note.TotalAmount) <= 0) return Nothing("The credit note has no value.");
        if (note.CurrencyId is not { } currency) return Person("The credit note has no currency.");
        var made = Fact(FinanceEventType.CustomerCredited, FinanceDailyKeys.CreditNote(fact.SourceId), note.Number, $"Credit note {note.Number} for {note.CustomerName}");
        (made.Amounts, made.PartyKey, made.PartyName) = (Value(Money(note.TotalAmount), currency), FinanceDailyKeys.Customer(note.CustomerId), Cut(note.CustomerName, 200));
        made.Settles = await Deliveries(db, fact.CompanyId, note.Lists.Distinct(), currency);
        return Send(made);
    }

    private async Task<FinanceDailyReading> CreditCancelled()
    {
        var key = FinanceDailyKeys.CreditNote(fact.SourceId);
        var credit = await db.FinanceEvents.AsNoTracking().FirstOrDefaultAsync(item => item.CompanyId == fact.CompanyId && item.SourceKey == key && item.Status != FinanceEventStatus.Dismissed);
        if (credit is null) return Nothing("Finance had not recorded this credit note.");
        var made = Fact(FinanceEventType.CustomerCreditCancelled, key + ":cancelled", credit.Reference, $"Cancelled: {credit.Description}");
        (made.Amounts, made.PartyKey, made.PartyName) = (credit.Amounts, credit.PartyKey, credit.PartyName);
        return Send(made);
    }

    /// <summary>The sales of these packing lists, as documents a payment or a credit is for.</summary>
    internal static async Task<List<FinanceEventSettles>> Deliveries(INFRASTRUCTURE.Context.ApplicationDbContext db, Guid company, IEnumerable<Guid> lists, Guid currency)
    {
        var settles = new List<FinanceEventSettles>();
        foreach (var list in lists)
        {
            string start = FinanceDailyKeys.Delivery(list), end = $":{currency}";
            settles.AddRange((await db.FinanceEvents.AsNoTracking().Where(item => item.CompanyId == company && item.Type == FinanceEventType.GoodsDelivered && item.SourceKey.StartsWith(start) && item.SourceKey.EndsWith(end) && item.Status != FinanceEventStatus.Dismissed)
                .OrderBy(item => item.Date).ThenBy(item => item.CreatedAt).ToListAsync()).Where(item => item.Amounts.Count > 0).Select(item => new FinanceEventSettles { SourceKey = item.SourceKey }));
        }
        return settles;
    }
}
