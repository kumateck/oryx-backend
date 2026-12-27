using System.Data;
using APP.Services.FinanceLedger;
using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.Reports.Kpis;
using DOMAIN.Entities.Reports.Profitability;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SHARED;

namespace APP.Services.Kpis;

/// <summary>
/// What each product earned, why that changed, what its cost is made of and who bought it. The figures are those of the batch profit
/// page in finance, so both always agree with each other and with the ledger. See docs/product-profitability.md.
/// </summary>
public sealed class ProductProfitability(ApplicationDbContext db, FinanceBatchProfit profit, IOptions<FinanceLedgerOptions> ledger)
{
    /// <summary>The companies whose books this person may enter. None while the finance ledger is off.</summary>
    public async Task<List<ProductProfitCompanyDto>> Companies(Guid actor) => !ledger.Value.Enabled ? [] : await db.FinanceCompanies.AsNoTracking()
        .Where(item => item.Members.Any(member => member.UserId == actor)).OrderBy(item => item.LegalName).Select(item => new ProductProfitCompanyDto { Id = item.Id, Name = item.LegalName }).ToListAsync();

    public async Task<Result<ProductProfitabilityDto>> Get(Guid companyId, KpiQuery query, Guid actor)
    {
        var read = KpiPeriod.Read(query);
        if (read.IsFailure) return read.Error;
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var (period, before) = read.Value;
        await using var moment = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        var (now, then) = (await profit.Work(companyId, period.From, period.To), await profit.Work(companyId, before.From, before.To));
        var checks = await profit.Checks(companyId, period.From, period.To, now);
        var (company, decimals) = (now.Company, now.Company.LedgerDecimals);
        var entries = await Deliveries(now);
        var made = await MadeOf(companyId, now, entries, decimals);

        var (current, earlier) = (now.Batches.ToLookup(item => item.Lot.ItemKey), then.Batches.ToLookup(item => item.Lot.ItemKey));
        var deliveries = now.Parts.ToLookup(item => item.Goods.Lot.ItemKey);
        var sales = now.Batches.Sum(item => item.Sales);
        var products = current.Select(group => group.Key).Union(earlier.Select(group => group.Key)).Select(key =>
        {
            var (batches, old) = (current[key].ToList(), earlier[key].ToList());
            var lot = batches.Concat(old).First().Lot;
            var row = new ProductProfitDto
            {
                Key = key, Name = lot.ItemName, Unit = lot.Unit, Quantity = batches.Sum(item => item.Quantity), PreviousQuantity = old.Sum(item => item.Quantity),
                Customers = deliveries[key].GroupBy(item => (entries[item.EntryId].CustomerId, Name: entries[item.EntryId].Customer)).Select(group =>
                {
                    var customer = new ProductProfitCustomerDto { Name = group.Key.Name, Quantity = group.Sum(item => item.Goods.Quantity), Sales = group.Sum(item => item.Goods.Sales), Cost = group.Sum(item => item.Goods.Cost) };
                    (customer.Profit, customer.Margin) = (customer.Sales - customer.Cost, Percent(customer.Sales - customer.Cost, customer.Sales));
                    return customer;
                }).Where(item => item.Quantity != 0 || item.Sales != 0 || item.Cost != 0).OrderByDescending(item => item.Sales).ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            };
            Fill(row, batches, old, batches.Select(item => made[item.Lot.Id]));
            row.Change = Change(row, decimals);
            row.ShareOfSales = Percent(row.Sales, sales);
            row.CostOutsideDeliveries = row.Cost - deliveries[key].Sum(item => item.Goods.Cost);
            if (row.Quantity > 0) (row.UnitPrice, row.UnitCost, row.UnitProfit) = (Unit(row.Sales, row.Quantity), Unit(row.Cost, row.Quantity), Unit(row.Profit, row.Quantity));
            return row;
        }).OrderByDescending(item => item.Profit).ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.Key, StringComparer.Ordinal).ToList();

        var total = new ProductProfitTotalDto { Products = products.Count(item => item.Quantity != 0 || item.Sales != 0), AtALoss = products.Count(item => item.Profit < 0) };
        Fill(total, now.Batches, then.Batches, products.Select(item => item.MadeOf));
        total.Change = new()
        {
            Volume = products.Sum(item => item.Change.Volume), Price = products.Sum(item => item.Change.Price), Cost = products.Sum(item => item.Change.Cost),
            NewlySold = products.Sum(item => item.Change.NewlySold), NoLongerSold = products.Sum(item => item.Change.NoLongerSold),
        };
        return new ProductProfitabilityDto
        {
            From = period.From, To = period.To, CompareFrom = before.From, CompareTo = before.To, GeneratedAt = DateTime.UtcNow, Company = company.LegalName, Currency = company.LedgerCurrency.Symbol,
            Total = total, Products = products, Checks = checks, Warnings = await Warnings(company, period, now, checks),
        };
    }

    private static decimal? Percent(decimal part, decimal whole) => whole == 0 ? null : Math.Round(part * 100 / whole, 1, MidpointRounding.AwayFromZero);
    private static decimal Unit(decimal amount, decimal quantity) => Math.Round(amount / quantity, 4, MidpointRounding.AwayFromZero);

    private static void Fill(ProductProfitFiguresDto into, IReadOnlyCollection<FinanceBatchProfit.Figures> now, IReadOnlyCollection<FinanceBatchProfit.Figures> then, IEnumerable<ProductProfitCostDto> made)
    {
        (into.Sales, into.Cost, into.Lost) = (now.Sum(item => item.Sales), now.Sum(item => item.Cost), now.Sum(item => item.Lost));
        (into.PreviousSales, into.PreviousCost) = (then.Sum(item => item.Sales), then.Sum(item => item.Cost));
        (into.Profit, into.PreviousProfit) = (into.Sales - into.Cost, into.PreviousSales - into.PreviousCost);
        (into.Margin, into.PreviousMargin) = (Percent(into.Profit, into.Sales), Percent(into.PreviousProfit, into.PreviousSales));
        into.MadeOf = new();
        foreach (var part in made)
        {
            into.MadeOf.Materials += part.Materials; into.MadeOf.Labour += part.Labour; into.MadeOf.Overhead += part.Overhead;
            into.MadeOf.LateCosts += part.LateCosts; into.MadeOf.NotKnown += part.NotKnown;
        }
    }

    /// <summary>Splits the change in profit. Price and cost are measured on the units of this period; what is left is the number of units.</summary>
    internal static ProductProfitChangeDto Change(ProductProfitDto row, int decimals)
    {
        if (row.PreviousQuantity <= 0 && row.Quantity <= 0) return new() { Cost = row.Profit - row.PreviousProfit };
        if (row.PreviousQuantity <= 0) return new() { NewlySold = row.Profit - row.PreviousProfit };
        if (row.Quantity <= 0) return new() { NoLongerSold = row.Profit - row.PreviousProfit };
        decimal AsBefore(decimal amount) => Math.Round(amount * row.Quantity / row.PreviousQuantity, decimals, MidpointRounding.AwayFromZero);
        var (price, cost) = (row.Sales - AsBefore(row.PreviousSales), AsBefore(row.PreviousCost) - row.Cost);
        return new() { Price = price, Cost = cost, Volume = row.Profit - row.PreviousProfit - price - cost };
    }

    /// <summary>
    /// What the cost of the sold goods is made of. Goods have the make-up their whole batch had on the day it was last delivered. What was
    /// charged after a delivery is a late cost, or a rebate when it is below zero.
    /// </summary>
    private async Task<Dictionary<Guid, ProductProfitCostDto>> MadeOf(Guid companyId, FinanceBatchProfit.Period period, IReadOnlyDictionary<Guid, Delivery> deliveries, int decimals)
    {
        var sold = period.Parts.GroupBy(item => item.Goods.Lot.Id).ToDictionary(group => group.Key, group => (Cost: group.Sum(item => item.Goods.Cost), Last: group.Max(item => deliveries[item.EntryId].Date)));
        var lots = sold.Keys.ToList();
        var parts = (await db.FinanceStockMoves.AsNoTracking().Where(move => move.CompanyId == companyId && move.Part != null && lots.Contains(move.LotId))
            .GroupBy(move => new { move.LotId, move.Part, move.Entry.Date }).Select(group => new { group.Key.LotId, group.Key.Part, group.Key.Date, Cost = group.Sum(move => move.ActualCost) }).ToListAsync()).ToLookup(item => item.LotId);
        return period.Batches.ToDictionary(batch => batch.Lot.Id, batch =>
        {
            if (!sold.TryGetValue(batch.Lot.Id, out var delivered)) return new ProductProfitCostDto { LateCosts = batch.Cost };
            decimal Of(params FinanceCostPart[] kinds) => parts[batch.Lot.Id].Where(item => item.Date <= delivered.Last && kinds.Contains(item.Part!.Value)).Sum(item => item.Cost);
            decimal[] weights = [Of(FinanceCostPart.Goods, FinanceCostPart.PurchaseCost, FinanceCostPart.Material, FinanceCostPart.SupplierRebate), Of(FinanceCostPart.Labour), Of(FinanceCostPart.Overhead), Of(FinanceCostPart.LateCost)];
            var later = batch.Cost - delivered.Cost;
            if (weights.Sum() <= 0 || weights.Any(item => item < 0)) return new ProductProfitCostDto { NotKnown = delivered.Cost, LateCosts = later };
            var split = FinanceStockCosting.Split(delivered.Cost, weights, decimals);
            return new ProductProfitCostDto { Materials = split[0], Labour = split[1], Overhead = split[2], LateCosts = split[3] + later };
        });
    }

    private sealed record Delivery(DateOnly Date, Guid? CustomerId, string Customer);

    /// <summary>When each delivery was, and who it went to: the customer the entry charged.</summary>
    private async Task<Dictionary<Guid, Delivery>> Deliveries(FinanceBatchProfit.Period period)
    {
        var entries = period.Parts.Select(item => item.EntryId).Distinct().ToList();
        var found = await db.FinanceEntries.AsNoTracking().Where(entry => entries.Contains(entry.Id)).Select(entry => new
        {
            entry.Id, entry.Date,
            Party = entry.Lines.Where(line => line.Account.Control == FinanceAccountRole.Customers && line.PartyId != null).OrderBy(line => line.Order).Select(line => new { line.PartyId, line.Party.Name }).FirstOrDefault(),
            Said = entry.Event != null ? entry.Event.PartyName : entry.ReversesEntry.Event.PartyName,
        }).ToListAsync();
        return found.ToDictionary(item => item.Id, item => item.Party is { } party ? new Delivery(item.Date, party.PartyId, party.Name) : new Delivery(item.Date, null, string.IsNullOrWhiteSpace(item.Said) ? "Not named" : item.Said));
    }

    private async Task<List<string>> Warnings(FinanceCompany company, KpiPeriod period, FinanceBatchProfit.Period now, List<FinanceProfitCheckDto> checks)
    {
        var said = new List<string> { FinanceStatements.Notice + "." };
        if (company.Kind == FinanceCompanyKind.Practice) said.Add("This is a practice company. Its figures are not real.");
        if (checks.Any(item => item.Batches + item.WithoutBatch != item.Ledger)) said.Add("The products do not add up to the ledger. Do not use this report before finance has looked at it.");
        var open = await db.FinancePeriods.CountAsync(item => item.CompanyId == company.Id && item.Status != FinancePeriodStatus.Closed && item.StartDate <= period.To && item.EndDate >= period.From);
        if (open > 0) said.Add($"{open} {(open == 1 ? "month of this period is" : "months of this period are")} not closed yet, so the figures can still change.");
        // Credit notes, invoices without batches and entries by hand change sales, but name no product.
        if (checks.Any(item => item.Role is FinanceAccountRole.Revenue or FinanceAccountRole.CostOfSales && item.WithoutBatch != 0))
            said.Add("Some sales or costs name no product, such as credit notes and entries by hand. They are not in the products; the last table shows how much.");
        if (now.SharedInvoices > 0)
            said.Add($"{now.SharedInvoices} {(now.SharedInvoices == 1 ? "invoice does" : "invoices do")} not say what each batch was sold for. ORYX shared the amount by quantity, or by cost between different products.");
        return said;
    }
}
