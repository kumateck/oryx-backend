using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.Payments;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>Connects daily work to a company's books, and lets people settle what ORYX could not decide.</summary>
public sealed class FinanceDailyWork(ApplicationDbContext db, FinanceEvents events)
{
    private static readonly Error NoFact = Error.NotFound("FinanceLedger.DailyFact", "The record was not found.");

    public static Task<bool> Connected(ApplicationDbContext db, Guid companyId) => db.FinanceDailyLinks.AnyAsync(item => item.CompanyId == companyId && item.SwitchedOffAt == null);

    // ---- Connections ----

    public async Task<Result<List<FinanceDailyAreaDto>>> Areas(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var links = await db.FinanceDailyLinks.AsNoTracking().Where(item => item.SwitchedOffAt == null)
            .Select(item => new { item.CompanyId, Company = item.Company.LegalName, item.Area, item.FromDate, item.SwitchedOnAt, By = item.SwitchedOnBy.FirstName + " " + item.SwitchedOnBy.LastName }).ToListAsync();
        var open = await db.FinanceDailyFacts.Where(item => item.CompanyId == companyId && (item.Status == FinanceDailyStatus.Waiting || item.Status == FinanceDailyStatus.NeedsPerson))
            .GroupBy(item => new { item.Area, item.Status }).Select(group => new { group.Key.Area, group.Key.Status, Count = group.Count() }).ToListAsync();
        return Enum.GetValues<FinanceDailyArea>().Select(area =>
        {
            var link = links.FirstOrDefault(item => item.Area == area);
            var own = link?.CompanyId == companyId ? link : null;
            return new FinanceDailyAreaDto
            {
                Area = area, On = own is not null, FromDate = own?.FromDate, SwitchedOnAt = own?.SwitchedOnAt, SwitchedOnBy = own?.By,
                // Only that it is taken: the person may have no access to the other company.
                UsedBy = link is not null && own is null ? "Another company" : null,
                Waiting = open.Where(item => item.Area == area && item.Status == FinanceDailyStatus.Waiting).Sum(item => item.Count),
                NeedsPerson = open.Where(item => item.Area == area && item.Status == FinanceDailyStatus.NeedsPerson).Sum(item => item.Count),
            };
        }).ToList();
    }

    public Task<Result<Guid>> Switch(Guid companyId, FinanceDailyArea area, SwitchFinanceDailyAreaRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanSwitchFinanceDailyWork, actor, companyId, async () =>
        {
            if (!Enum.IsDefined(area)) return Error.Validation("FinanceLedger.DailyArea", "Choose an area of daily work.");
            var link = await db.FinanceDailyLinks.FirstOrDefaultAsync(item => item.Area == area && item.SwitchedOffAt == null);
            if (!request.On)
            {
                if (link is null || link.CompanyId != companyId) return Error.Conflict("FinanceLedger.DailyOff", "This area is not connected.");
                var reason = request.Reason?.Trim();
                if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
                (link.SwitchedOffAt, link.SwitchedOffById, link.SwitchOffReason) = (DateTime.UtcNow, actor, reason);
                await db.SaveChangesAsync();
                return link.Id;
            }
            if (link is not null) return Error.Conflict("FinanceLedger.DailyOn", link.CompanyId == companyId ? "This area is already connected." : "This area is connected to another company. Daily work can feed only one set of books.");
            var from = request.FromDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
            if (from < DateOnly.FromDateTime(DateTime.UtcNow)) return Error.Validation("FinanceLedger.DailyFrom", "Daily work can be connected from today or a later day. Earlier work belongs in the opening balances.");
            if (!await db.FinancePeriods.AnyAsync(item => item.CompanyId == companyId && item.StartDate <= from && item.EndDate >= from)) return Error.Validation("FinanceLedger.DailyFrom", "The company has no accounting month for that day.");
            if (await db.FinanceEvents.AnyAsync(item => item.CompanyId == companyId && item.SourceKey.StartsWith("sample:"))) return Error.Conflict("FinanceLedger.DailySample", "This company holds the sample story. Reset it first, or use another company.");
            var needed = Needs(area).Where(type => !db.FinancePostingRules.Any(rule => rule.CompanyId == companyId && rule.Type == type && rule.Status == FinanceDecision.Approved)).ToList();
            if (needed.Count > 0) return Error.Conflict("FinanceLedger.DailyRules", $"There is no approved posting rule for {string.Join(", ", needed.Select(type => FinanceEventTypes.Words(type)))}. Apply the newest industry pack first.");
            var made = new FinanceDailyLink { Id = Guid.NewGuid(), CompanyId = companyId, Area = area, FromDate = from, SwitchedOnAt = DateTime.UtcNow, SwitchedOnById = actor };
            db.FinanceDailyLinks.Add(made);
            await db.SaveChangesAsync();
            return made.Id;
        });

    private static FinanceEventType[] Needs(FinanceDailyArea area) => area switch
    {
        FinanceDailyArea.Materials => [FinanceEventType.GoodsReceived, FinanceEventType.QualityDecided, FinanceEventType.StockWrittenOff, FinanceEventType.StockFound],
        FinanceDailyArea.SupplierInvoices => [FinanceEventType.SupplierInvoiced],
        FinanceDailyArea.LandedCosts => [FinanceEventType.PurchaseCostAdded, FinanceEventType.LateCostAdded, FinanceEventType.PurchaseCostWithdrawn],
        FinanceDailyArea.Production => [FinanceEventType.BatchCharged, FinanceEventType.MaterialReturned, FinanceEventType.StockWrittenOff],
        FinanceDailyArea.FinishedGoods => [FinanceEventType.BatchCompleted, FinanceEventType.StockWrittenOff, FinanceEventType.StockFound],
        FinanceDailyArea.Sales => [FinanceEventType.GoodsDelivered, FinanceEventType.CustomerCredited, FinanceEventType.CustomerCreditCancelled],
        _ => [FinanceEventType.SupplierPaid, FinanceEventType.CreditorPaid, FinanceEventType.CustomerPaid],
    };

    // ---- What was kept ----

    public async Task<Result<Paginateable<List<FinanceDailyFactDto>>>> List(Guid companyId, FinanceDailyArea? area, FinanceDailyStatus? status, string search, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var term = search?.Trim().ToLower();
        var rows = db.FinanceDailyFacts.AsNoTracking().Where(item => item.CompanyId == companyId && (area == null || item.Area == area) && (status == null || item.Status == status)
            && (string.IsNullOrEmpty(term) || item.Reference.ToLower().Contains(term)));
        var found = await FinanceLedgerPages.Of(rows.OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Select(item => new { item.Facts, Dto = new FinanceDailyFactDto
        {
            Id = item.Id, Area = item.Area, Kind = item.Kind, SourceId = item.SourceId, Date = item.Date, Reference = item.Reference, Status = item.Status, Reason = item.Reason, AddedLate = item.AddedLate, CreatedAt = item.CreatedAt,
            CreatedBy = item.CreatedBy == null ? null : item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, SettledAt = item.SettledAt, SettledBy = item.SettledBy == null ? null : item.SettledBy.FirstName + " " + item.SettledBy.LastName,
        } }), page, pageSize);
        var keys = found.Data.SelectMany(item => item.Facts).ToList();
        var made = (await db.FinanceEvents.AsNoTracking().Where(item => item.CompanyId == companyId && keys.Contains(item.SourceKey)).Select(item => new { item.SourceKey, Dto = new FinanceDailyLedgerFactDto
        {
            Id = item.Id, Type = item.Type, Description = item.Description, Status = item.Status, WaitReason = item.WaitReason,
            Entry = db.FinanceEntries.Where(entry => entry.EventId == item.Id).Select(entry => new FinanceEntryLinkDto { Id = entry.Id, Number = entry.Number, Status = entry.Status }).FirstOrDefault(),
        } }).ToListAsync()).ToDictionary(item => item.SourceKey, item => item.Dto);
        foreach (var row in found.Data)
        {
            row.Dto.Facts = row.Facts.Select(key => made.GetValueOrDefault(key)).Where(item => item is not null).ToList();
            row.Dto.Reference ??= row.Dto.Facts.Select(item => item.Description).FirstOrDefault();
        }
        return new Paginateable<List<FinanceDailyFactDto>>
        {
            Data = found.Data.Select(item => item.Dto).ToList(), PageIndex = found.PageIndex, PageCount = found.PageCount, TotalRecordCount = found.TotalRecordCount,
            NumberOfPagesToShow = found.NumberOfPagesToShow, StartPageIndex = found.StartPageIndex, StopPageIndex = found.StopPageIndex,
        };
    }

    /// <summary>Settles what ORYX could not decide, or tries a waiting record again.</summary>
    public Task<Result<Guid>> Settle(Guid companyId, Guid id, SettleFinanceDailyFactRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanSettleFinanceDailyFact, actor, companyId, async () =>
        {
            var fact = await db.FinanceDailyFacts.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (fact is null) return NoFact;
            if (fact.Kind == FinanceDailyKind.PaymentApproved && request.Settlement == FinanceDailySettlement.TryAgain && fact.Status == FinanceDailyStatus.Settled)
            {
                // A payment closed by mistake waits for its confirmation again.
                (fact.Status, fact.Reason, fact.SettledAt, fact.SettledById) = (FinanceDailyStatus.Waiting, null, null, null);
            }
            else if (fact.Status is not (FinanceDailyStatus.Waiting or FinanceDailyStatus.NeedsPerson or FinanceDailyStatus.AwaitingPayment)) return Error.Conflict("FinanceLedger.DailySettled", "This record is already settled.");
            if (request.Settlement == FinanceDailySettlement.TryAgain) { (fact.Status, fact.NextAttemptAt) = (FinanceDailyStatus.Waiting, DateTime.UtcNow); await db.SaveChangesAsync(); return id; }
            var reason = request.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            if (request.Settlement == FinanceDailySettlement.WriteOff)
            {
                if (fact.Kind != FinanceDailyKind.DeliveryShort) return Error.Conflict("FinanceLedger.DailyWriteOff", "Only goods that did not reach the customer can be written off here.");
                var lost = await new FinanceDailyMapping(db, fact).LostInDelivery();
                lost.CreatedById = actor;
                await events.Record(lost);
                fact.Facts = [lost.SourceKey];
            }
            else if (request.Settlement != FinanceDailySettlement.Close) return Error.Validation("FinanceLedger.DailySettlement", "Choose what to do with this record.");
            (fact.Status, fact.Reason, fact.SettledAt, fact.SettledById) = (FinanceDailyStatus.Settled, reason, DateTime.UtcNow, actor);
            await db.SaveChangesAsync();
            return id;
        });

    // ---- Payments ----

    private static readonly FinanceDailyStatus[] Unpaid = [FinanceDailyStatus.AwaitingPayment];

    public async Task<Result<Paginateable<List<FinanceDailyPaymentDto>>>> Payments(Guid companyId, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var rows = from fact in db.FinanceDailyFacts.AsNoTracking()
                   join payment in db.Payments.IgnoreQueryFilters().IgnoreAutoIncludes() on fact.SourceId equals payment.Id
                   where fact.CompanyId == companyId && fact.Kind == FinanceDailyKind.PaymentApproved && Unpaid.Contains(fact.Status)
                   orderby fact.CreatedAt, fact.Id
                   select new { fact.Id, Payment = payment, Currency = payment.Currency.Symbol, By = payment.RecordedBy.FirstName + " " + payment.RecordedBy.LastName };
        var found = await FinanceLedgerPages.Of(rows, page, pageSize);
        var list = new List<FinanceDailyPaymentDto>();
        foreach (var row in found.Data)
        {
            var about = await About(row.Payment);
            list.Add(new()
            {
                FactId = row.Id, Reference = row.Payment.Reference, PaidTo = about.Name, For = about.Document, Received = row.Payment.PayableType == PayableType.CustomerInvoice, Amount = row.Payment.Amount, Currency = row.Currency,
                PaymentDate = DateOnly.FromDateTime(row.Payment.PaymentDate), RecordedBy = row.By, RecordedById = row.Payment.RecordedById,
            });
        }
        return new Paginateable<List<FinanceDailyPaymentDto>>
        {
            Data = list, PageIndex = found.PageIndex, PageCount = found.PageCount, TotalRecordCount = found.TotalRecordCount, NumberOfPagesToShow = found.NumberOfPagesToShow, StartPageIndex = found.StartPageIndex, StopPageIndex = found.StopPageIndex,
        };
    }

    private sealed record Paid(string Key, string Name, string Document, FinanceEventType Type);

    private async Task<Paid> About(Payment payment)
    {
        switch (payment.PayableType)
        {
            case PayableType.ShipmentInvoice:
                var invoice = await db.ShipmentInvoices.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.Id == payment.PayableId).Select(item => new { item.Code, item.SupplierId, item.Supplier.Name }).FirstOrDefaultAsync();
                return new(invoice?.SupplierId is { } supplier ? FinanceDailyKeys.Supplier(supplier) : null, invoice?.Name, invoice?.Code, FinanceEventType.SupplierPaid);
            case PayableType.PurchaseOrderInvoice:
                var order = await db.PurchaseOrderInvoices.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.Id == payment.PayableId).Select(item => new { item.Code, item.PurchaseOrder.SupplierId, item.PurchaseOrder.Supplier.Name }).FirstOrDefaultAsync();
                return new(order is null ? null : FinanceDailyKeys.Supplier(order.SupplierId), order?.Name, order?.Code, FinanceEventType.SupplierPaid);
            case PayableType.CustomerInvoice:
                var sale = await db.Invoices.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.Id == payment.PayableId).Select(item => new { item.Code, item.CustomerId, item.Customer.Name }).FirstOrDefaultAsync();
                return new(sale is null ? null : FinanceDailyKeys.Customer(sale.CustomerId), sale?.Name, sale?.Code, FinanceEventType.CustomerPaid);
            default:
                var sheet = await db.BillingSheets.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.Id == payment.PayableId).Select(item => item.Code).FirstOrDefaultAsync();
                return new(FinanceDailyKeys.Clearing, "Clearing and freight", sheet, FinanceEventType.CreditorPaid);
        }
    }

    /// <summary>
    /// Approving a payment is a promise; the books change when the money moves. The person who confirms it saw it on the bank
    /// account, and is not the one who recorded the payment.
    /// </summary>
    public Task<Result<Guid>> ConfirmPaid(Guid companyId, Guid id, ConfirmFinancePaymentRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanConfirmFinancePaymentPaid, actor, companyId, async () =>
        {
            var fact = await db.FinanceDailyFacts.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId && item.Kind == FinanceDailyKind.PaymentApproved);
            if (fact is null) return NoFact;
            if (fact.Status != FinanceDailyStatus.AwaitingPayment) return Error.Conflict("FinanceLedger.PaymentConfirmed", "This payment is already settled.");
            var payment = await db.Payments.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().FirstOrDefaultAsync(item => item.Id == fact.SourceId);
            if (payment is null || payment.Status != PaymentStatus.Approved || payment.DeletedAt is not null) return Error.Conflict("FinanceLedger.Payment", "The payment is no longer approved.");
            if (payment.RecordedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must confirm a payment you recorded.");
            if (!await db.FinancePeriods.AnyAsync(item => item.CompanyId == companyId && item.StartDate <= request.PaidOn && item.EndDate >= request.PaidOn)) return Error.Validation("FinanceLedger.PaidOn", "Choose the day the money moved, within the accounting months of the company.");
            if (request.PaidOn > DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1)) return Error.Validation("FinanceLedger.PaidOn", "The money cannot have moved yet on that day.");
            var about = await About(payment);
            var made = new FinanceEvent
            {
                CompanyId = companyId, Type = about.Type, SourceKey = FinanceDailyKeys.Payment(payment.Id), EffectKey = FinanceDailyKeys.Payment(payment.Id), Date = request.PaidOn, CreatedById = actor,
                Reference = payment.Reference.Length > 100 ? payment.Reference[..100] : payment.Reference, PartyKey = about.Key, PartyName = about.Name,
                Description = (about.Type == FinanceEventType.CustomerPaid ? "Received from " : "Paid to ") + $"{about.Name ?? "an unknown party"}{(about.Document is null ? "" : $" for {about.Document}")}",
                Amounts = [new() { Name = FinanceEventTypes.Money(about.Type), Amount = payment.Amount, CurrencyId = payment.CurrencyId }], Settles = await For(companyId, payment),
            };
            await events.Record(made);
            (fact.Status, fact.Reason, fact.Facts, fact.SettledAt, fact.SettledById) = (FinanceDailyStatus.Sent, $"Confirmed as paid on {request.PaidOn:d MMMM yyyy}.", [made.SourceKey], DateTime.UtcNow, actor);
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>The documents a payment is for, when the ledger knows them. Otherwise the money waits on the account of the party.</summary>
    private async Task<List<FinanceEventSettles>> For(Guid companyId, Payment payment)
    {
        if (payment.PayableType == PayableType.CustomerInvoice)
        {
            var list = await db.Invoices.IgnoreQueryFilters().Where(item => item.Id == payment.PayableId).Select(item => item.ProformaInvoice.AllocateProductionOrderId).FirstOrDefaultAsync();
            return await FinanceDailyMapping.Deliveries(db, companyId, [list], payment.CurrencyId);
        }
        List<string> keys;
        if (payment.PayableType == PayableType.BillingSheet)
        {
            var charges = payment.BillingSheetChargeId is { } one ? [one] : await db.BillingSheetCharges.IgnoreQueryFilters().Where(item => item.BillingSheetId == payment.PayableId && item.CurrencyId == payment.CurrencyId).Select(item => item.Id).ToListAsync();
            keys = await db.LandedCostCharges.Where(item => item.BillingSheetChargeId != null && charges.Contains(item.BillingSheetChargeId.Value) && item.LandedCost.CancelledAt == null && item.CurrencyId == payment.CurrencyId)
                .Select(item => new { item.LandedCostId, item.BillingSheetChargeId }).ToListAsync() is var found ? found.Select(item => FinanceDailyKeys.Charge(item.LandedCostId, item.BillingSheetChargeId!.Value)).ToList() : [];
        }
        else keys = payment.PayableType == PayableType.ShipmentInvoice ? [FinanceDailyKeys.SupplierInvoice(payment.PayableId, payment.CurrencyId)] : [];
        var known = await db.FinanceEvents.Where(item => item.CompanyId == companyId && keys.Contains(item.SourceKey) && item.Status != FinanceEventStatus.Dismissed).OrderBy(item => item.CreatedAt).Select(item => item.SourceKey).ToListAsync();
        return known.Select(key => new FinanceEventSettles { SourceKey = key }).ToList();
    }
}
