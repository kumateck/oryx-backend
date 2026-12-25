using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.Materials.Batch;
using Microsoft.EntityFrameworkCore;
using SHARED;
using static APP.Services.FinanceLedger.FinanceDailyReading;

namespace APP.Services.FinanceLedger;

/// <summary>Supplier invoices and the cost of getting goods here.</summary>
internal sealed partial class FinanceDailyMapping
{
    /// <summary>What an invoice comes to in each currency, from its lines: the total on the invoice is typed by hand.</summary>
    private async Task<Dictionary<Guid, decimal>> InvoiceValue(Guid id)
    {
        var lines = await db.ShipmentInvoiceItems.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.ShipmentInvoiceId == id && item.DeletedAt == null && item.ShipmentInvoice.DeletedAt == null)
            .Select(item => new { item.ReceivedQuantity, item.Price, item.PriceUoM, Unit = item.UoM.Symbol, Material = item.Material.Name, Currency = item.CurrencyId ?? item.ShipmentInvoice.CurrencyId }).ToListAsync();
        var values = new Dictionary<Guid, decimal>();
        foreach (var line in lines.Where(item => item.Price > 0 && item.ReceivedQuantity > 0))
        {
            if (line.Currency is not { } currency) throw new FinanceDailyWait($"The invoice line for {line.Material} has no currency.");
            var unit = string.IsNullOrWhiteSpace(line.PriceUoM) ? line.Unit : line.PriceUoM;
            var quantity = UomConverter.Convert(line.ReceivedQuantity, line.Unit, unit) ?? throw new FinanceDailyWait($"{line.Material} is counted in {line.Unit} but priced per {unit}. Correct the unit on the supplier invoice.");
            values[currency] = values.GetValueOrDefault(currency) + quantity * line.Price;
        }
        return values.ToDictionary(item => item.Key, item => Money(item.Value));
    }

    private async Task<FinanceDailyReading> SupplierInvoiced()
    {
        var invoice = await db.ShipmentInvoices.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.Id == fact.SourceId)
            .Select(item => new { item.Code, item.SupplierId, Supplier = item.Supplier.Name, item.DueDate, item.DeletedAt }).FirstOrDefaultAsync() ?? throw new FinanceDailyWait("The supplier invoice was not found.");
        if (invoice.DeletedAt is not null) return Nothing("The invoice was deleted before finance recorded it.");
        if (invoice.SupplierId is not { } supplier) throw new FinanceDailyWait($"Invoice {invoice.Code} has no supplier.");
        var batches = await Of(fact.SourceId);
        if (await FinanceGroupGoods.Linked(db, fact.CompanyId, batches) is { Count: > 0 } linked)
            return linked.Count == batches.Count ? Nothing("These goods were bought from a company of the group, and the dealing already records what is owed for them.")
                : Person($"Invoice {invoice.Code} also has goods bought from a company of the group, for which the dealing already records what is owed. Enter the rest of the invoice by hand, then close this.");
        var again = await Again([.. batches]);
        var values = await InvoiceValue(fact.SourceId);
        if (values.Values.All(value => value == 0)) return Nothing("The invoice has no value.");
        return Send([.. values.Where(item => item.Value > 0).Select(item =>
        {
            var made = Fact(FinanceEventType.SupplierInvoiced, FinanceDailyKeys.SupplierInvoice(fact.SourceId, item.Key) + again, invoice.Code, $"Invoice {invoice.Code} from {invoice.Supplier}");
            (made.Amounts, made.PartyKey, made.PartyName, made.DueDate) = (Value(item.Value, item.Key), FinanceDailyKeys.Supplier(supplier), Cut(invoice.Supplier, 200), invoice.DueDate is { } due ? DateOnly.FromDateTime(due) : null);
            return made;
        })]);
    }

    private async Task<FinanceDailyReading> SupplierInvoiceChanged()
    {
        var start = $"supplier-invoice:{fact.SourceId}:";
        var kept = await db.FinanceEvents.AsNoTracking().Where(item => item.CompanyId == fact.CompanyId && item.SourceKey.StartsWith(start) && item.Status != FinanceEventStatus.Dismissed)
            .Select(item => new { item.PartyKey, item.Amounts }).ToListAsync();
        if (kept.Count == 0) return Nothing("Finance had not recorded this invoice yet, so the change is already in it.");
        var now = (await InvoiceValue(fact.SourceId)).Where(item => item.Value > 0).ToDictionary(item => item.Key, item => item.Value);
        var recorded = kept.SelectMany(item => item.Amounts).GroupBy(item => item.CurrencyId).ToDictionary(group => group.Key, group => group.Sum(item => item.Amount));
        var supplier = await db.ShipmentInvoices.AsNoTracking().IgnoreQueryFilters().Where(item => item.Id == fact.SourceId).Select(item => item.SupplierId).FirstOrDefaultAsync();
        var same = now.Count == recorded.Count && now.All(item => recorded.GetValueOrDefault(item.Key) == item.Value) && kept.All(item => supplier is { } id && item.PartyKey == FinanceDailyKeys.Supplier(id));
        return same ? Nothing("The change does not affect what is owed.") : Person("The invoice was changed or deleted after finance recorded it. Correct the entry, then close this.");
    }

    // ---- Landed cost ----

    private sealed record Charge(Guid Id, string What, decimal Amount, Guid Currency);

    /// <summary>The received batches of an invoice and how much of a cost each should carry, by the value of its line. Rejected ones carry none, unless all are.</summary>
    private async Task<List<FinanceEventLot>> CostedLots(Guid landedCost, string invoice)
    {
        var lines = await db.LandedCostLines.AsNoTracking().Where(item => item.LandedCostId == landedCost).Select(item => new { item.MaterialId, item.ManufacturerId, item.Unit, item.AmountUsd, item.LandedCost.ShipmentInvoiceId }).ToListAsync();
        if (lines.Count == 0) throw new FinanceDailyWait($"The landed cost of {invoice} has no lines.");
        var source = lines[0].ShipmentInvoiceId;
        var batches = await db.MaterialBatches.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes()
            .Where(item => item.DeletedAt == null && item.GrnId != null && item.Checklist.ShipmentInvoiceId == source && item.TotalQuantity > 0)
            .Select(item => new { item.Id, item.BatchNumber, item.MaterialId, item.Checklist.ManufacturerId, item.TotalQuantity, Unit = item.UoM.Symbol, item.Status }).ToListAsync();
        if (batches.Count == 0) throw new FinanceDailyWait($"No goods of invoice {invoice} are received yet.");
        if (batches.Any(item => item.Status != BatchStatus.Rejected)) batches = batches.Where(item => item.Status != BatchStatus.Rejected).ToList();
        var bought = await FinanceGroupGoods.Linked(db, fact.CompanyId, batches.Select(item => item.Id));
        var lots = new List<FinanceEventLot>();
        foreach (var group in lines.GroupBy(item => (item.MaterialId, item.ManufacturerId, item.Unit)))
        {
            var own = batches.Where(item => item.MaterialId == group.Key.MaterialId && (item.ManufacturerId is null || item.ManufacturerId == group.Key.ManufacturerId))
                .Select(item => (Batch: item, Quantity: UomConverter.Convert(item.TotalQuantity, item.Unit, group.Key.Unit) ?? throw new FinanceDailyWait($"Batch {item.BatchNumber} is counted in {item.Unit} but priced per {group.Key.Unit}."))).ToList();
            var whole = own.Sum(item => item.Quantity);
            var value = group.Sum(item => item.AmountUsd);
            lots.AddRange(own.Select(item => new FinanceEventLot { Key = bought.GetValueOrDefault(item.Batch.Id)?.Key ?? FinanceDailyKeys.MaterialBatch(item.Batch.Id), Number = bought.GetValueOrDefault(item.Batch.Id)?.Number ?? Named(item.Batch.BatchNumber, item.Batch.Id), Amount = Math.Round(FinanceStockCosting.Share(value, item.Quantity, whole), 8) }));
        }
        // One batch can belong to two lines of the same material.
        return lots.GroupBy(item => item.Key).Select(group => new FinanceEventLot { Key = group.Key, Number = group.First().Number, Amount = group.Sum(item => item.Amount) }).ToList();
    }

    private async Task<FinanceDailyReading> Charged(Guid landedCost, string invoice, List<Charge> charges, FinanceEventType type)
    {
        charges = charges.Where(item => Money(item.Amount) > 0).ToList();
        if (charges.Count == 0) return Nothing("The goods were costed at their price alone, without other charges.");
        var lots = await CostedLots(landedCost, invoice);
        var again = await Again([.. await Of(await db.LandedCosts.IgnoreQueryFilters().Where(item => item.Id == landedCost).Select(item => item.ShipmentInvoiceId).SingleAsync())]);
        return Send([.. charges.Select(charge =>
        {
            var made = Fact(type, FinanceDailyKeys.Charge(landedCost, charge.Id) + again, invoice, $"{charge.What} for invoice {invoice}");
            (made.Amounts, made.PartyKey, made.PartyName, made.Stock) = (Value(Money(charge.Amount), charge.Currency), FinanceDailyKeys.Clearing, "Clearing and freight", new() { Lots = lots });
            return made;
        })]);
    }

    private async Task<FinanceDailyReading> CostPosted()
    {
        var cost = await db.LandedCosts.AsNoTracking().IgnoreQueryFilters().Where(item => item.Id == fact.SourceId)
            .Select(item => new { item.InvoiceCode, item.Freight, item.Insurance, item.InvoiceCurrencyId, item.CancelledAt }).FirstOrDefaultAsync() ?? throw new FinanceDailyWait("The landed cost was not found.");
        if (cost.CancelledAt is not null) return Nothing("The landed cost was cancelled before finance recorded it.");
        var charges = await db.LandedCostCharges.AsNoTracking().Where(item => item.LandedCostId == fact.SourceId && item.TopUpId == null)
            .Select(item => new Charge(item.BillingSheetChargeId ?? item.Id, item.Description, item.Amount, item.CurrencyId)).ToListAsync();
        // Freight and insurance have no row of their own, so they are named by what they belong to.
        charges.Add(new(fact.SourceId, "Freight and insurance", cost.Freight + cost.Insurance, cost.InvoiceCurrencyId));
        return await Charged(fact.SourceId, cost.InvoiceCode, charges, FinanceEventType.PurchaseCostAdded);
    }

    private async Task<FinanceDailyReading> CostToppedUp()
    {
        var charges = await db.LandedCostCharges.AsNoTracking().Where(item => item.TopUpId == fact.SourceId)
            .Select(item => new { item.LandedCostId, item.LandedCost.InvoiceCode, item.LandedCost.CancelledAt, Charge = new Charge(item.BillingSheetChargeId ?? item.Id, item.Description, item.Amount, item.CurrencyId) }).ToListAsync();
        if (charges.Count == 0) throw new FinanceDailyWait("The top-up has no charges.");
        if (charges[0].CancelledAt is not null) return Nothing("The landed cost was cancelled before finance recorded this top-up.");
        return await Charged(charges[0].LandedCostId, charges[0].InvoiceCode, charges.Select(item => item.Charge).ToList(), FinanceEventType.LateCostAdded);
    }

    /// <summary>Takes back exactly what each charge put into the books, in the ledger currency, so nothing is left behind by a new rate.</summary>
    private async Task<FinanceDailyReading> CostCancelled()
    {
        var start = $"landed-cost:{fact.SourceId}:charge:";
        var charges = await db.FinanceEvents.AsNoTracking().Where(item => item.CompanyId == fact.CompanyId && item.SourceKey.StartsWith(start) && item.Status != FinanceEventStatus.Dismissed)
            .Select(item => new { item.SourceKey, item.Status, item.Reference, item.Description, item.PartyKey, item.PartyName, item.Stock,
                Value = db.FinanceEntryLines.Where(line => line.Entry.EventId == item.Id).Sum(line => line.Debit) }).ToListAsync();
        if (charges.Count == 0) return Nothing("Finance had not recorded this landed cost.");
        if (charges.Any(item => item.Status == FinanceEventStatus.Waiting)) throw new FinanceDailyWait("The landed cost it cancels is not posted yet.");
        var ledger = await db.FinanceCompanies.Where(item => item.Id == fact.CompanyId).Select(item => item.LedgerCurrencyId).SingleAsync();
        return Send([.. charges.Select(charge =>
        {
            var made = Fact(FinanceEventType.PurchaseCostWithdrawn, charge.SourceKey + ":withdrawn", charge.Reference, $"Cancelled: {charge.Description}");
            (made.Amounts, made.PartyKey, made.PartyName, made.Stock) = (Value(charge.Value, ledger), charge.PartyKey, charge.PartyName, charge.Stock);
            return made;
        })]);
    }
}
