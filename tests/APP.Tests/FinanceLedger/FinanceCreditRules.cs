using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.Shipping;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;

namespace APP.Tests.FinanceLedger;

public abstract class FinanceCreditRules : FinanceCloseRules
{
    private protected static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow), November = new(2026, 11, 30);
    private protected static DateOnly Ago(int days) => Today.AddDays(-days);
    private static readonly FinanceDecisionRequest Why = new() { Reason = "Agreed on the phone" };
    private const FinanceDecision Yes = FinanceDecision.Approved, No = FinanceDecision.Rejected;

    private protected async Task<T> Credit<T>(Func<FinanceCredit, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, new(db))); }
    private protected async Task<T> Setup<T>(Func<FinanceCreditSetup, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private protected async Task<T> Collect<T>(Func<FinanceCollections, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private protected async Task<T> Dispute<T>(Func<FinanceDisputes, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private protected async Task<T> Loss<T>(Func<FinanceLosses, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, Facts(db), new(db))); }

    private protected FinanceEvent Sale(Guid id, string key, DateOnly date, decimal value, string party = "Buyer", Guid? currency = null, DateOnly? due = null)
    {
        var sale = New(id, FinanceEventType.GoodsDelivered, key, date, party, "sales", value, currency); sale.DueDate = due; return sale;
    }

    private protected FinanceEvent Money(Guid id, string key, DateOnly date, decimal value, string party = "Buyer", Guid? currency = null, params FinanceEventSettles[] settles) =>
        New(id, FinanceEventType.CustomerPaid, key, date, party, "received", value, currency, settles);

    private protected async Task<Guid> PartyOf(Guid id, string name) { await using var db = Books.Open(); return await db.FinanceParties.Where(item => item.CompanyId == id && item.Name == name).Select(item => item.Id).SingleAsync(); }
    private protected async Task<Guid> LineOf(Guid id, string document) => (await Items(id, FinanceItemArea.Customers, Today)).Single(item => item.Document == document).Id;

    private static AskFinanceCreditRuleRequest Rule(FinanceDeliveryAction action, int lateDays = 30, bool needsLimit = false, bool orders = true, bool outOfHolds = false, bool outOfReminders = true) => new()
    {
        FromDate = Today, Action = action, LateDays = lateDays, CountDelivered = true, CountOrders = orders, NeedsLimit = needsLimit, DisputedOutOfHolds = outOfHolds, DisputedOutOfReminders = outOfReminders, Reason = "Board decision",
    };

    /// <summary>Only one company may check deliveries, and tests on one database share it. So whoever checked before stops first.</summary>
    private protected async Task Set(Guid id, AskFinanceCreditRuleRequest rule)
    {
        await using (var db = Books.Open())
        {
            foreach (var other in await db.FinanceCreditRules.Where(item => item.CompanyId != id && item.Status == Yes && item.Action != FinanceDeliveryAction.Off).Select(item => item.CompanyId).Distinct().ToListAsync())
            {
                var off = new FinanceCreditRule { Id = Guid.NewGuid(), CompanyId = other, FromDate = Today, Action = FinanceDeliveryAction.Off, Reason = "The next test", CreatedAt = DateTime.UtcNow, CreatedById = Books.Maker };
                db.Add(off); await db.SaveChangesAsync();
                (off.Status, off.DecidedAt, off.DecidedById) = (Yes, DateTime.UtcNow, Books.Checker); await db.SaveChangesAsync();
            }
        }
        var asked = Good(await Setup(s => s.AskRule(id, rule, Books.Maker)));
        Good(await Setup(s => s.DecideRule(id, asked, Yes, null, Books.Checker)));
    }

    private protected async Task Limit(Guid id, Guid party, decimal? amount, Guid? currency = null)
    {
        var asked = Good(await Credit(c => c.AskLimit(id, new() { RequestId = Guid.NewGuid(), PartyId = party, FromDate = Today, Amount = amount, CurrencyId = currency ?? Books.Dollar, Reason = "Review" }, Books.Maker)));
        Good(await Credit(c => c.DecideLimit(id, asked, Yes, null, Books.Checker)));
    }

    private protected async Task<FinanceExposureDto> Exposure(Guid id, string name) => Good(await Credit(c => c.Customers(id, name, false, 1, 20, Books.Maker))).Data.Single().Exposure;

    private protected async Task Rates(Guid id)
    {
        var asked = Good(await Setup(s => s.AskRates(id, new() { FromDate = new(2026, 1, 1), NotDue = 0.5m, Days1To30 = 1, Days31To60 = 5, Days61To90 = 20, Over90 = 50, Basis = "Losses of the last three years" }, Books.Maker)));
        Refused(await Setup(s => s.DecideRates(id, asked, Yes, null, Books.Maker)), "FinanceLedger.OwnWork");
        Good(await Setup(s => s.DecideRates(id, asked, Yes, null, Books.Checker)));
    }

    // ---- Limits, exposure, holds ----

    protected async Task A_limit_needs_a_second_person_and_keeps_its_history()
    {
        var id = await Company("trading", Books.Dollar);
        await Say(Sale(id, "S-1", Ago(5), 600));
        var party = await PartyOf(id, "Buyer");
        AskFinanceCreditLimitRequest ask = new() { RequestId = Guid.NewGuid(), PartyId = party, FromDate = Today, Amount = 1_000, CurrencyId = Books.Dollar, Reason = "Yearly review" };
        Refused(await Credit(c => c.AskLimit(id, new() { RequestId = Guid.NewGuid(), PartyId = party, FromDate = Today.AddDays(-1), Amount = 1, CurrencyId = Books.Dollar, Reason = "X" }, Books.Maker)), "FinanceLedger.FromDate");
        Refused(await Credit(c => c.AskLimit(id, new() { RequestId = Guid.NewGuid(), PartyId = Guid.NewGuid(), FromDate = Today, Amount = 1, CurrencyId = Books.Dollar, Reason = "X" }, Books.Maker)), "FinanceLedger.Party");
        var first = Good(await Credit(c => c.AskLimit(id, ask, Books.Maker)));
        Assert.Equal(first, Good(await Credit(c => c.AskLimit(id, ask, Books.Maker))));
        ask.RequestId = Guid.NewGuid();
        Refused(await Credit(c => c.AskLimit(id, ask, Books.Maker)), "FinanceLedger.ChangeWaits");
        Refused(await Credit(c => c.DecideLimit(id, first, Yes, null, Books.Maker)), "FinanceLedger.OwnWork");
        // Nothing counts before it is approved.
        Assert.Null((await Exposure(id, "Buyer")).Limit);
        Good(await Credit(c => c.DecideLimit(id, first, Yes, null, Books.Checker)));
        await Limit(id, party, 500);
        var later = Good(await Credit(c => c.AskLimit(id, new() { RequestId = Guid.NewGuid(), PartyId = party, FromDate = Today.AddDays(3), Amount = 5_000, CurrencyId = Books.Dollar, Reason = "From next week" }, Books.Maker)));
        Good(await Credit(c => c.DecideLimit(id, later, Yes, null, Books.Checker)));
        var history = Good(await Credit(c => c.Limits(id, party, null, 1, 20, Books.Maker))).Data;
        Assert.Equal([(5_000m, false), (500m, true), (1_000m, false)], history.Select(item => (item.Amount!.Value, item.InUse)));
        var exposure = await Exposure(id, "Buyer");
        Assert.Equal((600m, 500m, true), (exposure.Total, exposure.Limit, exposure.OnHold));
        Assert.Equal("The customer owes 600.00 $ in total, and the limit is 500.00 $.", exposure.Reasons.Single());
        // Without a limit again.
        await Limit(id, party, null);
        Assert.Equal((null, false), ((await Exposure(id, "Buyer")).Limit, (await Exposure(id, "Buyer")).OnHold));
    }

    /// <summary>A commercial transaction of 30 packs for 3,000 dollars, of which 20 packs stand on a waybill.</summary>
    private protected async Task<(Customer Customer, Guid List, Guid Waybill)> Order(ShipmentWaybillStatus status, CommercialTransactionStatus deal = CommercialTransactionStatus.Approved)
    {
        await using var db = Books.Open();
        // Only what credit reads. The rest of daily work, such as batches and recipes, is left out, so its links are not checked here.
        await using var transaction = db.Database.IsNpgsql() ? await db.Database.BeginTransactionAsync() : null;
        if (transaction is not null) await db.Database.ExecuteSqlRawAsync("SET LOCAL session_replication_role = replica");
        var name = "Customer " + Guid.NewGuid().ToString("N")[..8];
        var customer = new Customer { Id = Guid.NewGuid(), Name = name, Email = "customer@example.test", Address = "Accra" };
        var (product, packing, note) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var order = new ProductionOrder { Id = Guid.NewGuid(), Code = "PO-" + name[^8..], CustomerId = customer.Id };
        var list = new AllocateProductionOrder { Id = Guid.NewGuid(), Code = "PL-" + name[^8..], ProductionOrderId = order.Id, Approved = true, CommercialClearedAt = DateTime.UtcNow };
        var trade = new CommercialTransaction { Id = Guid.NewGuid(), Code = "CT-" + name[^8..], CustomerId = customer.Id, Status = deal, ApprovedAt = DateTime.UtcNow, InvoiceCode = "INV-" + name[^8..] };
        var line = new CommercialTransactionLine { Id = Guid.NewGuid(), CommercialTransactionId = trade.Id, AllocateProductionOrderId = list.Id, ProductId = product, ProductPackingId = packing, Quantity = 30, UnitPrice = 100, Amount = 3_000, CurrencyId = Books.Dollar };
        var record = new LoadingRecord { Id = Guid.NewGuid(), Code = "LD-" + name[^8..], CommercialTransactionId = trade.Id, CustomerId = customer.Id, CompletedAt = DateTime.UtcNow,
            Lines = [new() { Id = Guid.NewGuid(), AllocateProductionOrderId = list.Id, ProductId = product, ProductPackingId = packing, FinishedGoodsTransferNoteId = note, PlannedPacks = 20, LoadedPacks = 20, UnitsPerPack = 100 }] };
        var waybill = new ShipmentWaybill { Id = Guid.NewGuid(), Code = "WB-" + name[^8..], LoadingRecordId = record.Id, Status = status, IssuedAt = DateTime.UtcNow, DispatchedAt = status == ShipmentWaybillStatus.ReadyForDispatch ? null : DateTime.UtcNow,
            Lines = [new() { Id = Guid.NewGuid(), LoadingRecordLineId = record.Lines[0].Id, LoadedPacks = 20 }] };
        db.AddRange(customer, order, list, trade, line, record, waybill);
        await db.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        return (customer, list.Id, waybill.Id);
    }

    /// <summary>Example: 4,000 open + 25,000 cedis at 12.50 (2,000) + 2,000 delivered and not invoiced + 1,000 ordered = 9,000 of a limit of 10,000.</summary>
    protected async Task What_a_customer_owes_in_total_is_open_items_deliveries_and_orders_once()
    {
        var id = await Company("trading", Books.Dollar);
        await Books.Rate(12m, Ago(20), id); await Books.Rate(12.5m, Today, id);
        var (customer, list, waybill) = await Order(ShipmentWaybillStatus.Dispatched);
        FinanceEvent Of(FinanceEvent fact) { (fact.PartyKey, fact.PartyName) = ($"customer:{customer.Id}", customer.Name); return fact; }
        await Say(Of(Sale(id, "OLD-1", Ago(20), 4_000, due: Today.AddDays(10))), Of(Sale(id, "OLD-2", Ago(20), 25_000, currency: Books.Cedi, due: Today.AddDays(10))));
        await Limit(id, await PartyOf(id, customer.Name), 10_000);
        var seen = await Exposure(id, customer.Name);
        Assert.Equal((6_000m, 2_000m, 1_000m, 9_000m, false), (seen.OpenItems, seen.Delivered, seen.Orders, seen.Total, seen.OnHold));

        // The delivery reaches the books: it moves from one part to the other and never counts twice.
        var delivery = Of(Sale(id, "INV-" + customer.Name[^8..], Today, 2_000, due: Today.AddDays(30)));
        delivery.SourceKey = $"delivery:{list}:{waybill}:1:{Books.Dollar}";
        await Say(delivery);
        seen = await Exposure(id, customer.Name);
        Assert.Equal((8_000m, 0m, 1_000m, 9_000m), (seen.OpenItems, seen.Delivered, seen.Orders, seen.Total));

        await Say(Of(Sale(id, "OLD-3", Today, 1_000.01m, due: Today.AddDays(30))));
        Assert.True((await Exposure(id, customer.Name)).OnHold);
        Assert.Equal(customer.Name, Assert.Single(Good(await Credit(c => c.Customers(id, null, true, 1, 20, Books.Maker))).Data).Name);
        // Each part is a setting of the company.
        await Set(id, Rule(FinanceDeliveryAction.Off, orders: false));
        seen = await Exposure(id, customer.Name);
        Assert.Equal((0m, 9_000.01m, false), (seen.Orders, seen.Total, seen.OnHold));
        // The same limit in cedis: 9,000.01 dollars are 112,500.13 cedis.
        await Limit(id, await PartyOf(id, customer.Name), 112_500, Books.Cedi);
        seen = await Exposure(id, customer.Name);
        Assert.True(seen.OnHold); Assert.Equal("GH₵", seen.Currency.Symbol); Assert.InRange(seen.Total, 112_500.10m, 112_500.15m);
    }

    protected async Task Late_invoices_put_a_customer_on_hold_unless_money_or_a_dispute_covers_them()
    {
        var id = await Company("trading", Books.Dollar);
        await Say(Sale(id, "S-1", Ago(60), 500, due: Ago(31)), Sale(id, "S-2", Ago(60), 300, due: Ago(30)));
        var seen = await Exposure(id, "Buyer");
        Assert.Equal((31, true, "1 invoice is more than 30 days late."), (seen.DaysLate, seen.OnHold, seen.Reasons.Single()));
        // Money that nobody matched yet may be for it.
        await Say(Money(id, "M-1", Ago(1), 500));
        Assert.False((await Exposure(id, "Buyer")).OnHold);
        await Say(Sale(id, "S-3", Ago(60), 200, due: Ago(45)));
        Assert.True((await Exposure(id, "Buyer")).OnHold);
        // A dispute leaves it out only when the company says so.
        Good(await Dispute(d => d.Open(id, new() { RequestId = Guid.NewGuid(), EntryLineId = LineOf(id, "S-3").Result, Amount = 200, OpenedOn = Today, Reason = "Broken on arrival", OwnerId = Books.Checker }, Books.Maker)));
        Assert.True((await Exposure(id, "Buyer")).OnHold);
        await Set(id, Rule(FinanceDeliveryAction.Off, outOfHolds: true));
        Assert.False((await Exposure(id, "Buyer")).OnHold);
        await Set(id, Rule(FinanceDeliveryAction.Off, outOfHolds: true, needsLimit: true));
        Assert.Equal("The customer has no credit limit.", (await Exposure(id, "Buyer")).Reasons.Single());
    }

    /// <summary>The link that dispatch uses, with the services as the application registers them.</summary>
    private protected FinanceDeliveryCredit Link(bool enabled = true, Func<ApplicationDbContext> open = null, TimeSpan? patience = null) => new(new ServiceCollection()
        .AddScoped(_ => (open ?? Books.Open)()).AddScoped(provider => new FinanceLedgerService(provider.GetRequiredService<ApplicationDbContext>())).AddScoped<FinanceCreditChecks>().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
        Options.Create(new FinanceLedgerOptions { Enabled = enabled }), NullLogger<FinanceDeliveryCredit>.Instance) { Patience = patience ?? TimeSpan.FromSeconds(30) };

    private protected async Task<FinanceDeliveryCreditDto> Before(FinanceDeliveryKind kind, Guid what) { await using var db = Books.Open(); return Good(await new FinanceCreditChecks(db, new(db)).Preview(kind, what)); }

    protected async Task A_delivery_of_a_customer_on_hold_is_warned_stopped_or_released()
    {
        var id = await Company("trading", Books.Dollar);
        var (customer, _, waybill) = await Order(ShipmentWaybillStatus.ReadyForDispatch);
        await Set(id, Rule(FinanceDeliveryAction.Off));
        var ask = Good(await Credit(c => c.AskLimit(id, new() { RequestId = Guid.NewGuid(), CustomerId = customer.Id, FromDate = Today, Amount = 2_500, CurrencyId = Books.Dollar, Reason = "New customer" }, Books.Maker)));
        Good(await Credit(c => c.DecideLimit(id, ask, Yes, null, Books.Checker)));
        async Task<List<FinanceCreditCheckDto>> Log() => Good(await Credit(c => c.Checks(id, null, 1, 50, Books.Maker))).Data;

        // Off, which is how every company starts: nothing is asked and nothing is written.
        Assert.Null(await Link().Refused(FinanceDeliveryKind.Waybill, waybill));
        Assert.Null((await Before(FinanceDeliveryKind.Waybill, waybill)).Detail);
        Assert.Empty(await Log());

        await Set(id, Rule(FinanceDeliveryAction.Warn));
        var told = await Before(FinanceDeliveryKind.Waybill, waybill);
        Assert.Equal((FinanceDeliveryAction.Warn, "The customer is over the credit limit. You can still dispatch. Finance will see that it left."), (told.Action, told.Detail));
        Assert.Null(await Link().Refused(FinanceDeliveryKind.Waybill, waybill));

        await Set(id, Rule(FinanceDeliveryAction.Stop));
        var stopped = await Link().Refused(FinanceDeliveryKind.Waybill, waybill);
        Assert.Equal(("FinanceLedger.CreditHold", "The customer is over the credit limit. These goods cannot leave until finance releases the customer."), (stopped.Code, stopped.Description));
        // With the module off, the same data stops nothing.
        Assert.Null(await Link(enabled: false).Refused(FinanceDeliveryKind.Waybill, waybill));

        var party = await PartyOf(id, customer.Name);
        AskFinanceCreditReleaseRequest release = new() { RequestId = Guid.NewGuid(), PartyId = party, UntilDate = Today.AddDays(2), UpTo = 2_999, CurrencyId = Books.Dollar, Reason = "Pays on Friday" };
        var small = Good(await Credit(c => c.AskRelease(id, release, Books.Maker)));
        Assert.NotNull(await Link().Refused(FinanceDeliveryKind.Waybill, waybill));
        Refused(await Credit(c => c.DecideRelease(id, small, Yes, null, Books.Maker)), "FinanceLedger.OwnWork");
        Good(await Credit(c => c.DecideRelease(id, small, Yes, null, Books.Checker)));
        // The customer owes 3,000 in total, so a release up to 2,999 is not enough.
        Assert.NotNull(await Link().Refused(FinanceDeliveryKind.Waybill, waybill));
        (release.RequestId, release.UpTo, release.CurrencyId) = (Guid.NewGuid(), null, null);
        var full = Good(await Credit(c => c.AskRelease(id, release, Books.Maker)));
        Good(await Credit(c => c.DecideRelease(id, full, Yes, null, Books.Checker)));
        Assert.Null(await Link().Refused(FinanceDeliveryKind.Waybill, waybill));
        Assert.Null((await Before(FinanceDeliveryKind.Waybill, waybill)).Detail);
        Refused(await Credit(c => c.EndRelease(id, full, new(), Books.Maker)), "FinanceLedger.Reason");
        Good(await Credit(c => c.EndRelease(id, full, Why, Books.Maker)));
        Refused(await Credit(c => c.EndRelease(id, full, Why, Books.Maker)), "FinanceLedger.Release");
        Assert.NotNull(await Link().Refused(FinanceDeliveryKind.Waybill, waybill));

        FinanceCreditOutcome warned = FinanceCreditOutcome.Warned, stop = FinanceCreditOutcome.Stopped;
        Assert.Equal([stop, FinanceCreditOutcome.Released, stop, stop, stop, warned], (await Log()).Select(item => item.Outcome));
        // Finance sees the amounts; the person who dispatches does not.
        Assert.Contains("3,000.00", (await Log())[0].Detail);
        // A delivery that has left, or that does not exist, is not looked at.
        var (_, _, gone) = await Order(ShipmentWaybillStatus.Dispatched);
        Assert.Null(await Link().Refused(FinanceDeliveryKind.Waybill, gone)); Assert.Null(await Link().Refused(FinanceDeliveryKind.PackingList, Guid.NewGuid()));
        await Set(id, Rule(FinanceDeliveryAction.Off));
    }

    protected async Task Whatever_goes_wrong_in_finance_the_goods_leave()
    {
        var id = await Company("trading", Books.Dollar);
        var (customer, _, waybill) = await Order(ShipmentWaybillStatus.ReadyForDispatch);
        await Set(id, Rule(FinanceDeliveryAction.Stop, needsLimit: true));
        Assert.NotNull(await Link().Refused(FinanceDeliveryKind.Waybill, waybill));
        Assert.Null(await Link(open: () => throw new InvalidOperationException("The database is away.")).Refused(FinanceDeliveryKind.Waybill, waybill));
        using var never = new ManualResetEventSlim();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Null(await Link(open: () => { never.Wait(TimeSpan.FromSeconds(20)); return Books.Open(); }, patience: TimeSpan.FromMilliseconds(200)).Refused(FinanceDeliveryKind.Waybill, waybill));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10)); never.Set();

        // A limit in a currency without a rate cannot be compared. The goods leave and finance sees why.
        await Set(id, Rule(FinanceDeliveryAction.Stop));
        var ask = Good(await Credit(c => c.AskLimit(id, new() { RequestId = Guid.NewGuid(), CustomerId = customer.Id, FromDate = Today, Amount = 1, CurrencyId = Books.Cedi, Reason = "New" }, Books.Maker)));
        Good(await Credit(c => c.DecideLimit(id, ask, Yes, null, Books.Checker)));
        Assert.Null(await Link().Refused(FinanceDeliveryKind.Waybill, waybill));
        Assert.Equal(FinanceCreditOutcome.NotWorkedOut, Good(await Credit(c => c.Checks(id, null, 1, 50, Books.Maker))).Data[0].Outcome);
        await Set(id, Rule(FinanceDeliveryAction.Off));
    }

    protected async Task Only_one_company_checks_deliveries_and_a_change_needs_two_people()
    {
        var (first, second) = (await Company("trading", Books.Dollar), await Company("trading", Books.Dollar));
        var now = Good(await Setup(s => s.Rules(first, Books.Maker)));
        Assert.Equal((FinanceDeliveryAction.Off, 30, true, true, false, true), (now.Now.Action, now.Now.LateDays, now.Now.CountDelivered, now.Now.CountOrders, now.Now.DisputedOutOfHolds, now.Now.DisputedOutOfReminders));
        await Set(first, Rule(FinanceDeliveryAction.Warn));
        var asked = await Setup(s => s.AskRule(second, Rule(FinanceDeliveryAction.Stop), Books.Maker));
        Refused(asked, "FinanceLedger.CreditElsewhere");
        var off = Good(await Setup(s => s.AskRule(first, Rule(FinanceDeliveryAction.Off), Books.Maker)));
        Refused(await Setup(s => s.AskRule(first, Rule(FinanceDeliveryAction.Off), Books.Maker)), "FinanceLedger.ChangeWaits");
        Refused(await Setup(s => s.DecideRule(first, off, Yes, null, Books.Maker)), "FinanceLedger.OwnWork");
        Good(await Setup(s => s.DecideRule(first, off, Yes, null, Books.Checker)));
        Assert.Equal((FinanceDeliveryAction.Off, 2), ((await Setup(s => s.Rules(first, Books.Maker))).Value.Now.Action, (await Setup(s => s.Rules(first, Books.Maker))).Value.History.Count));
        await Set(second, Rule(FinanceDeliveryAction.Stop)); await Set(second, Rule(FinanceDeliveryAction.Off));
    }

    // ---- Collections ----

    protected async Task Reminders_go_level_by_level_and_only_a_person_sends_them()
    {
        var id = await Company("trading", Books.Dollar);
        await Say(Sale(id, "S-1", Ago(80), 700, due: Ago(65)), Sale(id, "S-2", Ago(40), 300, due: Ago(10)), Sale(id, "S-3", Ago(5), 50, due: Today.AddDays(9)));
        var party = await PartyOf(id, "Buyer");
        Assert.Null(Good(await Collect(c => c.Worklist(id, Books.Maker))).Rows.Single().NextLevel);
        Good(await Setup(s => s.AddUsualLevels(id, Books.Maker)));
        Refused(await Setup(s => s.AddUsualLevels(id, Books.Maker)), "FinanceLedger.ReminderLevel");
        var row = Good(await Collect(c => c.Worklist(id, Books.Maker))).Rows.Single();
        // 65 days late, and still the first level first.
        Assert.Equal((1_050m, 1_000m, 65, 700m, 300m, 50m, 1), (row.Total, row.Late, row.DaysLate, row.Days61To90, row.Days1To30, row.NotDue, row.NextLevel));

        var draft = Good(await Collect(c => c.Draft(id, party, 1, Books.Maker)));
        Assert.Equal(["S-1", "S-2"], draft.Items.Select(item => item.Document));
        Assert.Contains("1,000.00 $", draft.Body); Assert.DoesNotContain("{", draft.Subject + draft.Body);
        PrepareFinanceReminderRequest ask = new() { RequestId = Guid.NewGuid(), PartyId = party, Level = 1, Subject = draft.Subject, Body = draft.Body + "\nThank you." };
        var made = Good(await Collect(c => c.Prepare(id, ask, Books.Maker)));
        Assert.Equal(made, Good(await Collect(c => c.Prepare(id, ask, Books.Maker))));
        ask.RequestId = Guid.NewGuid();
        Refused(await Collect(c => c.Prepare(id, ask, Books.Maker)), "FinanceLedger.ReminderWaits");
        Assert.Equal((true, null), (Good(await Collect(c => c.Worklist(id, Books.Maker))).Rows.Single() is var waits && waits.ReminderWaits, waits.LastReminderOn));
        Refused(await Collect(c => c.Confirm(id, made, new() { SentOn = Today }, Books.Maker)), "FinanceLedger.SentHow");
        Good(await Collect(c => c.Confirm(id, made, new() { SentOn = Today, SentHow = "Email to accounts" }, Books.Maker)));
        Refused(await Collect(c => c.Cancel(id, made, Why, Books.Maker)), "FinanceLedger.Reminder");
        row = Good(await Collect(c => c.Worklist(id, Books.Maker))).Rows.Single();
        // The next level is due only after the days between the two levels.
        Assert.Equal((Today, 1, null, false), (row.LastReminderOn, row.LastReminderLevel, row.NextLevel, row.ReminderWaits));
        ask.Level = 2; made = Good(await Collect(c => c.Prepare(id, ask, Books.Maker)));
        Good(await Collect(c => c.Cancel(id, made, Why, Books.Maker)));
        Assert.Equal([FinanceReminderStatus.Sent, FinanceReminderStatus.Cancelled], Good(await Collect(c => c.Reminders(id, party, null, 1, 20, Books.Maker))).Data.Select(item => item.Status));

        // A disputed amount is not asked for, and neither is money that is here already.
        var line = await LineOf(id, "S-1");
        Good(await Dispute(d => d.Open(id, new() { RequestId = Guid.NewGuid(), EntryLineId = line, Amount = 600, OpenedOn = Today, Reason = "Price", OwnerId = Books.Checker }, Books.Maker)));
        Assert.Equal([("S-1", 100m, 600m), ("S-2", 300m, 0m)], Good(await Collect(c => c.Draft(id, party, 1, Books.Maker))).Items.Select(item => (item.Document, item.Open, item.Disputed)));
        await Say(Money(id, "M-1", Today, 1_000));
        Refused(await Collect(c => c.Draft(id, party, 1, Books.Maker)), "FinanceLedger.Unmatched");
        Assert.Null(Good(await Collect(c => c.Worklist(id, Books.Maker))).Rows.Single().NextLevel);
    }

    public static TheoryData<int, int?, int?, int?> Levels => new() { { 6, null, null, null }, { 7, null, null, 1 }, { 90, null, null, 1 }, { 90, 1, 22, null }, { 90, 1, 23, 2 }, { 29, 1, 23, null }, { 90, 2, 30, 3 }, { 90, 3, 90, null } };

    [Theory, MemberData(nameof(Levels))]
    public void The_next_level_follows_the_last(int late, int? last, int? daysAgo, int? next) =>
        Assert.Equal(next, FinanceCollections.Next([new() { Level = 1, DaysLate = 7 }, new() { Level = 2, DaysLate = 30 }, new() { Level = 3, DaysLate = 60 }], late, last, daysAgo is { } days ? Ago(days) : null, Today));

    protected async Task A_promise_is_kept_only_by_money_that_came_in_after_it()
    {
        var id = await Company("trading", Books.Dollar);
        async Task Now(FinanceEvent fact) { Assert.True(await Fact(f => f.Record(fact))); await PostAll(DateTime.UtcNow); }
        await Now(Sale(id, "S-1", Ago(40), 1_000)); await Now(Money(id, "EARLY", Ago(1), 100));
        var party = await PartyOf(id, "Buyer");
        CreateFinancePromiseRequest ask = new() { RequestId = Guid.NewGuid(), PartyId = party, Date = Today, Contact = "Accounts", Text = "Will pay", Amount = 500, CurrencyId = Books.Dollar, PromisedOn = Today };
        var promise = Good(await Collect(c => c.AddPromise(id, ask, Books.Maker)));
        async Task<FinanceCollectionNoteDto> Seen() => Good(await Collect(c => c.Notes(id, party, 1, 20, Books.Maker))).Data.Single(item => item.Id == promise);
        Assert.Equal((FinancePromiseState.Open, 0m), ((await Seen()).State, (await Seen()).Received));
        ask.RequestId = Guid.NewGuid();
        Refused(await Collect(c => c.AddPromise(id, ask, Books.Maker)), "FinanceLedger.Promise");
        await Now(Money(id, "M-1", Today, 200));
        Assert.Equal((FinancePromiseState.Open, 200m), ((await Seen()).State, (await Seen()).Received));
        await Now(Money(id, "M-2", Today, 300));
        Assert.Equal((FinancePromiseState.Kept, 500m), ((await Seen()).State, (await Seen()).Received));
        Refused(await Collect(c => c.CancelPromise(id, promise, Why, Books.Maker)), "FinanceLedger.Promise");
        // The next promise starts from nothing.
        promise = Good(await Collect(c => c.AddPromise(id, ask, Books.Maker)));
        Assert.Equal((FinancePromiseState.Open, 0m), ((await Seen()).State, (await Seen()).Received));
        Good(await Collect(c => c.CancelPromise(id, promise, Why, Books.Maker)));
        Assert.Equal(FinancePromiseState.Cancelled, (await Seen()).State);
        Good(await Collect(c => c.AddNote(id, new() { RequestId = Guid.NewGuid(), PartyId = party, Date = Today, Text = "Asked for a copy", NextOn = Today.AddDays(4) }, Books.Maker)));
        var row = Good(await Collect(c => c.Worklist(id, Books.Maker))).Rows.Single();
        Assert.Equal((FinancePromiseState.Kept, Today.AddDays(4)), (row.Promise, row.NextOn));
        // After its day, less than promised is part kept and nothing is broken.
        FinanceCollectionNote old = new() { PromisedAmount = 10, PromisedOn = Ago(1) };
        Assert.Equal([FinancePromiseState.Broken, FinancePromiseState.PartKept, FinancePromiseState.Kept], new[] { 0m, 9.99m, 10m }.Select(sum => FinanceCollections.State(old, sum, Today)));
    }

    protected async Task A_statement_adds_up_in_each_currency_and_leaves_exchange_differences_out()
    {
        var id = await Company("trading", Books.Dollar);
        await Books.Rate(12m, Day(1, 10), id); await Books.Rate(12.5m, Day(2, 10), id);
        await Say(Sale(id, "S-1", Day(1, 10), 1_000), Sale(id, "S-2", Day(1, 10), 6_000, currency: Books.Cedi, due: Day(2, 9)), Sale(id, "S-3", Day(2, 1), 250), Money(id, "M-1", Day(2, 10), 2_500, currency: Books.Cedi, settles: For("S-2")), Money(id, "M-2", Day(2, 10), 400, settles: For("S-1")));
        var party = await PartyOf(id, "Buyer");
        var statement = Good(await Collect(c => c.Statement(id, party, Day(2, 1), Day(2, 28), Books.Maker)));
        Assert.Equal([("Ghanaian Cedi", 6_000m, 0m, 2_500m, 3_500m), ("US Dollar", 1_000m, 250m, 400m, 850m)], statement.Parts.Select(part => (part.Currency.Name, part.Opening, part.Charged, part.Paid, part.Closing)));
        Assert.All(statement.Parts, part => { Assert.Equal(part.Closing, part.Total); Assert.Equal(part.Closing, part.Lines[^1].Balance); });
        Assert.Equal((3_500m, 0m), (statement.Parts[0].Days1To30, statement.Parts[0].NotDue));

        // Dollars set against an invoice in cedis leave both sections.
        await Say(Money(id, "M-3", Day(3, 1), 240));
        var (invoice, money) = (await LineOf(id, "S-2"), await LineOf(id, "M-3"));
        // 2,400 cedis at the 12 of the invoice are the 200 dollars, so no exchange difference is left.
        Good(await Open(o => o.Match(id, Pair(Day(3, 1), 0, (invoice, 2_400), (money, 200)), Books.Maker)));
        statement = Good(await Collect(c => c.Statement(id, party, Day(1, 1), Day(3, 31), Books.Maker)));
        Assert.All(statement.Parts, part => Assert.Equal((part.Closing, part.Total), (part.Opening + part.Charged - part.Paid, part.Closing)));
        Refused(await Collect(c => c.Statement(id, party, Day(3, 1), Day(2, 1), Books.Maker)), "FinanceLedger.StatementDays");
    }

    // ---- Disputes ----

    protected async Task A_dispute_has_an_owner_and_ends_once()
    {
        var id = await Company("trading", Books.Dollar);
        await Say(Sale(id, "S-1", Ago(10), 500), Money(id, "M-1", Ago(9), 100, settles: For("S-1")), Money(id, "FREE", Ago(1), 5));
        OpenFinanceDisputeRequest ask = new() { RequestId = Guid.NewGuid(), EntryLineId = await LineOf(id, "S-1"), Amount = 401, OpenedOn = Today, Reason = "Short delivery", OwnerId = Books.Checker };
        Refused(await Dispute(d => d.Open(id, ask, Books.Maker)), "FinanceLedger.DisputeAmount");
        ask.Amount = 150; ask.OwnerId = await Books.Person(Keys);
        Refused(await Dispute(d => d.Open(id, ask, Books.Maker)), "FinanceLedger.DisputeOwner");
        ask.OwnerId = Books.Checker;
        var made = Good(await Dispute(d => d.Open(id, ask, Books.Maker)));
        ask.RequestId = Guid.NewGuid();
        Refused(await Dispute(d => d.Open(id, ask, Books.Maker)), "FinanceLedger.Dispute");
        ask.EntryLineId = await LineOf(id, "FREE");
        Refused(await Dispute(d => d.Open(id, ask, Books.Maker)), "FinanceLedger.Item");
        Assert.Equal(150m, Good(await Collect(c => c.Worklist(id, Books.Maker))).Rows.Single().Disputed);
        Good(await Dispute(d => d.Assign(id, made, new() { OwnerId = Books.Maker, Version = 0 }, Books.Maker)));
        SettleFinanceDisputeRequest end = new() { Outcome = FinanceDisputeOutcome.CreditGiven, OutcomeText = "Credit note follows", SettledOn = Today, Version = 0 };
        Refused(await Dispute(d => d.Settle(id, made, end, Books.Maker)), "FinanceLedger.Changed");
        end.Version = 1; Good(await Dispute(d => d.Settle(id, made, end, Books.Maker)));
        end.Version = 2; Refused(await Dispute(d => d.Settle(id, made, end, Books.Maker)), "FinanceLedger.Dispute");
        var shown = Good(await Dispute(d => d.List(id, null, null, Books.Maker)));
        Assert.Equal((FinanceDisputeStatus.Settled, 400m, 2), (shown.Rows.Single().Status, shown.Rows.Single().Open, shown.People.Count));
        Assert.Equal(0m, Good(await Collect(c => c.Worklist(id, Books.Maker))).Rows.Single().Disputed);
    }

    // ---- Expected losses ----

    /// <summary>
    /// Example on 30 November: 10,000 not due at 0.5% is 50; 2,000 45 days late at 5% is 100; 1,000 over 90 days less 400 not matched is 600, at 50% is 300.
    /// Together 450. The last customer is assessed at 600 in place of 300, so the allowance is 750.
    /// </summary>
    protected async Task Expected_losses_follow_the_rates_the_assessment_and_a_second_person()
    {
        var id = await Company("trading", Books.Dollar);
        await Say(Sale(id, "S-1", new(2026, 11, 20), 10_000, "Good payer", due: new(2026, 12, 20)), Sale(id, "S-2", new(2026, 9, 1), 2_000, "Slow payer", due: November.AddDays(-45)), Sale(id, "S-3", new(2026, 5, 1), 1_000, "Lost payer"), Money(id, "M-1", new(2026, 6, 1), 400, "Lost payer"));
        PrepareFinanceLossRequest ask = new() { RequestId = Guid.NewGuid(), Date = November };
        Refused(await Loss(l => l.Prepare(id, ask, Books.Maker)), "FinanceLedger.LossRates");
        var period = await Period(id, 11);
        Assert.Equal((FinanceCloseState.ToSign, "Customers owe money, and there are no approved loss rates."), ((await Check(id, period, "expected-losses")).State, (await Check(id, period, "expected-losses")).Detail));
        await Rates(id);
        ask.Date = new(2026, 11, 29); Refused(await Loss(l => l.Prepare(id, ask, Books.Maker)), "FinanceLedger.LossDate"); ask.Date = November;
        var draft = Good(await Loss(l => l.Draft(id, ask, Books.Maker)));
        Assert.Equal([("Good payer", 50m), ("Lost payer", 300m), ("Slow payer", 100m)], draft.Rows.Select(row => (row.Name, row.ByRates)));
        Assert.Equal((450m, 0m, 600m), (draft.Needed, draft.Held, draft.Rows[1].Over90));

        ask.Assessed = [new() { PartyId = await PartyOf(id, "Lost payer"), Amount = 601, Reason = "In liquidation" }];
        Refused(await Loss(l => l.Prepare(id, ask, Books.Maker)), "FinanceLedger.LossAssessment");
        ask.Assessed[0].Amount = 600;
        var run = Good(await Loss(l => l.Prepare(id, ask, Books.Maker)));
        Refused(await Loss(l => l.Decide(id, run, Yes, null, Books.Maker)), "FinanceLedger.OwnWork");
        Assert.Contains("wait for approval", (await Check(id, period, "expected-losses")).Detail);
        // An invoice that arrives in between: what was prepared is no longer right.
        await Say(Sale(id, "S-4", new(2026, 11, 25), 1_000, "Good payer", due: new(2026, 12, 25)));
        Refused(await Loss(l => l.Decide(id, run, Yes, null, Books.Checker)), "FinanceLedger.LossChanged");
        Good(await Loss(l => l.Decide(id, run, No, Why, Books.Checker)));
        ask.RequestId = Guid.NewGuid(); run = Good(await Loss(l => l.Prepare(id, ask, Books.Maker)));
        Good(await Loss(l => l.Decide(id, run, Yes, null, Books.Checker)));
        ask.RequestId = Guid.NewGuid(); Refused(await Loss(l => l.Prepare(id, ask, Books.Maker)), "FinanceLedger.LossWaits");
        await PostAll();
        var balances = await Books.Balances(id, November);
        Assert.Equal((-755m, 755m), (balances["Expected losses on customers"], balances["Expected losses on customer balances"]));
        Assert.Equal(FinanceCloseState.Ready, (await Check(id, period, "expected-losses")).State);

        // The assessment is taken back: only the change of 300 is posted.
        ask.Assessed = []; run = Good(await Loss(l => l.Prepare(id, ask, Books.Maker)));
        Good(await Loss(l => l.Decide(id, run, Yes, null, Books.Checker))); await PostAll();
        Assert.Equal(-455m, (await Books.Balances(id, November))["Expected losses on customers"]);
        // Nothing changed since: approved without an entry.
        ask.RequestId = Guid.NewGuid(); run = Good(await Loss(l => l.Prepare(id, ask, Books.Maker))); Good(await Loss(l => l.Decide(id, run, Yes, null, Books.Checker)));
        var shown = Good(await Loss(l => l.Runs(id, 1, 20, Books.Maker))).Data;
        Assert.Equal((null, 4), (shown.Single(item => item.Id == run).Entry, shown.Count));
        ask.RequestId = Guid.NewGuid(); ask.Date = new(2026, 10, 31);
        Refused(await Loss(l => l.Prepare(id, ask, Books.Maker)), "FinanceLedger.LossDate");
        // What customers owe on the day changed later: the close asks again.
        await Say(Money(id, "M-2", new(2026, 11, 28), 10_000, "Good payer", settles: For("S-1")));
        Assert.Contains("changed after", (await Check(id, period, "expected-losses")).Detail);
        await Agrees(id, November, End);
    }

    /// <summary>6,000 cedis recorded at 12 are 500 dollars. Written off at 12.50 they use 480 of the allowance, and 20 are an exchange loss. 3,000 of them come back: 240.</summary>
    protected async Task A_write_off_uses_the_allowance_and_can_come_back()
    {
        var id = await Company("trading", Books.Dollar);
        await Books.Rate(12m, Day(1, 10), id); await Books.Rate(12.5m, Day(3, 10), id);
        await Say(Sale(id, "S-1", Day(1, 10), 6_000, currency: Books.Cedi));
        AskFinanceWriteOffRequest ask = new() { RequestId = Guid.NewGuid(), EntryLineId = await LineOf(id, "S-1"), Amount = 6_001, Date = Day(3, 10), Reason = "Closed its doors" };
        Refused(await Loss(l => l.AskWriteOff(id, ask, Books.Maker)), "FinanceLedger.WriteOffAmount");
        ask.Amount = 6_000; ask.Date = Day(1, 9);
        Refused(await Loss(l => l.AskWriteOff(id, ask, Books.Maker)), "FinanceLedger.WriteOffDate");
        ask.Date = Day(3, 10);
        var lost = Good(await Loss(l => l.AskWriteOff(id, ask, Books.Maker)));
        Refused(await Loss(l => l.DecideWriteOff(id, lost, Yes, null, Books.Maker)), "FinanceLedger.OwnWork");
        AskFinanceWriteOffRecoveryRequest back = new() { RequestId = Guid.NewGuid(), WriteOffId = lost, Amount = 3_000, Date = Day(3, 11), Reason = "Paid by the liquidator" };
        Refused(await Loss(l => l.AskRecovery(id, back, Books.Maker)), "FinanceLedger.WriteOff");
        Good(await Loss(l => l.DecideWriteOff(id, lost, Yes, null, Books.Checker)));
        ask.RequestId = Guid.NewGuid(); Refused(await Loss(l => l.AskWriteOff(id, ask, Books.Maker)), "FinanceLedger.ChangeWaits");
        await PostAll();
        Assert.Empty(await Items(id, FinanceItemArea.Customers, Day(3, 10)));
        var balances = await Books.Balances(id, Day(3, 10));
        Assert.Equal((480m, 20m), (balances["Expected losses on customers"], balances["Exchange gains and losses"]));
        Assert.DoesNotContain("Customers", balances.Keys);

        await Books.Rate(12.5m, Day(3, 11), id);
        var first = Good(await Loss(l => l.AskRecovery(id, back, Books.Maker)));
        (back.RequestId, back.Amount) = (Guid.NewGuid(), 3_000.01m);
        Refused(await Loss(l => l.AskRecovery(id, back, Books.Maker)), "FinanceLedger.RecoveryAmount");
        Refused(await Loss(l => l.DecideRecovery(id, first, Yes, null, Books.Maker)), "FinanceLedger.OwnWork");
        Good(await Loss(l => l.DecideRecovery(id, first, Yes, null, Books.Checker))); await PostAll();
        balances = await Books.Balances(id, Day(3, 11));
        Assert.Equal((240m, -240m), (balances["Customers"], balances["Written-off debts that customers paid"]));
        Assert.Equal((3_000m, 6_000m), (Good(await Loss(l => l.WriteOffs(id, null, null, 1, 20, Books.Maker))).Data.Single() is var shown ? shown.Recovered : 0, shown.Amount));
        Assert.Equal(FinanceEntryStatus.Posted, Good(await Loss(l => l.Recoveries(id, null, 1, 20, Books.Maker))).Data.Single().Entry.Status);
        await Agrees(id, Day(1, 10), Day(3, 10), Day(3, 11), End);
    }

    protected async Task A_practice_company_starts_again_and_keeps_its_setup()
    {
        var id = await Company("trading", Books.Dollar);
        await Say(Sale(id, "S-1", Ago(80), 700, due: Ago(65)));
        var party = await PartyOf(id, "Buyer");
        await Limit(id, party, 100); await Set(id, Rule(FinanceDeliveryAction.Warn)); await Rates(id); Good(await Setup(s => s.AddUsualLevels(id, Books.Maker)));
        var draft = Good(await Collect(c => c.Draft(id, party, 1, Books.Maker)));
        Good(await Collect(c => c.Prepare(id, new() { RequestId = Guid.NewGuid(), PartyId = party, Level = 1, Subject = draft.Subject, Body = draft.Body }, Books.Maker)));
        Good(await Collect(c => c.AddNote(id, new() { RequestId = Guid.NewGuid(), PartyId = party, Date = Today, Text = "Called" }, Books.Maker)));
        Good(await Dispute(d => d.Open(id, new() { RequestId = Guid.NewGuid(), EntryLineId = LineOf(id, "S-1").Result, Amount = 5, OpenedOn = Today, Reason = "X", OwnerId = Books.Maker }, Books.Maker)));
        var lost = Good(await Loss(l => l.AskWriteOff(id, new() { RequestId = Guid.NewGuid(), EntryLineId = LineOf(id, "S-1").Result, Amount = 10, Date = Today, Reason = "X" }, Books.Maker)));
        Good(await Loss(l => l.DecideWriteOff(id, lost, Yes, null, Books.Checker))); await PostAll();
        Good(await Loss(l => l.AskRecovery(id, new() { RequestId = Guid.NewGuid(), WriteOffId = lost, Amount = 1, Date = Today, Reason = "X" }, Books.Maker)));
        Good(await Credit(c => c.AskRelease(id, new() { RequestId = Guid.NewGuid(), PartyId = party, UntilDate = Today, Reason = "X" }, Books.Maker)));
        var loss = Good(await Loss(l => l.Prepare(id, new() { RequestId = Guid.NewGuid(), Date = November }, Books.Maker)));
        Good(await Loss(l => l.Decide(id, loss, Yes, null, Books.Checker))); await PostAll();
        Good(await Practice(p => p.Reset(id, Books.Maker)));
        await using var db = Books.Open();
        Assert.Equal((0, 0, 0, 0), (await db.FinanceCreditLimits.CountAsync(item => item.CompanyId == id), await db.FinanceWriteOffs.CountAsync(item => item.CompanyId == id), await db.FinanceLossRuns.CountAsync(item => item.CompanyId == id), await db.FinanceParties.CountAsync(item => item.CompanyId == id)));
        Assert.Equal((1, 1, 3), (await db.FinanceCreditRules.CountAsync(item => item.CompanyId == id), await db.FinanceLossRates.CountAsync(item => item.CompanyId == id), await db.FinanceReminderLevels.CountAsync(item => item.CompanyId == id)));
    }

    // ---- Permissions ----

    protected async Task Each_step_needs_its_own_key_and_membership()
    {
        var id = await Company("trading", Books.Dollar);
        await Set(id, Rule(FinanceDeliveryAction.Off)); await Rates(id); Good(await Setup(s => s.AddUsualLevels(id, Books.Maker)));
        var none = Guid.NewGuid(); var steps = new Dictionary<string, Func<Guid, Task<Result>>>
        {
            ["CanCreateFinanceCreditLimit"] = async who => await Credit(c => c.AskLimit(id, new(), who)),
            ["CanApproveFinanceCreditLimit"] = async who => await Credit(c => c.DecideLimit(id, none, Yes, null, who)),
            ["CanRejectFinanceCreditLimit"] = async who => await Credit(c => c.DecideLimit(id, none, No, Why, who)),
            ["CanEditFinanceCreditRule"] = async who => await Setup(s => s.AskRule(id, new(), who)),
            ["CanApproveFinanceCreditRule"] = async who => await Setup(s => s.DecideRule(id, none, Yes, null, who)),
            ["CanRejectFinanceCreditRule"] = async who => await Setup(s => s.DecideRule(id, none, No, Why, who)),
            ["CanCreateFinanceCreditRelease"] = async who => await Credit(c => c.AskRelease(id, new(), who)),
            ["CanApproveFinanceCreditRelease"] = async who => await Credit(c => c.DecideRelease(id, none, Yes, null, who)),
            ["CanRejectFinanceCreditRelease"] = async who => await Credit(c => c.DecideRelease(id, none, No, Why, who)),
            ["CanEndFinanceCreditRelease"] = async who => await Credit(c => c.EndRelease(id, none, Why, who)),
            ["CanCreateFinanceCollectionNote"] = async who => await Collect(c => c.AddNote(id, new(), who)),
            ["CanCreateFinancePromise"] = async who => await Collect(c => c.AddPromise(id, new(), who)),
            ["CanCancelFinancePromise"] = async who => await Collect(c => c.CancelPromise(id, none, Why, who)),
            ["CanEditFinanceReminderLevels"] = async who => await Setup(s => s.SaveLevel(id, new(), who)),
            ["CanCreateFinanceReminder"] = async who => await Collect(c => c.Prepare(id, new(), who)),
            ["CanConfirmFinanceReminder"] = async who => await Collect(c => c.Confirm(id, none, new() { SentHow = "X" }, who)),
            ["CanCancelFinanceReminder"] = async who => await Collect(c => c.Cancel(id, none, Why, who)),
            ["CanCreateFinanceDispute"] = async who => await Dispute(d => d.Open(id, new(), who)),
            ["CanAssignFinanceDispute"] = async who => await Dispute(d => d.Assign(id, none, new(), who)),
            ["CanSettleFinanceDispute"] = async who => await Dispute(d => d.Settle(id, none, new() { OutcomeText = "X" }, who)),
            ["CanEditFinanceLossRates"] = async who => await Setup(s => s.AskRates(id, new(), who)),
            ["CanApproveFinanceLossRates"] = async who => await Setup(s => s.DecideRates(id, none, Yes, null, who)),
            ["CanRejectFinanceLossRates"] = async who => await Setup(s => s.DecideRates(id, none, No, Why, who)),
            ["CanCreateFinanceExpectedLoss"] = async who => await Loss(l => l.Prepare(id, new(), who)),
            ["CanApproveFinanceExpectedLoss"] = async who => await Loss(l => l.Decide(id, none, Yes, null, who)),
            ["CanRejectFinanceExpectedLoss"] = async who => await Loss(l => l.Decide(id, none, No, Why, who)),
            ["CanCreateFinanceWriteOff"] = async who => await Loss(l => l.AskWriteOff(id, new(), who)),
            ["CanApproveFinanceWriteOff"] = async who => await Loss(l => l.DecideWriteOff(id, none, Yes, null, who)),
            ["CanRejectFinanceWriteOff"] = async who => await Loss(l => l.DecideWriteOff(id, none, No, Why, who)),
            ["CanCreateFinanceWriteOffRecovery"] = async who => await Loss(l => l.AskRecovery(id, new(), who)),
            ["CanApproveFinanceWriteOffRecovery"] = async who => await Loss(l => l.DecideRecovery(id, none, Yes, null, who)),
            ["CanRejectFinanceWriteOffRecovery"] = async who => await Loss(l => l.DecideRecovery(id, none, No, Why, who)),
        };
        string[] mine = ["FinanceCredit", "FinanceCollection", "FinancePromise", "FinanceReminder", "FinanceDispute", "FinanceExpectedLoss", "FinanceLossRates", "FinanceWriteOff"];
        Assert.Equal(Keys.Where(key => !key.StartsWith("CanView") && mine.Any(key.Contains)).Order(), steps.Keys.Order());
        var outsider = await Books.Person(Keys);
        foreach (var (key, step) in steps)
        {
            var (without, only) = (await Books.Person(Keys.Where(other => other != key).ToArray()), await Books.Person(key));
            Good(await Books.Setup(s => s.SetMembers(id, new() { UserIds = [Books.Maker, Books.Checker, without, only] }, Books.Maker)));
            Assert.Equal((key, "FinanceLedger.Permission"), (key, (await step(without)).Errors[0].Code));
            Assert.Equal((key, "FinanceLedger.Company"), (key, (await step(outsider)).Errors[0].Code));
            // The key alone is enough to get past the door; what stops the step then is the empty request.
            var let = await step(only);
            Assert.True(let.IsSuccess || let.Errors[0].Code is not ("FinanceLedger.Permission" or "FinanceLedger.Company"), key);
        }
        foreach (var read in new Func<Task<Result>>[]
        {
            async () => await Credit(c => c.Customers(id, null, false, 1, 20, outsider)), async () => await Credit(c => c.Limits(id, null, null, 1, 20, outsider)), async () => await Credit(c => c.Releases(id, null, null, 1, 20, outsider)),
            async () => await Credit(c => c.Checks(id, null, 1, 20, outsider)), async () => await Setup(s => s.Rules(id, outsider)), async () => await Setup(s => s.LossRates(id, outsider)), async () => await Setup(s => s.Levels(id, outsider)),
            async () => await Collect(c => c.Worklist(id, outsider)), async () => await Collect(c => c.Notes(id, none, 1, 20, outsider)), async () => await Collect(c => c.Reminders(id, null, null, 1, 20, outsider)), async () => await Collect(c => c.Draft(id, none, 1, outsider)),
            async () => await Collect(c => c.Statement(id, none, Today, Today, outsider)), async () => await Dispute(d => d.List(id, null, null, outsider)), async () => await Loss(l => l.Runs(id, 1, 20, outsider)), async () => await Loss(l => l.Draft(id, new(), outsider)),
            async () => await Loss(l => l.WriteOffs(id, null, null, 1, 20, outsider)), async () => await Loss(l => l.Recoveries(id, null, 1, 20, outsider)),
        }) Assert.Equal("FinanceLedger.Company", (await read()).Errors[0].Code);
    }
}
