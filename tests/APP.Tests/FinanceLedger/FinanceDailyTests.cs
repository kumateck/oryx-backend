using System.Reflection;
using API.Controllers;
using APP.Services.FinanceLedger;
using APP.Tests.ApprovedVendorLists;
using APP.Utils;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Payments;
using INFRASTRUCTURE.Context;
using INFRASTRUCTURE.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;
using Place = DOMAIN.Entities.FinanceLedger.FinanceAccountRole;

namespace APP.Tests.FinanceLedger;

/// <summary>Whether a save looks for finance is one switch for the whole server, so these tests run alone.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class FinanceDailyCollection { public const string Name = "Finance daily work"; }

public abstract class FinanceDailyRules : FinanceBankRules, IDisposable
{
    private protected DbContextOptions<ApplicationDbContext> Options;
    private protected FinanceDailyFactory Factory;
    /// <summary>What earlier tests left in the shared database.</summary>
    private List<Guid> earlier = [];
    private protected static readonly DateOnly First = Ago(5);
    private static readonly FinanceDailyArea[] All = Enum.GetValues<FinanceDailyArea>();

    public void Dispose() => ApplicationDbContext.KeepsFinanceDailyFacts = false;

    private protected async Task<T> Daily<T>(Func<FinanceDailyWork, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, Facts(db), new(db))); }
    private protected async Task<T> Checking<T>(Func<FinanceDailyChecks, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private protected async Task<T> Hours<T>(Func<FinanceBatchHoursService, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, Facts(db))); }
    private ServiceProvider Closing()
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => Books.Open()).AddScoped(provider => new FinanceLedgerService(provider.GetRequiredService<ApplicationDbContext>())).AddScoped(provider => Facts(provider.GetRequiredService<ApplicationDbContext>()));
        FinanceCloseChecks.Add(services);
        return services.BuildServiceProvider();
    }
    private protected async Task<List<FinanceDailyFact>> Kept() { await using var db = Books.Open(); return await db.FinanceDailyFacts.Where(item => !earlier.Contains(item.Id)).OrderBy(item => item.CreatedAt).ToListAsync(); }

    private protected async Task Begin(bool on = true)
    {
        ApplicationDbContext.KeepsFinanceDailyFacts = false;
        Books = new(Options); await Books.Start();
        // Only one company in the whole system is fed, so what an earlier test connected is let go.
        await using (var db = Books.Open()) { foreach (var link in await db.FinanceDailyLinks.Where(item => item.SwitchedOffAt == null).ToListAsync()) (link.SwitchedOffAt, link.SwitchedOffById, link.SwitchOffReason) = (DateTime.UtcNow, Books.Maker, "Next test"); earlier = await db.FinanceDailyFacts.Select(item => item.Id).ToListAsync(); await db.SaveChangesAsync(); }
        Factory = new(Options, Books); await Factory.Seed();
        ApplicationDbContext.KeepsFinanceDailyFacts = on;
    }

    private protected async Task<Guid> Maker(bool rates = true)
    {
        var id = Good(await Books.Setup(s => s.CreateCompany(new() { LegalName = "Practice " + Guid.NewGuid().ToString("N")[..8], LedgerCurrencyId = Books.Dollar, YearStart = new DateOnly(Today.Year, Today.Month, 1).AddMonths(-6), CountryPack = "ghana", IndustryPack = "pharmaceutical" }, Books.Maker)));
        Good(await Books.Setup(s => s.SetMembers(id, new() { UserIds = [Books.Maker, Books.Checker] }, Books.Maker)));
        if (rates) await Books.Rate(12m, First, id); if (rates) await Books.Rate(12.5m, Today, id);
        return id;
    }

    private protected async Task Connect(Guid id, params FinanceDailyArea[] areas) { foreach (var area in areas.Length == 0 ? All : areas) Good(await Daily(d => d.Switch(id, area, new() { On = true }, Books.Maker))); }

    /// <summary>Lets what was just done have happened on an earlier day: the test cannot wait for tomorrow's exchange rate.</summary>
    private protected async Task On(DateOnly day)
    {
        await using var db = Books.Open();
        if (db.Database.IsRelational())
        {
            await db.Database.OpenConnectionAsync();
            await db.Database.ExecuteSqlRawAsync("SET session_replication_role = replica");
            await db.Database.ExecuteSqlInterpolatedAsync($"""UPDATE "FinanceDailyFacts" SET "Date" = {day} WHERE "Status" = 0""");
            await db.Database.ExecuteSqlRawAsync("SET session_replication_role = DEFAULT");
            return;
        }
        foreach (var fact in await db.FinanceDailyFacts.Where(item => item.Status == FinanceDailyStatus.Waiting).ToListAsync()) fact.Date = day;
        await db.SaveChangesAsync();
    }

    private protected async Task ReadAll(DateTime? now = null)
    {
        for (var i = 0; i < 200; i++)
        {
            await using var db = Books.Open();
            if (!await new FinanceDailyReader(db, Facts(db), NullLogger<FinanceDailyReader>.Instance).ReadNext(now ?? DateTime.UtcNow.AddSeconds(5))) { await PostAll(now); return; }
        }
        Assert.Fail("Daily facts never run out.");
    }

    private protected FinanceEvent Hand(Guid id, FinanceEventType type, string key, DateOnly date, decimal? amount, Guid? currency = null, FinanceEventStock stock = null, string party = null, params FinanceEventSettles[] settles) => new()
    {
        CompanyId = id, Type = type, SourceKey = key, EffectKey = key, Reference = key, Date = date, Description = key, CreatedById = Books.Maker, PartyKey = party ?? "party:other", PartyName = "Someone", Stock = stock, Settles = [.. settles],
        Amounts = amount is null ? [] : [new() { Name = "value", Amount = amount.Value, CurrencyId = currency ?? Books.Dollar }],
    };

    private protected async Task Rates(Guid id)
    {
        foreach (var (kind, cost, hours) in new[] { (FinanceProductionCost.Labour, 800m, 160m), (FinanceProductionCost.Overhead, 600m, 120m) })
        {
            await using var db = Books.Open(); var rates = new FinanceProductionRates(db);
            var made = Good(await rates.Create(id, new() { Kind = kind, WorkCentre = "Tablet line", MonthlyCost = cost, NormalHours = hours, FromDate = new(First.Year, First.Month, 1) }, Books.Maker));
            Good(await rates.Decide(id, made, FinanceDecision.Approved, null, Books.Checker));
        }
    }

    /// <summary>The sample story, done by the store, quality control, production and sales. Finance does only what is finance work.</summary>
    /// <param name="id">The company whose books hear it, or empty when none does.</param>
    private protected async Task<List<string>> Work(Guid? id)
    {
        async Task Heard(DateOnly day) { if (id is not null) { await On(day); await ReadAll(); } }
        if (id is { } opening) { await Say(Hand(opening, FinanceEventType.MoneyIntroduced, "opening", First, 20_000)); await Rates(opening); }
        await Factory.Bill();
        await Factory.Receive(Factory.Good900, Factory.Bad100);
        await Factory.Decide(Factory.Good900, BatchStatus.Approved);
        await Factory.Decide(Factory.Bad100, BatchStatus.Rejected);
        await Factory.Cost();
        await Factory.Use(450);
        await Heard(First);
        if (id is { } books)
        {
            await Say(Hand(books, FinanceEventType.LabourCostIncurred, "wages", First, 9_600, Books.Cedi), Hand(books, FinanceEventType.OverheadCostIncurred, "power", First, 600));
            foreach (var (kind, hours) in new[] { (FinanceProductionCost.Labour, 160m), (FinanceProductionCost.Overhead, 110m) })
            {
                var made = Good(await Hours(h => h.Create(books, new() { ProductionId = Factory.Run, Kind = kind, WorkCentre = "tablet line", Hours = hours, Date = First }, Books.Maker)));
                Good(await Hours(h => h.Decide(books, made, FinanceDecision.Approved, null, Books.Checker)));
            }
            await PostAll();
        }
        await Factory.ReceiveGoods();
        await Factory.Destroy(500);
        await Factory.Deliver();
        await Heard(First);
        if (id is { } month) await Say(Hand(month, FinanceEventType.OverheadNotShared, "not shared", First, null, stock: new()));
        await Factory.TopUp();
        await Heard(First);
        await Factory.Pay(PayableType.ShipmentInvoice, Factory.Invoice, 9_000, Books.Dollar, "PAY-1");
        await Factory.Pay(PayableType.BillingSheet, Factory.Sheet, 10_800, Books.Cedi, "PAY-2");
        await Factory.Pay(PayableType.CustomerInvoice, Factory.Sale, 5_000, Books.Dollar, "PAY-3");
        if (id is not null) await ReadAll();
        return await Factory.LeftBehind();
    }

    private protected async Task PayAll(Guid id)
    {
        var waiting = Good(await Daily(d => d.Payments(id, 1, 20, Books.Checker))).Data;
        Assert.Equal([("PAY-1", 9_000m, false), ("PAY-2", 10_800m, false), ("PAY-3", 5_000m, true)], waiting.Select(item => (item.Reference, item.Amount, item.Received)));
        foreach (var payment in waiting) Good(await Daily(d => d.ConfirmPaid(id, payment.FactId, new() { PaidOn = Today }, Books.Checker)));
    }

    // ---- The rules ----

    protected async Task<List<string>> The_sample_story_reaches_the_books_from_daily_work_to_the_last_cent()
    {
        await Begin();
        var id = await Maker(); await Connect(id);
        var left = await Work(id);
        Assert.Equal(-20_000m + 800, -(await Books.Balances(id, Today))["Bank"]);
        await PayAll(id);
        var facts = await Kept();
        var rejected = facts.Single(item => item.Kind == FinanceDailyKind.MaterialDecided && item.SourceId == Factory.Bad100);
        var bill = facts.Single(item => item.Kind == FinanceDailyKind.SupplierInvoiced).Facts.Single();
        await using (var db = Books.Open())
        {
            var party = await db.FinanceEvents.Where(item => item.SourceKey == bill).Select(item => item.PartyKey).SingleAsync();
            await Say(Hand(id, FinanceEventType.SupplierCredited, "credit", Today, 1_000, null, null, party, For(bill), For(rejected.Facts.Single())));
        }
        Assert.Empty(Good(await Fact(f => f.List(id, FinanceEventStatus.Waiting, 1, 100, Books.Maker))).Data.Select(item => $"{item.Reference}: {item.WaitReason}"));
        Assert.All(facts, item => Assert.True(item.Status is FinanceDailyStatus.Sent or FinanceDailyStatus.NoEntry, $"{item.Kind}: {item.Status} {item.Reason}"));
        Assert.Equal(new Dictionary<string, decimal>
        {
            ["Bank"] = 14_336, ["Customers"] = 4_000, ["Raw and packaging materials"] = 5_040, ["Finished goods"] = 1_775, ["Other creditors"] = -780, ["Owners' capital"] = -20_000,
            ["Sales"] = -9_000, ["Exchange gains and losses"] = -36, ["Cost of sales"] = 4_260, ["Rejected and lost goods"] = 355, ["Overhead not shared to batches"] = 50,
        }.OrderBy(item => item.Key), (await Books.Balances(id, Today)).OrderBy(item => item.Key));
        // The check compares every record with its fact and finds nothing, and reading everything twice posts nothing.
        await PostAll(); Good(await Checking(c => c.Run(id, Books.Maker)));
        var check = Good(await Checking(c => c.Latest(id, Books.Maker)));
        Assert.Empty(check.Findings.Select(item => $"{item.Problem} {item.Kind} {item.Reference} {item.Explanation}")); Assert.True(check.Compared >= 10, $"{check.Compared}");
        var entries = Good(await Books.Ledger(l => l.Entries(id, null, 1, 1, null, Books.Maker))).TotalRecordCount;
        foreach (var fact in facts.Where(item => item.Status == FinanceDailyStatus.Sent))
        {
            await using var db = Books.Open();
            foreach (var again in (await new FinanceDailyMapping(db, fact).Map()).Facts) Assert.False(await Facts(db).Record(again), $"{fact.Kind} was recorded twice.");
        }
        await PostAll();
        Assert.Equal(entries, Good(await Books.Ledger(l => l.Entries(id, null, 1, 1, null, Books.Maker))).TotalRecordCount);
        return left;
    }

    protected async Task<List<string>> With_the_module_off_or_no_area_connected_nothing_is_kept_and_work_is_the_same()
    {
        await Begin(on: false);
        // Even a connected company hears nothing while the module is off.
        var id = await Maker(); await Connect(id);
        var off = await Work(null);
        Assert.Empty(await Kept());
        return off;
    }

    protected async Task<List<string>> Story_without_a_connection()
    {
        await Begin();
        var left = await Work(null);
        Assert.Empty(await Kept());
        return left;
    }

    protected async Task Connecting_follows_its_rules()
    {
        await Begin();
        var (id, other, trader) = (await Maker(rates: false), await Maker(), await Company("trading", Books.Dollar));
        Task<Result<Guid>> Switch(Guid company, FinanceDailyArea area, bool on = true, DateOnly? from = null, string reason = null) => Daily(d => d.Switch(company, area, new() { On = on, FromDate = from, Reason = reason }, Books.Maker));
        Refused(await Switch(id, FinanceDailyArea.Materials, from: Ago(1)), "FinanceLedger.DailyFrom");
        Refused(await Switch(id, FinanceDailyArea.Materials, from: Today.AddYears(3)), "FinanceLedger.DailyFrom");
        Refused(await Switch(id, FinanceDailyArea.Materials, on: false, reason: "X"), "FinanceLedger.DailyOff");
        Good(await Switch(id, FinanceDailyArea.Materials));
        Refused(await Switch(id, FinanceDailyArea.Materials), "FinanceLedger.DailyOn");
        Refused(await Switch(other, FinanceDailyArea.Materials), "FinanceLedger.DailyOn");
        // A pack for trading has no rule for production.
        Refused(await Switch(trader, FinanceDailyArea.Production), "FinanceLedger.DailyRules");
        var seen = Good(await Daily(d => d.Areas(other, Books.Maker))).Single(item => item.Area == FinanceDailyArea.Materials);
        Assert.Equal((false, "Another company"), (seen.On, seen.UsedBy));
        Assert.True(Good(await Daily(d => d.Areas(id, Books.Maker))).Single(item => item.Area == FinanceDailyArea.Materials).On);
        // The sample story and real daily work never share a set of books.
        Refused(await Practice(p => p.LoadSample(id, new() { OtherCurrencyId = Books.Cedi }, Books.Maker)), "FinanceLedger.DailyConnected");
        Refused(await Practice(p => p.Reset(id, Books.Maker)), "FinanceLedger.DailyConnected");
        Refused(await Switch(id, FinanceDailyArea.Materials, on: false), "FinanceLedger.Reason");
        Good(await Switch(id, FinanceDailyArea.Materials, on: false, reason: "Trial ended"));
        // Off again, nothing more is kept. An area that starts later is silent until then.
        Good(await Switch(other, FinanceDailyArea.Materials, from: Today.AddDays(1)));
        await Factory.Bill(); await Factory.Receive(Factory.Good900);
        Assert.Empty((await Kept()).Where(item => item.CompanyId == id || item.CompanyId == other));
        Good(await Practice(p => p.LoadSample(id, new() { OtherCurrencyId = Books.Cedi }, Books.Maker)));
        Refused(await Switch(id, FinanceDailyArea.Sales), "FinanceLedger.DailySample");
    }

    protected async Task The_check_finds_work_that_went_around_the_save_and_a_person_brings_it_in()
    {
        await Begin();
        var id = await Maker(); await Connect(id);
        await Factory.Bill(); await Factory.Receive(Factory.Good900, Factory.Bad100); await ReadAll();
        // A repair straight in the database: no save, so no fact.
        ApplicationDbContext.KeepsFinanceDailyFacts = false;
        await Factory.Decide(Factory.Good900, BatchStatus.Approved);
        await Factory.Save("repair", async db => (await db.MaterialBatches.SingleAsync(item => item.Id == Factory.Bad100)).TotalQuantity = 104);
        await Factory.Use(50);
        ApplicationDbContext.KeepsFinanceDailyFacts = true;
        Good(await Checking(c => c.Run(id, Books.Maker)));
        var found = Good(await Checking(c => c.Latest(id, Books.Maker)));
        Assert.Equal([(FinanceDailyProblem.Missing, FinanceDailyKind.MaterialDecided), (FinanceDailyProblem.QuantityDiffers, FinanceDailyKind.MaterialCounted), (FinanceDailyProblem.Missing, FinanceDailyKind.MaterialUsed)],
            found.Findings.Select(item => (item.Problem, item.Kind!.Value)).OrderBy(item => item.Item2));
        // The close of a month waits for them.
        await using (var db = Books.Open())
        {
            var company = await db.FinanceCompanies.SingleAsync(item => item.Id == id);
            var month = new FinanceCloseMonth(company, new() { StartDate = Ago(40), EndDate = Today }, Today);
            Assert.Equal(FinanceCloseState.ToSign, (await new DailyRecordsRead(db).Look(month)).State);
            var ended = month with { Period = new() { StartDate = Ago(40), EndDate = Ago(1) } };
            Assert.Equal(FinanceCloseState.Ready, (await new DailyRecordsRead(db).Look(ended)).State);
        }
        foreach (var item in found.Findings.OrderBy(item => item.Kind)) Good(await Checking(c => c.Record(id, new() { Kind = item.Kind!.Value, SourceId = item.SourceId }, Books.Maker)));
        Refused(await Checking(c => c.Record(id, new() { Kind = FinanceDailyKind.MaterialDecided, SourceId = Factory.Good900 }, Books.Maker)), "FinanceLedger.DailyKnown");
        await ReadAll();
        var late = (await Kept()).Where(item => item.AddedLate).ToList();
        Assert.Equal((3, true), (late.Count, late.All(item => item.Status == FinanceDailyStatus.Sent)));
        Good(await Checking(c => c.Run(id, Books.Maker)));
        Assert.Empty(Good(await Checking(c => c.Latest(id, Books.Maker))).Findings.Select(item => $"{item.Problem} {item.Kind} {item.Explanation}"));
        var balances = await Books.Balances(id, Today);
        Assert.Equal((8_500m, 1_040m, 500m, -40m), (balances["Raw and packaging materials"], balances["Stock in quarantine"], balances["Work in progress"], balances["Rejected and lost goods"]));
        // At night it runs by itself, once a day, from the hour the company chose.
        var night = DateTime.UtcNow.Date;
        Assert.False(await Checking(c => c.RunNext(night.AddHours(1))));
        Assert.True(await Checking(c => c.RunNext(night.AddHours(2)))); Assert.False(await Checking(c => c.RunNext(night.AddHours(3))));
        Assert.Null(Good(await Checking(c => c.Latest(id, Books.Maker))).RanBy is { } by && by.Length == 0 ? by : null);
    }

    protected async Task A_payment_is_posted_once_whichever_way_it_is_confirmed()
    {
        await Begin();
        var id = await Maker(); await Connect(id);
        await Factory.Bill(); await Factory.Receive(Factory.Good900, Factory.Bad100); await ReadAll();
        await Factory.Pay(PayableType.ShipmentInvoice, Factory.Invoice, 6_000, Books.Dollar, "PAY-A");
        await Factory.Pay(PayableType.ShipmentInvoice, Factory.Invoice, 4_000, Books.Dollar, "PAY-B");
        await ReadAll();
        var (a, b) = Good(await Daily(d => d.Payments(id, 1, 20, Books.Checker))).Data.OrderBy(item => item.Reference).ToList() is [var one, var two] ? (one.FactId, two.FactId) : throw new InvalidOperationException();
        Task<Result<Guid>> Paid(Guid fact, DateOnly on, Guid who, Guid? bank = null) => Daily(d => d.ConfirmPaid(id, fact, new() { PaidOn = on, BankAccountId = bank }, who));
        Refused(await Paid(a, Today.AddDays(1), Books.Checker), "FinanceLedger.PaidOn");
        Refused(await Paid(a, Today.AddYears(-2), Books.Checker), "FinanceLedger.PaidOn");
        var bank = await Account(id);
        // With bank accounts in use, the payment says which one, and the statement can be matched with it.
        Refused(await Paid(a, Today, Books.Checker), "FinanceLedger.BankAccount");
        await using (var db = Books.Open()) Assert.Equal([bank], Good(await Daily(d => d.BankAccounts(id, Books.Maker))).Select(item => item.Id));
        // A payment run takes the whole bill first.
        var bill = Assert.Single(await Items(id, FinanceItemArea.Suppliers, Today));
        await Choose(id, Wanted()); await Details(id, await PartyOf(bill.Id));
        var run = await Approved(id, Run(bank, (bill.Id, 6_000)));
        Refused(await Paid(a, Today, Books.Checker, bank), "FinanceLedger.PaidElsewhere");
        Good(await Daily(d => d.Settle(id, a, new() { Settlement = FinanceDailySettlement.Close, Reason = "Paid by the run" }, Books.Maker)));
        // What the run leaves is still free for the other payment, once.
        Good(await Paid(b, Today, Books.Checker, bank));
        Refused(await Paid(b, Today, Books.Checker, bank), "FinanceLedger.PaymentConfirmed");
        Good(await Pay(p => p.MakeFile(id, run, new(), Books.Maker)));
        Good(await Confirm(id, (await Read(id, run)).Lines.Single().Id));
        Assert.Equal(-10_000m, (await Books.Balances(id, Today))["Bank"]);
        Assert.Empty(await Items(id, FinanceItemArea.Suppliers, Today));
        // The bill is closed, so no payment run can take it again, and the closed record cannot be paid either.
        Assert.True((await Runs(r => r.Create(id, Run(bank, (bill.Id, 1)), Books.Maker))).IsFailure);
        Good(await Daily(d => d.Settle(id, a, new() { Settlement = FinanceDailySettlement.TryAgain }, Books.Maker))); await ReadAll();
        Refused(await Paid(a, Today, Books.Checker, bank), "FinanceLedger.PaidElsewhere");
        Assert.Equal(-10_000m, (await Books.Balances(id, Today))["Bank"]);
    }

    private async Task<Guid> PartyOf(Guid line) { await using var db = Books.Open(); return await db.FinanceEntryLines.Where(item => item.Id == line).Select(item => item.PartyId!.Value).SingleAsync(); }

    protected async Task Money_already_entered_as_a_receipt_is_not_confirmed_again()
    {
        await Begin();
        var id = await Maker(); await Connect(id, FinanceDailyArea.Materials, FinanceDailyArea.SupplierInvoices, FinanceDailyArea.Production, FinanceDailyArea.FinishedGoods, FinanceDailyArea.Sales, FinanceDailyArea.Payments);
        await Factory.Bill(); await Factory.Receive(Factory.Good900); await Factory.Decide(Factory.Good900, BatchStatus.Approved); await Factory.Use(450); await Factory.ReceiveGoods(); await Factory.Deliver(); await ReadAll();
        await Factory.Pay(PayableType.CustomerInvoice, Factory.Sale, 9_000, Books.Dollar, "IN-1"); await ReadAll();
        var bank = await Account(id);
        await Choose(id, Wanted());
        var sale = Assert.Single(await Items(id, FinanceItemArea.Customers, Today));
        var payer = await PartyOf(sale.Id);
        Good(await Receipt(r => r.Record(id, new() { RequestId = Guid.NewGuid(), BankAccountId = bank, PartyId = payer, Date = Today, Amount = 9_000, Reference = "IN-1", Items = [new() { Id = sale.Id, Amount = 9_000 }] }, Books.Maker)));
        var waiting = Assert.Single(Good(await Daily(d => d.Payments(id, 1, 20, Books.Checker))).Data);
        Refused(await Daily(d => d.ConfirmPaid(id, waiting.FactId, new() { PaidOn = Today, BankAccountId = bank }, Books.Checker)), "FinanceLedger.PaidElsewhere");
        Assert.Equal(9_000m, (await Books.Balances(id, Today))["Bank"]);
    }

    protected async Task Corrections_of_daily_work_take_their_part_back()
    {
        await Begin();
        var id = await Maker(); await Connect(id);
        await Factory.Bill(); await Factory.Receive(Factory.Good900); await Factory.Decide(Factory.Good900, BatchStatus.Approved); await Factory.Cost(); await ReadAll();
        Assert.Equal(9_864m, (await Books.Balances(id, Today))["Raw and packaging materials"]);
        await Factory.CancelCost(); await ReadAll();
        var balances = await Books.Balances(id, Today);
        Assert.Equal((9_000m, false), (balances["Raw and packaging materials"], balances.ContainsKey("Other creditors")));
        // Counted short, then found again.
        foreach (var quantity in new[] { 880m, 900m }) { await Factory.Save("count", async db => (await db.MaterialBatches.SingleAsync(item => item.Id == Factory.Good900)).TotalQuantity = quantity); await ReadAll(); Assert.Equal(quantity * 10, (await Books.Balances(id, Today))["Raw and packaging materials"]); }
        // Some of a delivery arrives broken: a person writes it off.
        await Factory.Use(450); await Factory.ReceiveGoods(); await Factory.Deliver(59_000, 1_000); await ReadAll();
        var broken = Assert.Single(Good(await Daily(d => d.List(id, null, FinanceDailyStatus.NeedsPerson, null, 1, 20, Books.Maker))).Data);
        Assert.Equal(FinanceDailyKind.DeliveryShort, broken.Kind);
        Refused(await Daily(d => d.Settle(id, broken.Id, new() { Settlement = FinanceDailySettlement.WriteOff }, Books.Maker)), "FinanceLedger.Reason");
        Good(await Daily(d => d.Settle(id, broken.Id, new() { Settlement = FinanceDailySettlement.WriteOff, Reason = "Broken on the road" }, Books.Maker)));
        await PostAll();
        balances = await Books.Balances(id, Today);
        Assert.Equal((-8_850m, 2_950m, 50m, 1_500m), (balances["Sales"], balances["Cost of sales"], balances["Rejected and lost goods"], balances["Finished goods"]));
        // A credit note lowers what the customer owes; cancelling it brings that back.
        var note = Guid.NewGuid();
        await Factory.Save("credit asked", db => { db.CreditNotes.Add(new CreditNote { Id = note, CustomerId = Factory.Customer, CustomerName = "Example Pharmacy Group", CurrencyId = Books.Dollar, TotalAmount = 150, Status = CreditNoteStatus.AwaitingApproval,
            Lines = [new() { Id = Guid.NewGuid(), Order = 1, AllocateProductionOrderId = Factory.List, FinishedGoodsTransferNoteId = Factory.Note, ProductId = Guid.NewGuid() }] }); return Task.CompletedTask; });
        await Factory.Save("credit", async db => { var row = await db.CreditNotes.SingleAsync(item => item.Id == note); (row.Status, row.Number, row.ApprovedAt) = (CreditNoteStatus.Approved, "001/01/26", DateTime.UtcNow); });
        await ReadAll();
        balances = await Books.Balances(id, Today);
        Assert.Equal((-8_700m, 8_700m), (balances["Sales"], balances["Customers"]));
        await Factory.Save("no credit", async db => { var row = await db.CreditNotes.SingleAsync(item => item.Id == note); (row.Status, row.CancelledAt) = (CreditNoteStatus.Cancelled, DateTime.UtcNow); });
        await ReadAll();
        balances = await Books.Balances(id, Today);
        Assert.Equal((-8_850m, 8_850m), (balances["Sales"], balances["Customers"]));
    }

    protected async Task Batch_hours_need_a_second_person_unless_the_company_allows_one()
    {
        await Begin();
        var id = await Maker(); await Connect(id); await Rates(id);
        await Factory.Bill(); await Factory.Receive(Factory.Good900); await Factory.Decide(Factory.Good900, BatchStatus.Approved); await Factory.Use(450);
        CreateFinanceBatchHoursRequest Asked(decimal hours = 10, string centre = "Tablet line") => new() { ProductionId = Factory.Run, Kind = FinanceProductionCost.Labour, WorkCentre = centre, Hours = hours, Date = Today };
        Refused(await Hours(h => h.Create(id, Asked(), Books.Maker)), "FinanceLedger.ProductionBatch");
        await ReadAll();
        Assert.Equal(Factory.Run, Assert.Single(Good(await Hours(h => h.Batches(id, "tb-", Books.Maker)))).ProductionId);
        Assert.Equal([FinanceProductionCost.Labour, FinanceProductionCost.Overhead], Good(await Hours(h => h.WorkCentres(id, Books.Maker))).Select(item => item.Kind));
        Refused(await Hours(h => h.Create(id, Asked(0), Books.Maker)), "FinanceLedger.Hours"); Refused(await Hours(h => h.Create(id, Asked(centre: "Nowhere"), Books.Maker)), "FinanceLedger.WorkCentre");
        var (first, second) = (Good(await Hours(h => h.Create(id, Asked(), Books.Maker))), Good(await Hours(h => h.Create(id, Asked(5), Books.Maker))));
        Refused(await Hours(h => h.Decide(id, first, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        Good(await Hours(h => h.Decide(id, first, FinanceDecision.Approved, null, Books.Checker))); Refused(await Hours(h => h.Decide(id, first, FinanceDecision.Approved, null, Books.Checker)), "FinanceLedger.Decided");
        Good(await Hours(h => h.Decide(id, second, FinanceDecision.Rejected, new() { Reason = "Counted twice" }, Books.Checker)));
        await PostAll();
        Assert.Equal(4_550m, (await Books.Balances(id, Today))["Work in progress"]);
        await using (var scope = Closing())
        {
            var settings = scope.GetRequiredService<FinanceSettings>();
            var asked = Good(await settings.Ask(id, new() { Key = FinanceSecondPerson.BatchHours, Value = "off", Reason = "Small team" }, Books.Maker));
            Good(await settings.Decide(id, asked, FinanceDecision.Approved, null, Books.Checker));
        }
        var third = Good(await Hours(h => h.Create(id, Asked(2), Books.Maker)));
        Assert.True(Good(await Hours(h => h.List(id, FinanceDecision.AwaitingApproval, 1, 20, Books.Maker))).Data.Single().OwnMayApprove);
        Good(await Hours(h => h.Decide(id, third, FinanceDecision.Approved, null, Books.Maker)));
    }

    protected async Task Every_action_needs_its_own_key_and_membership()
    {
        await Begin();
        var id = await Maker(); await Connect(id); await Rates(id);
        await Factory.Bill(); await Factory.Receive(Factory.Good900); await Factory.Decide(Factory.Good900, BatchStatus.Approved); await Factory.Use(450);
        await Factory.Pay(PayableType.ShipmentInvoice, Factory.Invoice, 1_000, Books.Dollar, "PAY-1"); await ReadAll();
        var payment = Assert.Single(Good(await Daily(d => d.Payments(id, 1, 20, Books.Checker))).Data).FactId;
        Task<Result<Guid>> Add(Guid who) => Hours(h => h.Create(id, new() { ProductionId = Factory.Run, Kind = FinanceProductionCost.Labour, WorkCentre = "Tablet line", Hours = 1, Date = Today }, who));
        var (yes, no) = (Good(await Add(Books.Maker)), Good(await Add(Books.Maker)));
        ApplicationDbContext.KeepsFinanceDailyFacts = false; await Factory.Use(1); ApplicationDbContext.KeepsFinanceDailyFacts = true;
        Guid used; await using (var db = Books.Open()) used = await db.MaterialBatchEvents.Where(item => item.ProductionScheduleProductId == Factory.Run && item.Quantity == 1).Select(item => item.Id).SingleAsync();
        var writes = new Dictionary<string, Func<Guid, Task<Result<Guid>>>>
        {
            [PermissionKeys.CanCreateFinanceBatchHours] = Add,
            [PermissionKeys.CanApproveFinanceBatchHours] = who => Hours(h => h.Decide(id, yes, FinanceDecision.Approved, null, who)),
            [PermissionKeys.CanRejectFinanceBatchHours] = who => Hours(h => h.Decide(id, no, FinanceDecision.Rejected, new() { Reason = "X" }, who)),
            [PermissionKeys.CanRunFinanceDailyCheck] = who => Checking(c => c.Run(id, who)),
            [PermissionKeys.CanRecordMissingFinanceFact] = who => Checking(c => c.Record(id, new() { Kind = FinanceDailyKind.MaterialUsed, SourceId = used }, who)),
            [PermissionKeys.CanConfirmFinancePaymentPaid] = who => Daily(d => d.ConfirmPaid(id, payment, new() { PaidOn = Today }, who)),
            [PermissionKeys.CanSettleFinanceDailyFact] = who => Daily(async d => { var fact = Good(await d.List(id, FinanceDailyArea.Production, FinanceDailyStatus.Waiting, null, 1, 20, Books.Maker)).Data.Single(); return await d.Settle(id, fact.Id, new() { Settlement = FinanceDailySettlement.Close, Reason = "X" }, who); }),
            [PermissionKeys.CanSwitchFinanceDailyWork] = who => Daily(d => d.Switch(id, FinanceDailyArea.Sales, new() { On = false, Reason = "X" }, who)),
        };
        Assert.Equal(Keys.Where(key => new[] { "FinanceDaily", "MissingFinanceFact", "FinanceBatchHours" }.Any(key.Contains) && !key.StartsWith("CanView")).Append(PermissionKeys.CanConfirmFinancePaymentPaid).Order(), writes.Keys.Order());
        foreach (var (key, write) in writes)
        {
            var (without, with, stranger) = (await Books.Person([.. Keys.Where(item => item != key)]), await Books.Person(key), await Books.Person(key));
            Good(await Books.Setup(s => s.SetMembers(id, new() { UserIds = [Books.Maker, Books.Checker, without, with] }, Books.Maker)));
            Refused(await write(without), "FinanceLedger.Permission");
            Assert.True((await write(stranger)).IsFailure, key);
            Good(await write(with));
        }
        var outside = await Books.Person(Keys);
        Refused(await Daily(d => d.Areas(id, outside)), "FinanceLedger.Company"); Refused(await Daily(d => d.List(id, null, null, null, 1, 20, outside)), "FinanceLedger.Company"); Refused(await Daily(d => d.Payments(id, 1, 20, outside)), "FinanceLedger.Company");
        Refused(await Checking(c => c.Latest(id, outside)), "FinanceLedger.Company"); Refused(await Hours(h => h.List(id, null, 1, 20, outside)), "FinanceLedger.Company");
    }
}

[Collection(FinanceDailyCollection.Name)]
public class FinanceDailyTests : FinanceDailyRules
{
    public FinanceDailyTests() => New();
    private void New() => Options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

    [Fact]
    public async Task The_story()
    {
        var on = await The_sample_story_reaches_the_books_from_daily_work_to_the_last_cent();
        New(); var off = await With_the_module_off_or_no_area_connected_nothing_is_kept_and_work_is_the_same();
        New(); var alone = await Story_without_a_connection();
        Assert.Equal(off, on); Assert.Equal(off, alone); Assert.True(off.Count > 25, $"{off.Count}");
    }

    [Fact] public Task Connecting() => Connecting_follows_its_rules();
    [Fact] public Task Check() => The_check_finds_work_that_went_around_the_save_and_a_person_brings_it_in();
    [Fact] public Task Payments() => A_payment_is_posted_once_whichever_way_it_is_confirmed();
    [Fact] public Task Receipts() => Money_already_entered_as_a_receipt_is_not_confirmed_again();
    [Fact] public Task Corrections() => Corrections_of_daily_work_take_their_part_back();
    [Fact] public Task BatchHours() => Batch_hours_need_a_second_person_unless_the_company_allows_one();
    [Fact] public Task Permissions() => Every_action_needs_its_own_key_and_membership();

    [Fact]
    public void Nothing_is_kept_unless_the_module_is_switched_on() => Assert.False(ApplicationDbContext.KeepsFinanceDailyFacts);

    [Fact]
    public void Every_endpoint_names_its_own_key_and_nobody_has_one_yet()
    {
        var actions = typeof(FinanceDailyController).GetMethods().Where(item => item.DeclaringType == typeof(FinanceDailyController)).ToList();
        Assert.All(actions, item => Assert.NotNull(Assert.Single(item.GetCustomAttributes<AuthorizeAttribute>()).Policy));
        var writes = actions.Where(item => !item.GetCustomAttributes().Any(attribute => attribute is Microsoft.AspNetCore.Mvc.HttpGetAttribute)).Select(item => item.GetCustomAttribute<AuthorizeAttribute>()!.Policy).ToList();
        Assert.Equal(writes.Count, writes.Distinct().Count());
        var catalog = PermissionUtils.GeneratePermissions().Select(item => item.Key).ToList();
        Assert.All(actions, item => Assert.Single(catalog, item.GetCustomAttribute<AuthorizeAttribute>()!.Policy));
    }
}

[Collection(FinanceDailyCollection.Name)]
public class FinanceDailyPostgresTests : FinanceDailyRules, IClassFixture<FinanceLedgerDatabase>
{
    private readonly FinanceLedgerDatabase database;
    public FinanceDailyPostgresTests(FinanceLedgerDatabase database) { this.database = database; Options = database.Options; }

    [FinanceLedgerPostgresFact]
    public async Task The_story()
    {
        var on = await The_sample_story_reaches_the_books_from_daily_work_to_the_last_cent();
        // The same work on another database with the module off.
        Options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        Assert.Equal(await With_the_module_off_or_no_area_connected_nothing_is_kept_and_work_is_the_same(), on);
    }

    [FinanceLedgerPostgresFact] public Task Connecting() => Connecting_follows_its_rules();
    [FinanceLedgerPostgresFact] public Task Check() => The_check_finds_work_that_went_around_the_save_and_a_person_brings_it_in();
    [FinanceLedgerPostgresFact] public Task Payments() => A_payment_is_posted_once_whichever_way_it_is_confirmed();
    [FinanceLedgerPostgresFact] public Task Receipts() => Money_already_entered_as_a_receipt_is_not_confirmed_again();
    [FinanceLedgerPostgresFact] public Task Corrections() => Corrections_of_daily_work_take_their_part_back();
    [FinanceLedgerPostgresFact] public Task BatchHours() => Batch_hours_need_a_second_person_unless_the_company_allows_one();
    [FinanceLedgerPostgresFact] public Task Permissions() => Every_action_needs_its_own_key_and_membership();

    private async Task Sql(string text) { await using var db = Books.Open(); await db.Database.ExecuteSqlRawAsync(text); }

    /// <summary>The rule that matters most: whatever is wrong with finance, the store saves its work and gets the same answer.</summary>
    [FinanceLedgerPostgresFact]
    public async Task Trouble_in_finance_never_stops_a_daily_save()
    {
        await Begin();
        var id = await Maker(); await Connect(id);
        await Factory.Bill(); await Factory.Receive(Factory.Good900, Factory.Bad100);
        Task<int> Count(decimal quantity) => Factory.Save("count", async db => (await db.MaterialBatches.SingleAsync(item => item.Id == Factory.Bad100)).TotalQuantity = quantity);
        async Task<decimal> Stored() { await using var db = Factory.Open(); return await db.MaterialBatches.IgnoreAutoIncludes().Where(item => item.Id == Factory.Bad100).Select(item => item.TotalQuantity).SingleAsync(); }
        async Task InTransaction(decimal quantity)
        {
            await using var db = Factory.Open(); await using var transaction = await db.Database.BeginTransactionAsync();
            var batch = await db.MaterialBatches.SingleAsync(item => item.Id == Factory.Bad100);
            batch.TotalQuantity = quantity + 10; Assert.Equal(1, await db.SaveChangesAsync());
            batch.TotalQuantity = quantity; Assert.Equal(1, db.SaveChanges());
            await transaction.CommitAsync();
        }
        Assert.Equal(1, await Count(101)); await InTransaction(102);
        var kept = (await Kept()).Count;
        var quantity = 102m;
        foreach (var (broken, mended) in new[]
        {
            ("""ALTER TABLE "FinanceDailyLinks" RENAME TO gone""", """ALTER TABLE gone RENAME TO "FinanceDailyLinks" """),
            ("""ALTER TABLE "FinanceDailyFacts" RENAME TO gone""", """ALTER TABLE gone RENAME TO "FinanceDailyFacts" """),
            ("""ALTER TABLE "FinanceDailyFacts" ADD CONSTRAINT refuse CHECK ("Kind" < 0) NOT VALID""", """ALTER TABLE "FinanceDailyFacts" DROP CONSTRAINT refuse"""),
        })
        {
            await Sql(broken);
            try
            {
                Assert.Equal(1, await Count(++quantity)); Assert.Equal(quantity, await Stored());
                await InTransaction(quantity += 2); Assert.Equal(quantity, await Stored());
            }
            finally { await Sql(mended); }
            Assert.Equal(kept, (await Kept()).Count);
        }
        // The check then says what finance missed.
        Good(await Checking(c => c.Run(id, Books.Maker)));
        Assert.Contains(Good(await Checking(c => c.Latest(id, Books.Maker))).Findings, item => item.Problem == FinanceDailyProblem.QuantityDiffers && item.SourceId == Factory.Bad100);
        // Work of ORYX itself, without a person, is kept too.
        Factory.Operator = Guid.Empty; Assert.Equal(1, await Count(++quantity)); Assert.Equal(kept + 1, (await Kept()).Count);
    }

    [FinanceLedgerPostgresFact]
    public async Task A_daily_save_that_fails_leaves_no_fact_and_fails_as_before()
    {
        await Begin();
        var id = await Maker(); await Connect(id);
        await Factory.Bill(); await Factory.Receive(Factory.Bad100);
        var kept = (await Kept()).Count;
        await Sql("""ALTER TABLE "MaterialBatches" ADD CONSTRAINT refuse_count CHECK ("TotalQuantity" <> 777)""");
        try
        {
            await using var db = Factory.Open();
            var batch = await db.MaterialBatches.SingleAsync(item => item.Id == Factory.Bad100);
            batch.TotalQuantity = 777;
            var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal("refuse_count", Assert.IsType<PostgresException>(failure.InnerException).ConstraintName);
            Assert.Equal(kept, (await Kept()).Count);
            // The same screen saves again after correcting it: one fact, for what was saved.
            batch.TotalQuantity = 90; Assert.Equal(1, await db.SaveChangesAsync());
            var facts = await Kept();
            Assert.Equal((kept + 1, -10m), (facts.Count, facts[^1].Says.Quantity));
            // Work that is rolled back takes its fact with it.
            await using (var transaction = await db.Database.BeginTransactionAsync()) { batch.TotalQuantity = 80; await db.SaveChangesAsync(); await transaction.RollbackAsync(); }
            Assert.Equal(kept + 1, (await Kept()).Count);
        }
        finally { await Sql("""ALTER TABLE "MaterialBatches" DROP CONSTRAINT refuse_count"""); }
    }

    [FinanceLedgerPostgresFact]
    public async Task The_database_itself_keeps_what_daily_work_said()
    {
        await Begin();
        var id = await Maker(); await Connect(id); await Rates(id);
        await Factory.Bill(); await Factory.Receive(Factory.Good900); await Factory.Decide(Factory.Good900, BatchStatus.Approved); await Factory.Use(1); await ReadAll();
        Good(await Checking(c => c.Run(id, Books.Maker)));
        var hours = Good(await Hours(h => h.Create(id, new() { ProductionId = Factory.Run, Kind = FinanceProductionCost.Labour, WorkCentre = "Tablet line", Hours = 1, Date = Today }, Books.Maker)));
        async Task Stopped(string text) => Assert.Equal("FL001", (await Assert.ThrowsAsync<PostgresException>(() => Sql(text))).SqlState);
        await Stopped($"""UPDATE "FinanceDailyFacts" SET "Date" = '2020-01-01' WHERE "CompanyId" = '{id}'""");
        await Stopped($"""UPDATE "FinanceDailyLinks" SET "Area" = 0 WHERE "CompanyId" = '{id}' AND "Area" <> 0""");
        await Stopped($"""UPDATE "FinanceBatchHours" SET "Hours" = 9 WHERE "Id" = '{hours}'""");
        await Stopped($"""UPDATE "FinanceBatchHours" SET "Status" = 1, "DecidedAt" = now(), "DecidedById" = '{Books.Maker}' WHERE "Id" = '{hours}'""");
        await Stopped($"""UPDATE "FinanceDailyChecks" SET "Compared" = 0 WHERE "CompanyId" = '{id}'""");
        foreach (var table in new[] { "FinanceDailyLinks", "FinanceDailyFacts", "FinanceBatchHours", "FinanceDailyChecks" }) { await Stopped($"""DELETE FROM "{table}" WHERE "CompanyId" = '{id}'"""); await Stopped($"""TRUNCATE "{table}" CASCADE"""); }
        // Two companies can never both be fed by the same area.
        var other = await Maker();
        var twice = await Assert.ThrowsAsync<PostgresException>(() => Sql($"""INSERT INTO "FinanceDailyLinks" ("Id", "CompanyId", "Area", "FromDate", "SwitchedOnAt", "SwitchedOnById") VALUES (gen_random_uuid(), '{other}', 0, now(), now(), '{Books.Maker}')"""));
        Assert.Equal("IX_FinanceDailyLinks_OneLivePerArea", twice.ConstraintName);
        // A practice company starts again only once daily work is let go, and then keeps none of it.
        foreach (var area in Enum.GetValues<FinanceDailyArea>()) Good(await Daily(d => d.Switch(id, area, new() { Reason = "Start again" }, Books.Maker)));
        Good(await Practice(p => p.Reset(id, Books.Maker)));
        await using var db = Books.Open();
        Assert.False(await db.FinanceDailyFacts.AnyAsync(item => item.CompanyId == id) || await db.FinanceBatchHours.AnyAsync(item => item.CompanyId == id) || await db.FinanceDailyChecks.AnyAsync(item => item.CompanyId == id));
    }
}
