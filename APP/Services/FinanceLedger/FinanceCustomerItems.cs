using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.Shipping;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>What is open on one line of a customer on a day. Invoices are above zero; money and credits not matched are below.</summary>
internal sealed class FinanceCustomerItem
{
    public Guid Id { get; init; }
    public Guid? PartyId { get; init; }
    public string Name { get; init; }
    public DateOnly Date { get; init; }
    public DateOnly DueDate { get; init; }
    public string Document { get; init; }
    public string Description { get; init; }
    public Guid CurrencyId { get; init; }
    public string Currency { get; init; }
    /// <summary>In the ledger currency, at what it was recorded at.</summary>
    public decimal Open { get; init; }
    public decimal CurrencyOpen { get; init; }
    /// <summary>What is in dispute, never more than is open.</summary>
    public decimal Disputed { get; set; }

    public bool IsInvoice => Open > 0;
    public int Late(DateOnly day) => IsInvoice ? Math.Max(0, day.DayNumber - DueDate.DayNumber) : 0;
    /// <summary>The disputed part in the ledger currency.</summary>
    public decimal DisputedLedger => CurrencyOpen <= 0 ? 0 : Math.Round(Open * Disputed / CurrencyOpen, 2, MidpointRounding.AwayFromZero);

    public static async Task<List<FinanceCustomerItem>> On(ApplicationDbContext db, Guid companyId, DateOnly day, IReadOnlyCollection<Guid> parties = null)
    {
        var lines = db.FinanceEntryLines.AsNoTracking().Where(line => line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= day && line.Account.Control == FinanceAccountRole.Customers);
        if (parties is not null) lines = lines.Where(line => line.PartyId != null && parties.Contains(line.PartyId.Value));
        var rows = await lines.Select(line => new
        {
            line.Id, line.PartyId, Name = line.Party == null ? null : line.Party.Name, line.Entry.Date, line.DueDate, line.Document, line.Entry.Reason, line.CurrencyId, Currency = line.Currency.Symbol, line.CurrencyAmount, Signed = line.Debit - line.Credit,
            Taken = db.FinanceMatchLines.Where(part => part.EntryLineId == line.Id && part.Match.Date <= day).Sum(part => part.Amount),
            CurrencyTaken = db.FinanceMatchLines.Where(part => part.EntryLineId == line.Id && part.Match.Date <= day).Sum(part => part.CurrencyAmount),
        }).Where(item => item.Signed != item.Taken).ToListAsync();
        var disputed = await db.FinanceDisputes.AsNoTracking().Where(item => item.CompanyId == companyId && item.OpenedOn <= day && (item.Status == FinanceDisputeStatus.Open || item.SettledOn > day))
            .GroupBy(item => item.EntryLineId).Select(group => new { group.Key, Amount = group.Sum(item => item.Amount) }).ToDictionaryAsync(item => item.Key, item => item.Amount);
        return rows.Select(item =>
        {
            var open = (item.Signed > 0 ? 1 : -1) * (item.CurrencyAmount - Math.Abs(item.CurrencyTaken));
            return new FinanceCustomerItem
            {
                Id = item.Id, PartyId = item.PartyId, Name = item.Name, Date = item.Date, DueDate = item.DueDate ?? item.Date, Document = item.Document, Description = item.Reason, CurrencyId = item.CurrencyId, Currency = item.Currency,
                Open = item.Signed - item.Taken, CurrencyOpen = open, Disputed = open > 0 ? Math.Min(open, disputed.GetValueOrDefault(item.Id)) : 0,
            };
        }).OrderBy(item => item.DueDate).ThenBy(item => item.Date).ThenBy(item => item.Document, StringComparer.Ordinal).ToList();
    }

    /// <summary>Adds amounts to their age. Money not matched has no age.</summary>
    public static T Fill<T>(T row, IEnumerable<FinanceCustomerItem> items, DateOnly day, Func<FinanceCustomerItem, decimal> worth) where T : FinanceAgeingAmountsDto
    {
        foreach (var item in items)
        {
            var amount = worth(item);
            row.Total += amount;
            if (!item.IsInvoice) row.Unmatched += amount;
            else if (item.Late(day) is var late && late == 0) row.NotDue += amount;
            else if (late <= 30) row.Days1To30 += amount;
            else if (late <= 60) row.Days31To60 += amount;
            else if (late <= 90) row.Days61To90 += amount;
            else row.Over90 += amount;
        }
        return row;
    }
}

/// <summary>Turns amounts of one day from one currency into another, by the approved rates of the ledger.</summary>
internal sealed class FinanceDayRates(FinanceLedgerService ledger, FinanceCompany company, DateOnly day)
{
    private readonly Dictionary<Guid, Result<(FinanceRate Rate, bool Needed)>> known = [];

    private async Task<Result<FinanceRate>> Rate(Guid currency)
    {
        if (!known.TryGetValue(currency, out var rate)) known[currency] = rate = await ledger.RateOn(company, currency, day);
        return rate.IsFailure ? rate.Error : Result.Success(rate.Value.Rate);
    }

    public async Task<Result<decimal>> Worth(decimal amount, Guid from, Guid to)
    {
        if (from == to || amount == 0) return amount;
        var (first, second) = (await Rate(from), await Rate(to));
        if (first.IsFailure) return first.Error;
        if (second.IsFailure) return second.Error;
        var value = FinanceLedgerService.InLedger(amount, from, first.Value, 10);
        var rate = second.Value;
        return Math.Round(rate is null ? value : rate.BaseCurrencyId == to ? value / rate.Rate : value * rate.Rate, 2, MidpointRounding.AwayFromZero);
    }
}

/// <summary>Goods of daily work that count towards what a customer owes and are not in the books: gone already, or ordered and approved.</summary>
internal sealed record FinanceDailyExposure(Guid CustomerId, Guid DocumentId, bool Left, Guid CurrencyId, decimal Amount);

/// <summary>What customers owe in total, and whether that puts them on hold. It only reads.</summary>
internal sealed class FinanceExposures(ApplicationDbContext db, FinanceLedgerService ledger)
{
    /// <summary>A delivery that is about to leave.</summary>
    public sealed record Leaving(FinanceDeliveryKind Kind, Guid Id);

    /// <summary>What was found. The plain reasons name no amount, for people outside finance.</summary>
    public sealed record Found(FinanceExposureDto Exposure, List<string> Plain, bool Unknown, FinanceCreditRelease Release);

    public async Task<Dictionary<string, Found>> Of(FinanceCompany company, FinanceCreditRule rule, IReadOnlyCollection<(string Key, Guid? PartyId, Guid? CustomerId)> customers, DateOnly day, Leaving leaving = null)
    {
        var (parties, people) = (customers.Select(item => item.PartyId).OfType<Guid>().ToList(), customers.Select(item => item.CustomerId).OfType<Guid>().ToList());
        var items = (await FinanceCustomerItem.On(db, company.Id, day, parties)).ToLookup(item => item.PartyId);
        var limits = (await db.FinanceCreditLimits.AsNoTracking().Include(item => item.Currency).Where(item => item.CompanyId == company.Id && parties.Contains(item.PartyId) && item.Status == FinanceDecision.Approved && item.FromDate <= day).ToListAsync())
            .GroupBy(item => item.PartyId).ToDictionary(group => group.Key, group => Newest(group));
        var releases = (await db.FinanceCreditReleases.AsNoTracking().Include(item => item.Currency).Where(item => item.CompanyId == company.Id && parties.Contains(item.PartyId) && item.Status == FinanceDecision.Approved && item.EndedAt == null && item.UntilDate >= day).ToListAsync()).ToLookup(item => item.PartyId);
        var daily = (await Daily(company.Id, people)).ToLookup(item => item.CustomerId);
        var rates = new FinanceDayRates(ledger, company, day);
        var main = FinanceCreditWork.Option(await db.Currencies.AsNoTracking().SingleAsync(item => item.Id == company.LedgerCurrencyId));
        var found = new Dictionary<string, Found>();
        foreach (var customer in customers)
        {
            var limit = customer.PartyId is { } party ? limits.GetValueOrDefault(party) : null;
            if (limit?.Amount is null) limit = null;
            var currency = limit is null ? main : FinanceCreditWork.Option(limit.Currency);
            var (open, goods) = (customer.PartyId is { } own ? items[own].ToList() : [], customer.CustomerId is { } person ? daily[person].ToList() : []);
            string unknown = null;
            async Task<decimal> Sum(IEnumerable<(Guid Currency, decimal Amount)> amounts)
            {
                decimal total = 0;
                foreach (var group in amounts.GroupBy(item => item.Currency))
                {
                    var worth = await rates.Worth(group.Sum(item => item.Amount), group.Key, currency.Id);
                    if (worth.IsFailure) unknown = worth.Error.Description;
                    else total += worth.Value;
                }
                return total;
            }
            var exposure = new FinanceExposureDto
            {
                Currency = currency, Limit = limit?.Amount,
                OpenItems = await Sum(open.Select(item => (item.CurrencyId, item.CurrencyOpen - (rule.DisputedOutOfHolds ? item.Disputed : 0)))),
                Delivered = await Sum(goods.Where(item => item.Left && rule.CountDelivered).Select(item => (item.CurrencyId, item.Amount))),
                // What is leaving now always counts, also when other orders do not.
                Orders = await Sum(goods.Where(item => !item.Left && (rule.CountOrders || item.DocumentId == leaving?.Id)).Select(item => (item.CurrencyId, item.Amount))),
            };
            exposure.Total = exposure.OpenItems + exposure.Delivered + exposure.Orders;
            var plain = new List<string>();
            void Hold(string words, string detail) { plain.Add(words); exposure.Reasons.Add(detail); }
            if (limit is null && rule.NeedsLimit) Hold("The customer has no credit limit.", "The customer has no credit limit.");
            if (limit is not null && exposure.Total > limit.Amount)
                Hold("The customer is over the credit limit.", $"The customer owes {FinanceCreditWork.Money(exposure.Total)} {currency.Symbol} in total, and the limit is {FinanceCreditWork.Money(limit.Amount.Value)} {currency.Symbol}.");
            var late = open.Where(item => item.Late(day) > rule.LateDays).Select(item => (Item: item, Left: item.Open - (rule.DisputedOutOfHolds ? item.DisputedLedger : 0))).Where(item => item.Left > 0).ToList();
            // Money that came in and is not matched yet may well be for these invoices.
            if (late.Sum(item => item.Left) + open.Where(item => !item.IsInvoice).Sum(item => item.Open) > 0)
                Hold("The customer has invoices that are too late.", $"{late.Count} {(late.Count == 1 ? "invoice is" : "invoices are")} more than {rule.LateDays} days late.");
            exposure.DaysLate = open.Count == 0 ? 0 : open.Max(item => item.Late(day));
            exposure.OnHold = plain.Count > 0;
            FinanceCreditRelease release = null;
            foreach (var item in releases.Where(group => group.Key == customer.PartyId).SelectMany(group => group).OrderByDescending(item => item.UntilDate))
                if (item.UpTo is null || await rates.Worth(exposure.Total, currency.Id, item.CurrencyId!.Value) is { IsSuccess: true } total && total.Value <= item.UpTo) { release = item; break; }
            exposure.ReleasedUntil = release?.UntilDate;
            if (unknown is not null) exposure.Reasons.Add($"The total could not be worked out: {unknown}");
            found[customer.Key] = new(exposure, plain, unknown is not null, release);
        }
        return found;
    }

    internal static FinanceCreditLimit Newest(IEnumerable<FinanceCreditLimit> limits) => limits.OrderByDescending(item => item.FromDate).ThenByDescending(item => item.DecidedAt).FirstOrDefault();

    private sealed record Price(Guid ListId, Guid ProductId, Guid? PackingId, decimal Each, Guid Currency);

    /// <summary>
    /// Both ways goods leave: the waybill of a commercial transaction, and the older packing list with its own invoice. Goods that left
    /// stop counting here once a posted fact names the delivery, or its invoice was recorded another way.
    /// </summary>
    private async Task<List<FinanceDailyExposure>> Daily(Guid companyId, List<Guid> customers)
    {
        if (customers.Count == 0) return [];
        // What left before the books began is part of the opening balances.
        var began = await db.FinancePeriods.Where(item => item.CompanyId == companyId).MinAsync(item => (DateOnly?)item.StartDate) is { } first ? first.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) : DateTime.MaxValue;
        var deals = await db.CommercialTransactions.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes()
            .Where(item => customers.Contains(item.CustomerId) && item.DeletedAt == null && item.CancelledAt == null && item.Status == CommercialTransactionStatus.Approved)
            .Select(item => new { item.Id, item.CustomerId, item.InvoiceCode }).ToListAsync();
        var dealIds = deals.Select(item => item.Id).ToList();
        var lines = await db.CommercialTransactionLines.AsNoTracking().Where(item => dealIds.Contains(item.CommercialTransactionId))
            .Select(item => new { item.CommercialTransactionId, item.AllocateProductionOrderId, item.ProductId, item.ProductPackingId, item.Quantity, item.UnitPrice, item.Amount, item.CurrencyId }).ToListAsync();
        var loaded = await db.ShipmentWaybillLines.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => dealIds.Contains(item.LoadingRecordLine.LoadingRecord.CommercialTransactionId) && item.ShipmentWaybill.DeletedAt == null)
            .Select(item => new
            {
                WaybillId = item.ShipmentWaybillId, item.ShipmentWaybill.Status, item.ShipmentWaybill.DispatchedAt, Deal = item.LoadingRecordLine.LoadingRecord.CommercialTransactionId, List = item.LoadingRecordLine.AllocateProductionOrderId,
                item.LoadingRecordLine.ProductId, item.LoadingRecordLine.ProductPackingId, item.LoadedPacks, Packs = item.ShipmentWaybill.Status == ShipmentWaybillStatus.Delivered ? item.DeliveredPacks ?? item.LoadedPacks : item.LoadedPacks,
            }).ToListAsync();
        var dealLists = lines.Select(item => item.AllocateProductionOrderId).Distinct().ToList();
        var finished = (await db.AllocateProductionOrders.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => dealLists.Contains(item.Id) && (item.DispatchedAt != null || item.CancelledAt != null)).Select(item => item.Id).ToListAsync()).ToHashSet();
        var found = new List<FinanceDailyExposure>();
        var left = loaded.Where(item => item.Status != ShipmentWaybillStatus.ReadyForDispatch).ToList();
        var recent = left.Where(item => item.DispatchedAt >= began).ToList();

        // The older way: a packing list with a proforma and an invoice of its own.
        var single = await db.Invoices.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes()
            .Where(item => customers.Contains(item.CustomerId) && !item.Voided && item.DeletedAt == null && item.ProformaInvoice.AllocateProductionOrder.CancelledAt == null && item.ProformaInvoice.AllocateProductionOrder.DeletedAt == null)
            .Select(item => new { item.Code, item.CustomerId, item.ProformaInvoiceId, ListId = item.ProformaInvoice.AllocateProductionOrderId, item.ProformaInvoice.AllocateProductionOrder.DispatchedAt, item.ProformaInvoice.AllocateProductionOrder.Approved }).ToListAsync();
        var inDeals = lines.Select(item => item.AllocateProductionOrderId).ToHashSet();
        single = single.Where(item => !inDeals.Contains(item.ListId) && item.Approved && (item.DispatchedAt == null || item.DispatchedAt >= began)).DistinctBy(item => item.ListId).ToList();

        var codes = deals.Select(item => item.InvoiceCode).Concat(single.Select(item => item.Code)).Where(code => !string.IsNullOrWhiteSpace(code)).Distinct().ToList();
        var booked = await db.FinanceEntryLines.AsNoTracking().Where(line => line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted && line.Account.Control == FinanceAccountRole.Customers && line.Debit > 0 && codes.Contains(line.Document))
            .Select(line => new { line.Document, Key = line.Entry.Event == null ? null : line.Entry.Event.SourceKey }).ToListAsync();
        var byHand = booked.Where(item => item.Key is null || !item.Key.StartsWith("delivery:", StringComparison.Ordinal)).Select(item => item.Document).ToHashSet();
        bool Booked(string code, string start) => code is not null && byHand.Contains(code) || booked.Any(item => item.Key?.StartsWith(start, StringComparison.Ordinal) == true);

        foreach (var deal in deals)
        {
            var own = lines.Where(item => item.CommercialTransactionId == deal.Id).ToList();
            foreach (var load in recent.Where(item => item.Deal == deal.Id && !Booked(deal.InvoiceCode, $"delivery:{item.List}:{item.WaybillId}:")))
                if ((own.FirstOrDefault(item => item.AllocateProductionOrderId == load.List && item.ProductId == load.ProductId && item.ProductPackingId == load.ProductPackingId)
                    ?? own.FirstOrDefault(item => item.ProductId == load.ProductId && item.ProductPackingId == load.ProductPackingId)) is { } price)
                    found.Add(new(deal.CustomerId, load.WaybillId, true, price.CurrencyId, Math.Round(load.Packs * (price.Quantity > 0 ? price.Amount / price.Quantity : price.UnitPrice), 2, MidpointRounding.AwayFromZero)));
            foreach (var line in own.Where(item => !finished.Contains(item.AllocateProductionOrderId) && item.Quantity > 0))
            {
                // What did not leave yet: first what stands on a waybill, under that waybill, then the rest of the order.
                bool Same(Guid list, Guid product, Guid? packing) => list == line.AllocateProductionOrderId && product == line.ProductId && packing == line.ProductPackingId;
                var rest = line.Quantity - left.Where(item => Same(item.List, item.ProductId, item.ProductPackingId)).Sum(item => item.LoadedPacks);
                foreach (var load in loaded.Where(item => item.Status == ShipmentWaybillStatus.ReadyForDispatch && Same(item.List, item.ProductId, item.ProductPackingId)))
                {
                    var packs = Math.Min(rest, load.LoadedPacks);
                    if (packs > 0) found.Add(new(deal.CustomerId, load.WaybillId, false, line.CurrencyId, Math.Round(line.Amount * packs / line.Quantity, 2, MidpointRounding.AwayFromZero)));
                    rest -= load.LoadedPacks;
                }
                if (rest > 0) found.Add(new(deal.CustomerId, line.AllocateProductionOrderId, false, line.CurrencyId, Math.Round(line.Amount * rest / line.Quantity, 2, MidpointRounding.AwayFromZero)));
            }
        }

        if (single.Count == 0) return found;
        var (listIds, papers) = (single.Select(item => item.ListId).ToList(), single.Select(item => item.ProformaInvoiceId).ToList());
        var lists = await db.AllocateProductionOrders.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => listIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id);
        var prices = (await db.ProformaInvoiceProducts.AsNoTracking().IgnoreQueryFilters().Where(item => papers.Contains(item.ProformaInvoiceId) && item.DeletedAt == null && item.UnitPrice != null && item.PriceCurrencyId != null)
            .Select(item => new Price(item.ProformaInvoiceId, item.ProductId, item.ProductPackingId, item.UnitPrice.Value, item.PriceCurrencyId.Value)).ToListAsync()).ToLookup(item => item.ListId);
        foreach (var paper in single.Where(item => item.DispatchedAt is null || !Booked(item.Code, $"delivery:{item.ListId}:")))
            foreach (var product in lists[paper.ListId].Products)
                if ((prices[paper.ProformaInvoiceId].FirstOrDefault(item => item.ProductId == product.ProductId && item.PackingId == product.ProductPackingId) ?? prices[paper.ProformaInvoiceId].FirstOrDefault(item => item.ProductId == product.ProductId && item.PackingId is null)) is { } price)
                    found.Add(new(paper.CustomerId, paper.ListId, paper.DispatchedAt is not null, price.Currency, Math.Round(product.FulfilledQuantities.Sum(item => item.Quantity) * price.Each, 2, MidpointRounding.AwayFromZero)));
        return found;
    }
}
