using APP.Extensions;
using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.FinishedGoods;
using DOMAIN.Entities.Shipments;
using INFRASTRUCTURE.Context;
using INFRASTRUCTURE.FinanceLedger;
using Microsoft.EntityFrameworkCore;
using SHARED;
using static APP.Services.FinanceLedger.FinanceDailyReading;

namespace APP.Services.FinanceLedger;

/// <summary>
/// The names daily records have in the ledger. A material batch, a production run and a document always get the same key, so
/// opening balances and other parts of finance that name them must use these too.
/// </summary>
public static class FinanceDailyKeys
{
    public static string Material(Guid id) => $"material:{id}";
    public static string Product(Guid id) => $"product:{id}";
    public static string MaterialBatch(Guid id) => $"batch:{id}";
    /// <summary>The production run, not the manufacturing record: material can be used before that record exists.</summary>
    public static string ProductionBatch(Guid productionScheduleProductId) => $"production:{productionScheduleProductId}";
    public static string Supplier(Guid id) => $"supplier:{id}";
    public static string Customer(Guid id) => $"customer:{id}";
    /// <summary>Billing sheets do not say who a charge is owed to.</summary>
    public const string Clearing = "clearing-and-freight";
    public static string SupplierInvoice(Guid id, Guid currency) => $"supplier-invoice:{id}:{currency}";
    public static string Charge(Guid landedCost, Guid charge) => $"landed-cost:{landedCost}:charge:{charge}";
    public static string Decision(Guid fact) => $"material-decision:{fact}";
    /// <summary>Every delivery of a packing list starts with this, whichever way it was delivered.</summary>
    public static string Delivery(Guid packingList) => $"delivery:{packingList}:";
    public static string CreditNote(Guid id) => $"credit-note:{id}";
    public static string Payment(Guid id) => $"payment:{id}";
}

/// <summary>Reads what one daily fact needs and says what it means for the ledger.</summary>
internal sealed partial class FinanceDailyMapping(ApplicationDbContext db, FinanceDailyFact fact)
{
    public Task<FinanceDailyReading> Map() => fact.Kind switch
    {
        FinanceDailyKind.MaterialReceived => Received(),
        FinanceDailyKind.MaterialDecided => MaterialDecided(),
        FinanceDailyKind.MaterialCounted => Counted(),
        FinanceDailyKind.MaterialUsed => Used(),
        FinanceDailyKind.SupplierInvoiced => SupplierInvoiced(),
        FinanceDailyKind.SupplierInvoiceChanged => SupplierInvoiceChanged(),
        FinanceDailyKind.LandedCostPosted => CostPosted(),
        FinanceDailyKind.LandedCostToppedUp => CostToppedUp(),
        FinanceDailyKind.LandedCostCancelled => CostCancelled(),
        FinanceDailyKind.GoodsMoved => GoodsMoved(),
        FinanceDailyKind.GoodsDestroyed => GoodsDestroyed(),
        FinanceDailyKind.Delivered => ListDelivered(),
        FinanceDailyKind.WaybillDelivered => WaybillDelivered(),
        FinanceDailyKind.DeliveryShort => Task.FromResult(Person("Some of these goods did not arrive or arrived damaged. They are still in finished stock at cost. Write them off, or close this once they came back.")),
        FinanceDailyKind.InvoiceIssued => Task.FromResult(Nothing("An invoice alone is no sale yet. The sale is recorded when the customer signs for the goods.")),
        FinanceDailyKind.InvoiceVoided => Task.FromResult(Nothing("An invoice can only be voided before its goods leave, so nothing was recorded for it.")),
        FinanceDailyKind.CreditNoteApproved => CreditApproved(),
        FinanceDailyKind.CreditNoteCancelled => CreditCancelled(),
        FinanceDailyKind.PaymentApproved => Task.FromResult(new FinanceDailyReading(FinanceDailyStatus.AwaitingPayment, "Approved. It is recorded once finance confirms that the money moved.", [])),
        _ => Task.FromResult(Person("ORYX does not know what this means for the books.")),
    };

    // ---- Materials ----

    private sealed record Batch(Guid Id, string Number, Guid MaterialId, string Material, string Unit, Guid? InvoiceId, Guid? SupplierId, string Supplier, Guid? ManufacturerId, string Grn);

    private async Task<Batch> Material(Guid id) => await db.MaterialBatches.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.Id == id)
        .Select(item => new Batch(item.Id, item.BatchNumber, item.MaterialId, item.Material.Name, item.UoM.Symbol, item.Checklist.ShipmentInvoiceId, item.Checklist.SupplierId ?? item.Checklist.ShipmentInvoice.SupplierId,
            item.Checklist.SupplierId != null ? item.Checklist.Supplier.Name : item.Checklist.ShipmentInvoice.Supplier.Name, item.Checklist.ManufacturerId, item.Grn.GrnNumber))
        .FirstOrDefaultAsync() ?? throw new FinanceDailyWait("The material batch was not found.");

    /// <summary>A material is kept in one unit. The first batch the ledger meets decides it, and later ones are converted.</summary>
    private async Task<FinanceEventLot> Lot(Batch batch, decimal quantity, decimal? amount = null, bool rejected = false)
    {
        // Goods bought from the group are in the books under the seller's batch.
        if ((await FinanceGroupGoods.Linked(db, fact.CompanyId, [batch.Id])).GetValueOrDefault(batch.Id) is { } bought)
        {
            var inBooks = UomConverter.Convert(quantity, batch.Unit, bought.Unit) ?? throw new FinanceDailyWait($"{batch.Material} is kept in {bought.Unit} in the ledger, and {batch.Unit} cannot be converted to it.");
            return new() { Key = bought.Key, Number = bought.Number, ItemKey = bought.ItemKey, ItemName = bought.ItemName, Unit = bought.Unit, Quantity = Math.Round(inBooks, 10), Amount = amount, Rejected = rejected };
        }
        var item = FinanceDailyKeys.Material(batch.MaterialId);
        var unit = await db.FinanceLots.Where(lot => lot.CompanyId == fact.CompanyId && lot.ItemKey == item).Select(lot => lot.Unit).FirstOrDefaultAsync()
            ?? await FirstUnit(item) ?? batch.Unit;
        if (string.IsNullOrWhiteSpace(unit)) throw new FinanceDailyWait($"Batch {batch.Number} has no unit.");
        var converted = UomConverter.Convert(quantity, batch.Unit, unit) ?? throw new FinanceDailyWait($"{batch.Material} is kept in {unit} in the ledger, and {batch.Unit} cannot be converted to it.");
        return new()
        {
            Key = FinanceDailyKeys.MaterialBatch(batch.Id), Number = Named(batch.Number, batch.Id), ItemKey = item, ItemName = Cut(batch.Material, 200), Unit = unit,
            Quantity = Math.Round(converted, 10), Amount = amount, Rejected = rejected,
        };
    }

    /// <summary>The unit of the first receipt that is handed over but not posted yet.</summary>
    private async Task<string> FirstUnit(string item)
    {
        var receipts = await db.FinanceEvents.AsNoTracking().Where(row => row.CompanyId == fact.CompanyId && row.Type == FinanceEventType.GoodsReceived && row.Status == FinanceEventStatus.Waiting)
            .OrderBy(row => row.CreatedAt).Select(row => row.Stock).ToListAsync();
        return receipts.SelectMany(stock => stock?.Lots ?? []).FirstOrDefault(lot => lot.ItemKey == item)?.Unit;
    }

    private async Task<FinanceDailyReading> Received()
    {
        var batch = await Material(fact.SourceId);
        if (fact.Says.Quantity is not > 0) return Nothing("The batch was received without any quantity.");
        if (await Linked(batch.Id)) return Nothing("These goods were bought from a company of the group, and the dealing already brought them into the books.");
        if (batch.InvoiceId is null)
            return Person("The batch was received without a supplier invoice, so ORYX does not know what it cost."
                + (await FinanceGroupAccess.GroupOf(db, fact.CompanyId) is null ? "" : " If a company of the group sold it, link it on the page Goods from the group."));
        var lines = await db.ShipmentInvoiceItems.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes()
            .Where(item => item.ShipmentInvoiceId == batch.InvoiceId && item.MaterialId == batch.MaterialId && item.DeletedAt == null)
            .Select(item => new { item.Id, item.ManufacturerId, item.Price, item.PriceUoM, item.ReceivedQuantity, Unit = item.UoM.Symbol, Currency = item.CurrencyId ?? item.ShipmentInvoice.CurrencyId, item.ShipmentInvoice.Kind,
                Source = item.FulfillsDiscrepancyItem.ShipmentInvoiceItemId }).ToListAsync();
        var own = lines.Where(item => batch.ManufacturerId is null || item.ManufacturerId == batch.ManufacturerId).ToList();
        if (own.Count == 0) throw new FinanceDailyWait($"The supplier invoice has no line for {batch.Material}.");
        // Goods sent free for a shortage were billed on the first invoice, so they take the price paid there.
        if (own[0].Kind == ShipmentInvoiceKind.NoChargeShortageMakeUp && own[0].Source is { } billed)
            own = await db.ShipmentInvoiceItems.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.Id == billed)
                .Select(item => new { item.Id, item.ManufacturerId, item.Price, item.PriceUoM, item.ReceivedQuantity, Unit = item.UoM.Symbol, Currency = item.CurrencyId ?? item.ShipmentInvoice.CurrencyId, item.ShipmentInvoice.Kind,
                    Source = item.FulfillsDiscrepancyItem.ShipmentInvoiceItemId }).ToListAsync();
        if (own.Select(item => item.Currency).Distinct().Count() != 1 || own[0].Currency is not { } currency) return Person($"The supplier invoice has {batch.Material} in more than one currency, or in none.");
        // The same material ordered twice on one invoice has one price here: what its lines cost together.
        decimal quantity = 0, cost = 0;
        foreach (var line in own)
        {
            var unit = string.IsNullOrWhiteSpace(line.PriceUoM) ? line.Unit : line.PriceUoM;
            var priced = UomConverter.Convert(line.ReceivedQuantity, line.Unit, unit);
            var counted = UomConverter.Convert(line.ReceivedQuantity, line.Unit, batch.Unit);
            if (priced is null || counted is null) throw new FinanceDailyWait($"{batch.Material} is counted in {batch.Unit} but priced per {unit}. Correct the unit on the supplier invoice.");
            (quantity, cost) = (quantity + counted.Value, cost + priced.Value * line.Price);
        }
        if (quantity <= 0 || cost <= 0) return Person($"The supplier invoice gives no price for {batch.Material}.");
        var amount = Money(FinanceStockCosting.Share(cost, fact.Says.Quantity.Value, quantity));
        if (amount <= 0) return Nothing("This quantity is worth less than a cent.");
        var made = Fact(FinanceEventType.GoodsReceived, $"material-received:{batch.Id}{await Again(batch.Id)}", batch.Grn ?? batch.Number, $"{batch.Material} received, batch {batch.Number}");
        (made.Amounts, made.Stock) = (Value(amount, currency), new() { Lots = [await Lot(batch, fact.Says.Quantity.Value, amount)] });
        if (batch.SupplierId is { } supplier) (made.PartyKey, made.PartyName) = (FinanceDailyKeys.Supplier(supplier), Cut(batch.Supplier, 200));
        return Send(made);
    }

    private async Task<string> LastDecision(Guid batch) => (await db.FinanceDailyFacts.AsNoTracking()
        .Where(item => item.CompanyId == fact.CompanyId && item.Kind == FinanceDailyKind.MaterialDecided && item.SourceId == batch && item.CreatedAt < fact.CreatedAt)
        .OrderByDescending(item => item.CreatedAt).Select(item => item.Says).FirstOrDefaultAsync())?.Status;

    private async Task<FinanceDailyReading> MaterialDecided()
    {
        var batch = await Material(fact.SourceId);
        var (before, now) = (await LastDecision(batch.Id), fact.Says.Status);
        if (before == now) return Nothing($"The batch was already {now.ToLower()}.");
        if (fact.Says.Quantity is not > 0) return Nothing("Nothing was left of the batch.");
        if (before == "Rejected") return Person($"Batch {batch.Number} was rejected and claimed from the supplier, and is now accepted. Reverse the claim, or record what was agreed.");
        var rejected = now == "Rejected";
        var key = FinanceDailyKeys.Decision(fact.Id) + await Again(batch.Id);
        if (before == "Accepted")
        {
            var lost = Fact(FinanceEventType.StockWrittenOff, key, batch.Number, $"{batch.Material}, batch {batch.Number}, rejected after it was accepted");
            var lot = await Lot(batch, fact.Says.Quantity.Value);
            lot.Place = FinanceAccountRole.RawStock;
            lost.Stock = new() { Lots = [lot] };
            return Send(lost);
        }
        // There is no supplier to claim from: the two companies settle it with a dealing.
        if (rejected && await Linked(batch.Id)) return Person($"Batch {batch.Number} was bought from a company of the group and is rejected. Agree with that company to cancel the dealing or on a sale back. Until then the goods stay in quarantine in the books.");
        var made = Fact(FinanceEventType.QualityDecided, key, batch.Number, $"{batch.Material}, batch {batch.Number}, {now.ToLower()} by quality control");
        made.Stock = new() { Lots = [await Lot(batch, fact.Says.Quantity.Value, rejected: rejected)] };
        if (rejected && batch.SupplierId is { } supplier) (made.PartyKey, made.PartyName) = (FinanceDailyKeys.Supplier(supplier), Cut(batch.Supplier, 200));
        return Send(made);
    }

    private async Task<FinanceDailyReading> Counted()
    {
        var batch = await Material(fact.SourceId);
        var change = fact.Says.Quantity ?? 0;
        if (await LastDecision(batch.Id) == "Rejected") return Nothing("The batch left stock when it was rejected.");
        return Send(await Correction($"material-counted:{fact.Id}{await Again(batch.Id)}", batch.Number, $"{batch.Material}, batch {batch.Number}", change, await Lot(batch, Math.Abs(change))));
    }

    private Task<FinanceEvent> Correction(string key, string number, string what, decimal change, FinanceEventLot lot)
    {
        var made = change > 0 ? Fact(FinanceEventType.StockFound, key, number, $"More found than recorded: {what}") : Fact(FinanceEventType.StockWrittenOff, key, number, $"Less there than recorded: {what}");
        made.Stock = new() { Lots = [lot] };
        return Task.FromResult(made);
    }

    // ---- Production ----

    private sealed record Run(Guid Id, string Number, Guid ProductId, string Product, string Unit);

    private async Task<Run> Production(Guid id) => await db.Set<DOMAIN.Entities.ProductionSchedules.ProductionScheduleProduct>().AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.Id == id)
        .Select(item => new Run(item.Id, db.BatchManufacturingRecords.IgnoreQueryFilters().Where(record => record.ProductionScheduleProductId == item.Id && record.DeletedAt == null).Select(record => record.BatchNumber).FirstOrDefault() ?? item.BatchNumber,
            item.ProductId, item.Product.Name, item.Product.BaseUoM.Symbol)).FirstOrDefaultAsync() ?? throw new FinanceDailyWait("The production batch was not found.");

    private static FinanceEventLot Made(Run run, decimal quantity) => new()
    {
        Key = FinanceDailyKeys.ProductionBatch(run.Id), Number = Named(run.Number, run.Id), ItemKey = FinanceDailyKeys.Product(run.ProductId), ItemName = Cut(run.Product, 200),
        Unit = string.IsNullOrWhiteSpace(run.Unit) ? "unit" : Cut(run.Unit, 30), Quantity = Math.Round(quantity, 10),
    };

    private async Task<FinanceDailyReading> Used()
    {
        var batch = await Material(fact.Says.OtherId ?? Guid.Empty);
        var quantity = fact.Says.Quantity ?? 0;
        var lot = await Lot(batch, Math.Abs(quantity));
        var key = $"material-used:{fact.SourceId}{await Again(batch.Id)}";
        if (fact.SubjectId is not { } production)
        {
            if (quantity < 0) return Send(await Correction(key, batch.Number, $"{batch.Material}, batch {batch.Number}", -quantity, lot));
            var outside = Fact(FinanceEventType.StockWrittenOff, key, batch.Number, $"{batch.Material}, batch {batch.Number}, used outside a production batch");
            lot.Place = FinanceAccountRole.RawStock;
            outside.Stock = new() { Lots = [lot] };
            return Send(outside);
        }
        var run = await Production(production);
        var made = quantity > 0 ? Fact(FinanceEventType.BatchCharged, key, run.Number, $"{batch.Material}, batch {batch.Number}, used in {run.Number}")
            : Fact(FinanceEventType.MaterialReturned, key, run.Number, $"{batch.Material}, batch {batch.Number}, returned from {run.Number}");
        made.Stock = new() { Batch = Made(run, 0), Lots = [lot] };
        return Send(made);
    }

    // ---- Shared ----

    private async Task<bool> Linked(Guid batch) => (await FinanceGroupGoods.Linked(db, fact.CompanyId, [batch])).Count > 0;
    /// <summary>The day a fact that is read again counts from, when that is later than its own.</summary>
    private DateOnly? _from;
    private async Task<string> Again(params Guid[] batches)
    {
        (var mark, _from) = await FinanceGroupGoods.Again(db, fact.CompanyId, batches);
        return mark;
    }

    /// <summary>The received batches of a supplier invoice.</summary>
    private Task<List<Guid>> Of(Guid invoice) => db.MaterialBatches.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes()
        .Where(item => item.DeletedAt == null && item.GrnId != null && item.Checklist.ShipmentInvoiceId == invoice).Select(item => item.Id).ToListAsync();

    private FinanceEvent Fact(FinanceEventType type, string key, string reference, string description) => new()
    {
        CompanyId = fact.CompanyId, Type = type, SourceKey = key, EffectKey = key, Date = _from > fact.Date ? _from.Value : fact.Date, Reference = Cut(reference, 100), Description = Cut(description, 500),
        CreatedAt = fact.CreatedAt, NextAttemptAt = DateTime.UtcNow, CreatedById = person ??= Recorder(),
    };

    private Guid? person;

    /// <summary>Work ORYX did by itself has no person, so the one who connected daily work stands for it.</summary>
    private Guid Recorder() => fact.CreatedById is { } known && db.Users.IgnoreQueryFilters().Any(item => item.Id == known) ? known : db.FinanceDailyLinks.Where(item => item.CompanyId == fact.CompanyId && item.Area == fact.Area).OrderByDescending(item => item.SwitchedOnAt).Select(item => item.SwitchedOnById).First();

    private static List<FinanceEventAmount> Value(decimal amount, Guid currency, string name = "value") => [new() { Name = name, Amount = amount, CurrencyId = currency }];
    internal static decimal Money(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);
    private static string Cut(string text, int most) => text?.Trim() is { } clean ? clean.Length > most ? clean[..most] : clean : null;
    private static string Named(string number, Guid id) => Cut(string.IsNullOrWhiteSpace(number) ? id.ToString()[..8] : number, 100);
}
