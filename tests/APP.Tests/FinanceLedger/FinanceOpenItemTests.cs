using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;

namespace APP.Tests.FinanceLedger;

public abstract class FinanceOpenItemRules : FinanceEventRules
{
    private const FinanceItemArea Customers = FinanceItemArea.Customers, Suppliers = FinanceItemArea.Suppliers, Claims = FinanceItemArea.Claims;
    private protected static DateOnly Day(int month, int day) => new(2026, month, day);

    private protected async Task<T> Open<T>(Func<FinanceOpenItems, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, Facts(db))); }
    private protected async Task<FinanceAgeingDto> Ageing(Guid id, FinanceItemArea area, DateOnly asOf) => Good(await Open(o => o.Ageing(id, area, asOf, Books.Maker)));
    private protected async Task<List<FinanceOpenItemDto>> Items(Guid id, FinanceItemArea area, DateOnly? asOf = null, bool settledToo = false) =>
        Good(await Open(o => o.Items(id, area, asOf ?? End, null, false, settledToo, 1, 100, Books.Maker))).Data;

    /// <summary>The test that decides this part: on each day, the items add up to the trial balance, account by account.</summary>
    private protected async Task Agrees(Guid id, params DateOnly[] days)
    {
        var roles = Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).Where(item => item.Control is not null).ToList();
        foreach (var day in days)
        {
            var balance = Good(await Books.Ledger(l => l.TrialBalance(id, day, Books.Maker))).Lines.ToDictionary(line => line.AccountId, line => line.Debit - line.Credit);
            var seen = 0;
            foreach (var area in Enum.GetValues<FinanceItemArea>())
            {
                var ageing = await Ageing(id, area, day);
                Assert.True(ageing.Agrees, $"{area} on {day}");
                foreach (var control in ageing.Controls) Assert.Equal((day, control.Name, (area == Suppliers ? -1 : 1) * balance.GetValueOrDefault(control.AccountId)), (day, control.Name, control.Items));
                var sum = ageing.Rows.Sum(row => row.NotDue + row.Days1To30 + row.Days31To60 + row.Days61To90 + row.Over90 + row.Unmatched);
                Assert.Equal((sum, sum), (ageing.Total.Total, ageing.Controls.Sum(item => item.Items)));
                Assert.Equal(sum, (await Items(id, area, day)).Sum(item => item.IsDocument ? item.Open : -item.Open));
                seen += ageing.Controls.Count;
            }
            Assert.Equal(roles.Count, seen);
        }
    }

    private protected FinanceEvent New(Guid company, FinanceEventType type, string key, DateOnly date, string party, string amount, decimal value, Guid? currency = null, params FinanceEventSettles[] settles) => new()
    {
        CompanyId = company, Type = type, SourceKey = key, EffectKey = key, Reference = key, Date = date, Description = key, CreatedById = Books.Maker, PartyKey = $"party:{party}", PartyName = party,
        Amounts = [new() { Name = amount, Amount = value, CurrencyId = currency ?? Books.Dollar }], Settles = [.. settles],
    };

    private protected FinanceEvent Bill(Guid company, string key, DateOnly date, decimal value, Guid? currency = null, string party = "Seller", DateOnly? due = null)
    {
        var bill = New(company, FinanceEventType.SupplierInvoiced, key, date, party, "value", value, currency); bill.DueDate = due; return bill;
    }

    private protected FinanceEvent Paid(Guid company, string key, DateOnly date, decimal value, Guid? currency = null, params FinanceEventSettles[] settles) =>
        New(company, FinanceEventType.SupplierPaid, key, date, "Seller", "paid", value, currency, settles);

    private protected static FinanceEventSettles For(string key, decimal? amount = null) => new() { SourceKey = key, Amount = amount };
    private protected async Task Say(params FinanceEvent[] facts) { foreach (var fact in facts) Assert.True(await Fact(f => f.Record(fact))); await PostAll(); }
    private protected async Task<string> Why(Guid id, string key) => (await Read(id, key)).WaitReason;
    private protected static MatchFinanceItemsRequest Pair(DateOnly date, decimal gain, params (Guid Id, decimal Amount)[] items) =>
        new() { RequestId = Guid.NewGuid(), Date = date, ExchangeGain = gain, Items = items.Select(item => new MatchFinanceItemRequest { Id = item.Id, Amount = item.Amount }).ToList() };

    protected async Task The_sample_story_has_the_expected_open_items_and_agrees_every_day()
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        Good(await Practice(p => p.LoadSample(id, new() { OtherCurrencyId = Books.Cedi }, Books.Maker)));
        await PostAll();
        await Agrees(id, [.. Enumerable.Range(0, 62).Select(day => Day(1, 1).AddDays(day)), End]);

        var customers = await Ageing(id, Customers, Day(2, 28));
        var row = Assert.Single(customers.Rows);
        Assert.Equal(("Example Pharmacy Group", 4_000m, 4_000m, 0m), (row.Name, row.Total, row.Days1To30, row.Unmatched));
        Assert.Equal((9_000m, 0m), ((await Ageing(id, Customers, Day(2, 19))).Total.NotDue, (await Ageing(id, Customers, Day(1, 26))).Total.Total));
        var invoice = Assert.Single(await Items(id, Customers, Day(2, 28)));
        Assert.Equal(("SAMPLE-11", 9_000m, 4_000m, Day(2, 26), 2), (invoice.Document, invoice.Amount, invoice.Open, invoice.DueDate!.Value, invoice.DaysLate));

        // The late freight went to four places, but it is one bill.
        var owed = await Items(id, Suppliers);
        Assert.Equal([("SAMPLE-07", 600m), ("SAMPLE-13", 180m)], owed.Select(item => (item.Document, item.Open)));
        Assert.Equal((1_000m, 0m), ((await Ageing(id, Claims, Day(2, 11))).Total.Total, (await Ageing(id, Claims, Day(2, 12))).Total.Total));
        var supplier = (await Items(id, Suppliers, settledToo: true)).Single(item => item.Document == "SAMPLE-03");
        var history = Good(await Open(o => o.Matches(id, supplier.Id, false, Books.Maker)));
        Assert.Equal([(Day(2, 10), 9_000m, "SAMPLE-14", true), (Day(2, 12), 1_000m, "SAMPLE-15", true)], history.Select(item => (item.Date, item.Amount, item.With.Single().Document, item.Automatic)));
        // Customers and suppliers have their own permissions, so one list does not open the other.
        Refused(await Open(o => o.Matches(id, supplier.Id, true, Books.Maker)), "FinanceLedger.Item");
    }

    protected async Task Part_payments_in_another_currency_close_the_bill_to_the_last_cent()
    {
        var id = await Company("trading", Books.Dollar);
        await Books.Rate(12m, Day(1, 10), id); await Books.Rate(12.5m, Day(2, 10), id); await Books.Rate(11.7m, Day(3, 10), id);
        await Say(Bill(id, "B-1", Day(1, 10), 10_000, Books.Cedi, due: Day(2, 9)), Paid(id, "P-1", Day(2, 10), 3_333.33m, Books.Cedi, For("B-1")));
        var half = Assert.Single(await Items(id, Suppliers));
        // 10,000 at 12 is 833.33. A third of it leaves two thirds, at the rate of the bill and not of the payment.
        Assert.Equal((833.33m, 555.55m, 6_666.67m, "B-1"), (half.Amount, half.Open, half.CurrencyOpen, half.Document));
        Assert.Equal(-555.55m, (await Books.Balances(id, End))["Suppliers"]);
        Assert.Equal(-(277.78m - 266.67m), (await Books.Balances(id, End))["Exchange gains and losses"]);
        await Say(Paid(id, "P-2", Day(3, 10), 6_666.67m, Books.Cedi, For("B-1", 6_666.67m)));
        Assert.Empty(await Items(id, Suppliers));
        var balances = await Books.Balances(id, End);
        Assert.DoesNotContain("Suppliers", balances.Keys);
        Assert.Equal(266.67m + 569.80m - 833.33m, balances["Exchange gains and losses"]);
        await Agrees(id, Day(1, 10), Day(2, 9), Day(2, 10), Day(3, 9), Day(3, 10));
        Assert.Equal(833.33m, (await Ageing(id, Suppliers, Day(2, 9))).Total.NotDue);
        // One payment for several bills in the order they are named, then what is left stays on the account.
        await Say(Bill(id, "B-2", Day(3, 11), 100), Bill(id, "B-3", Day(3, 12), 50), Paid(id, "P-3", Day(3, 13), 170, null, For("B-3"), For("B-2")));
        var left = Assert.Single(await Items(id, Suppliers));
        Assert.Equal(("P-3", 20m, false, (DateOnly?)null), (left.Document, left.Open, left.IsDocument, left.DueDate));
        Assert.Equal((-20m, -20m), ((await Ageing(id, Suppliers, End)).Total.Unmatched, (await Ageing(id, Suppliers, End)).Total.Total));
    }

    protected async Task A_payment_is_never_put_down_to_the_rate_or_lost_by_mistake()
    {
        var id = await Company("trading", Books.Dollar);
        await Books.Rate(12m, Day(1, 10), id);
        // Paid without saying what for: all of it stays open, and nothing goes to exchange differences.
        await Say(Paid(id, "ADVANCE", Day(1, 10), 1_200, Books.Cedi), Bill(id, "B-1", Day(1, 11), 100));
        Assert.Equal([("ADVANCE", 100m), ("B-1", 100m)], (await Items(id, Suppliers)).Select(item => (item.Document, item.Open)).Order());
        await Say(Paid(id, "EARLY", Day(1, 12), 10, null, For("B-9")), Paid(id, "MORE", Day(1, 12), 10, null, For("B-1", 11)), Paid(id, "CROSS", Day(1, 12), 1_200, Books.Cedi, For("B-1", 101)),
            Bill(id, "OTHERS", Day(1, 12), 5, party: "Another"), Paid(id, "WRONG", Day(1, 12), 5, null, For("OTHERS")));
        Assert.Contains("B-9, which is not posted yet", await Why(id, "EARLY"));
        Assert.Contains("more than the payment", await Why(id, "MORE"));
        Assert.Contains("more of a document in another currency", await Why(id, "CROSS"));
        Assert.Contains("another customer or supplier", await Why(id, "WRONG"));
        var twice = Paid(id, "TWICE", Day(1, 12), 10, null, For("B-1")); twice.Amounts.Add(new() { Name = "settled", Amount = 5, CurrencyId = Books.Dollar });
        await Say(twice);
        Assert.Contains("cannot also carry a settled amount", await Why(id, "TWICE"));
        // A dollar bill paid in cedis: the source says how much of the bill, and only the rate makes the difference.
        await Books.Rate(12.5m, Day(1, 20), id);
        await Say(Paid(id, "CEDIS", Day(1, 20), 600, Books.Cedi, For("B-1", 50)));
        Assert.Equal((50m, -2m), ((await Items(id, Suppliers)).Single(item => item.Document == "B-1").Open, (await Books.Balances(id, End))["Exchange gains and losses"]));
        // More than is still open: the money was really paid, so the rest waits on the account.
        await Say(Paid(id, "TOO-MUCH", Day(1, 21), 80, null, For("B-1", 80)));
        Assert.Equal(30m, (await Items(id, Suppliers)).Single(item => item.Document == "TOO-MUCH").Open);
        // A fact without a name still posts and shows apart.
        var nameless = Bill(id, "NAMELESS", Day(1, 22), 7); (nameless.PartyKey, nameless.PartyName) = (null, null);
        await Say(nameless);
        Assert.Equal((null, "Not named", 7m), ((await Ageing(id, Suppliers, End)).Rows[^1].PartyId, (await Ageing(id, Suppliers, End)).Rows[^1].Name, (await Ageing(id, Suppliers, End)).Rows[^1].Total));
        Assert.Equal(7, Assert.Single(Good(await Open(o => o.Items(id, Suppliers, End, null, true, false, 1, 20, Books.Maker))).Data).Open);
        await Agrees(id, Day(1, 10), Day(1, 15), Day(1, 20), End);
    }

    protected async Task Matching_by_hand_posts_the_rate_difference_and_undoing_it_takes_it_back()
    {
        var id = await Company("trading", Books.Dollar);
        await Books.Rate(12.5m, Day(1, 10), id); await Books.Rate(12m, Day(1, 20), id);
        await Say(Paid(id, "ADVANCE", Day(1, 10), 10_800, Books.Cedi), Bill(id, "B-1", Day(1, 20), 10_800, Books.Cedi), Bill(id, "B-2", Day(1, 20), 90), Paid(id, "P-2", Day(1, 21), 40));
        var items = (await Items(id, Suppliers)).ToDictionary(item => item.Document);
        // What an item can be matched with is the other side of the same name and account, and never an item of another area.
        await Say(Bill(id, "X-1", Day(1, 20), 5, party: "Another"));
        async Task<IEnumerable<string>> Fits(string document) => Good(await Open(o => o.Items(id, Suppliers, End, null, false, false, 1, 20, Books.Maker, items[document].Id))).Data.Select(item => item.Document).Order();
        Assert.Equal(["B-1", "B-2"], await Fits("ADVANCE"));
        Assert.Equal(["ADVANCE", "P-2"], await Fits("B-1"));
        Refused(await Open(o => o.Items(id, Customers, End, null, false, false, 1, 20, Books.Maker, items["B-1"].Id)), "FinanceLedger.Item");
        var other = Paid(id, "X-2", Day(1, 20), 5, null, For("X-1")); (other.PartyKey, other.PartyName) = ("party:Another", "Another");
        await Say(other);
        var pair = Pair(Day(1, 25), 0, (items["ADVANCE"].Id, 10_800), (items["B-1"].Id, 10_800));
        // 900 owed, 864 paid in advance: a gain of 36 that the person must see first.
        var preview = Good(await Open(o => o.Preview(id, pair, Books.Maker)));
        Assert.Equal((36m, Day(1, 20)), (preview.ExchangeGain, preview.EarliestDate));
        Refused(await Open(o => o.Match(id, pair, Books.Maker)), "FinanceLedger.ExchangeGain");
        pair.ExchangeGain = 36; pair.Date = Day(1, 19);
        Refused(await Open(o => o.Match(id, pair, Books.Maker)), "FinanceLedger.MatchDate");
        pair.Date = Day(1, 25);
        var match = Good(await Open(o => o.Match(id, pair, Books.Maker)));
        Assert.Equal(match, Good(await Open(o => o.Match(id, pair, Books.Maker))));
        Assert.Equal(-36, (await Books.Balances(id, End))["Exchange gains and losses"]);
        Assert.Equal(["B-2", "P-2"], (await Items(id, Suppliers)).Select(item => item.Document).Order());
        Assert.Equal(4, (await Items(id, Suppliers, Day(1, 24))).Count);
        await Agrees(id, Day(1, 19), Day(1, 24), Day(1, 25), End);

        Refused(await Open(o => o.Match(id, Pair(Day(1, 25), 0, (items["B-2"].Id, 50), (items["P-2"].Id, 40)), Books.Maker)), "FinanceLedger.MatchAmount");
        Refused(await Open(o => o.Match(id, Pair(Day(1, 25), 0, (items["B-2"].Id, 41), (items["P-2"].Id, 41)), Books.Maker)), "FinanceLedger.MatchAmount");
        Refused(await Open(o => o.Match(id, Pair(Day(1, 25), 0, (items["B-2"].Id, 0), (items["P-2"].Id, 0)), Books.Maker)), "FinanceLedger.Amount");
        Refused(await Open(o => o.Match(id, Pair(Day(1, 25), 0, (items["B-2"].Id, 40)), Books.Maker)), "FinanceLedger.MatchItems");
        Refused(await Open(o => o.Match(id, Pair(Day(1, 25), 0, (items["B-2"].Id, 40), (Guid.NewGuid(), 40)), Books.Maker)), "FinanceLedger.Item");

        UndoFinanceMatchRequest undo = new() { RequestId = Guid.NewGuid(), Date = Day(1, 24), Reason = "Wrong bill" };
        Refused(await Open(o => o.Undo(id, match, undo, Books.Maker)), "FinanceLedger.MatchDate");
        undo.Date = Day(2, 5); undo.Reason = " ";
        Refused(await Open(o => o.Undo(id, match, undo, Books.Maker)), "FinanceLedger.Reason");
        undo.Reason = "Wrong bill";
        var undone = Good(await Open(o => o.Undo(id, match, undo, Books.Maker)));
        Assert.Equal(undone, Good(await Open(o => o.Undo(id, match, undo, Books.Maker))));
        Refused(await Open(o => o.Undo(id, match, new() { RequestId = Guid.NewGuid(), Date = Day(2, 6), Reason = "Again" }, Books.Maker)), "FinanceLedger.Undo");
        Refused(await Open(o => o.Undo(id, undone, new() { RequestId = Guid.NewGuid(), Date = Day(2, 6), Reason = "Again" }, Books.Maker)), "FinanceLedger.Undo");
        // Open again from that day, with no exchange difference left and no stray item. The days before it did not change.
        Assert.Equal(["ADVANCE", "B-1", "B-2", "P-2"], (await Items(id, Suppliers)).Select(item => item.Document).Order());
        Assert.Equal(2, (await Items(id, Suppliers, Day(2, 4))).Count);
        Assert.DoesNotContain("Exchange gains and losses", (await Books.Balances(id, End)).Keys);
        await Agrees(id, Day(1, 24), Day(1, 25), Day(2, 4), Day(2, 5), End);
        var history = Good(await Open(o => o.Matches(id, items["B-1"].Id, false, Books.Maker)));
        Assert.Equal([(10_800m, false, true, false), (-10_800m, true, false, false)], history.Select(item => (item.CurrencyAmount, item.IsUndo, item.IsUndone, item.CanUndo)));
        // They can be matched again, but not before the day they were opened again.
        Refused(await Open(o => o.Match(id, Pair(Day(1, 26), 36, (items["ADVANCE"].Id, 10_800), (items["B-1"].Id, 10_800)), Books.Maker)), "FinanceLedger.MatchDate");
        Good(await Open(o => o.Match(id, Pair(Day(2, 6), 18, (items["ADVANCE"].Id, 5_400), (items["B-1"].Id, 5_400)), Books.Maker)));
        await Agrees(id, Day(2, 5), Day(2, 6), End);
    }

    protected async Task A_matched_entry_is_reversed_only_after_undoing_and_a_reversal_closes_its_items()
    {
        var id = await Company("trading", Books.Dollar);
        await Say(Bill(id, "B-1", Day(1, 10), 100), Paid(id, "P-1", Day(1, 12), 60, null, For("B-1")));
        var bill = (await Items(id, Suppliers)).Single();
        Task<Result<Guid>> Back(DateOnly date) => Books.Ledger(l => l.Reverse(id, bill.EntryId, new() { RequestId = Guid.NewGuid(), Date = date, Reason = "Wrong bill" }, Books.Maker));
        Refused(await Back(Day(2, 1)), "FinanceLedger.Matched");
        var match = Good(await Open(o => o.Matches(id, bill.Id, false, Books.Maker))).Single();
        Good(await Open(o => o.Undo(id, match.Id, new() { RequestId = Guid.NewGuid(), Date = Day(1, 20), Reason = "Bill is wrong" }, Books.Maker)));
        Refused(await Back(Day(1, 15)), "FinanceLedger.ReversalDate");
        var reversal = Good(await Back(Day(2, 1)));
        // Someone matches it while the reversal waits: approval must not leave a payment against nothing.
        var paid = (await Items(id, Suppliers)).Single(item => item.Document == "P-1");
        var again = Good(await Open(o => o.Match(id, Pair(Day(1, 21), 0, (bill.Id, 60), (paid.Id, 60)), Books.Maker)));
        Refused(await Books.Ledger(l => l.Approve(id, reversal, Books.Checker)), "FinanceLedger.Matched");
        Good(await Open(o => o.Undo(id, again, new() { RequestId = Guid.NewGuid(), Date = Day(1, 22), Reason = "Bill is wrong" }, Books.Maker)));
        Good(await Books.Ledger(l => l.Approve(id, reversal, Books.Checker)));
        Assert.Equal(["P-1"], (await Items(id, Suppliers)).Select(item => item.Document));
        var closing = Good(await Open(o => o.Matches(id, bill.Id, false, Books.Maker)))[^1];
        Assert.False(closing.CanUndo);
        Refused(await Open(o => o.Undo(id, closing.Id, new() { RequestId = Guid.NewGuid(), Date = Day(2, 2), Reason = "No" }, Books.Maker)), "FinanceLedger.Undo");
        await Agrees(id, Day(1, 11), Day(1, 12), Day(1, 20), Day(1, 21), Day(1, 22), Day(1, 31), Day(2, 1));
    }

    protected async Task Entries_by_hand_name_the_customer_or_supplier_and_take_the_due_date()
    {
        var id = await Company("trading", Books.Dollar);
        var uses = Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).Where(item => item.Role is not null).ToDictionary(item => item.Role!.Value);
        var buyer = await Books.Party(" Corner Pharmacy ", 45, id);
        CreateFinanceEntryLineRequest Line(FinanceAccountRole use, FinanceSide side, Guid? party) => new() { AccountId = uses[use].Id, Side = side, Amount = 80, CurrencyId = Books.Dollar, PartyId = party, Document = party is null ? null : " INV-7 " };
        Task<Result<Guid>> Enter(CreateFinanceEntryLineRequest left, CreateFinanceEntryLineRequest right) => Books.Ledger(l => l.Create(id, Request(Day(1, 5), left, right), Books.Maker));
        Refused(await Enter(Line(FinanceAccountRole.Customers, FinanceSide.Debit, null), Line(FinanceAccountRole.Revenue, FinanceSide.Credit, null)), "FinanceLedger.Party");
        Refused(await Enter(Line(FinanceAccountRole.Customers, FinanceSide.Debit, buyer), Line(FinanceAccountRole.Revenue, FinanceSide.Credit, buyer)), "FinanceLedger.Party");
        var stranger = await Books.Party("Elsewhere");
        Refused(await Enter(Line(FinanceAccountRole.Customers, FinanceSide.Debit, stranger), Line(FinanceAccountRole.Revenue, FinanceSide.Credit, null)), "FinanceLedger.Party");
        var entry = await Books.Post(id, Day(1, 5), Line(FinanceAccountRole.Customers, FinanceSide.Debit, buyer), Line(FinanceAccountRole.Revenue, FinanceSide.Credit, null));
        var line = Good(await Books.Ledger(l => l.Entry(id, entry, Books.Maker))).Lines[0];
        Assert.Equal(("Corner Pharmacy", "INV-7", Day(2, 19)), (line.Party, line.Document, line.DueDate!.Value));
        var ages = new List<decimal>();
        foreach (var day in new[] { Day(2, 19), Day(2, 20), Day(3, 21), Day(3, 22), Day(4, 20), Day(4, 21), Day(5, 20), Day(5, 21) })
        {
            var total = (await Ageing(id, Customers, day)).Total;
            ages.Add(new[] { total.NotDue, total.Days1To30, total.Days31To60, total.Days61To90, total.Over90 }.ToList().IndexOf(80));
        }
        Assert.Equal([0, 1, 1, 2, 2, 3, 3, 4], ages);

        await using var db = Books.Open();
        var names = new FinanceParties(db);
        Refused(await names.Create(id, new() { Name = "corner pharmacy" }, Books.Maker), "FinanceLedger.PartyName");
        Refused(await names.Create(id, new() { Name = "Other", PaymentDays = 366 }, Books.Maker), "FinanceLedger.PaymentDays");
        Good(await names.Edit(id, buyer, new() { Name = "Corner Pharmacy Ltd", PaymentDays = 10 }, Books.Maker));
        Refused(await names.Edit(id, buyer, new() { Name = "Late", PaymentDays = 10 }, Books.Maker), "FinanceLedger.Changed");
        Assert.Equal(("Corner Pharmacy Ltd", 10), (Assert.Single(Good(await names.List(id, "PHARM", 1, 20, Books.Maker)).Data).Name, names.List(id, null, 1, 20, Books.Maker).Result.Value.Data[0].PaymentDays));
        Assert.Equal(Day(2, 19), Assert.Single(await Items(id, Customers)).DueDate);
    }

    protected async Task An_account_that_loses_its_use_still_agrees_on_earlier_days()
    {
        var id = await Company("trading", Books.Dollar);
        await Say(Bill(id, "B-1", Day(1, 10), 100), Paid(id, "P-1", Day(1, 20), 100, null, For("B-1")));
        async Task<FinanceAccountDto> Account(string name) => Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).Single(item => item.Name == name);
        var old = await Account("Suppliers");
        Refused(await Books.Setup(s => s.SetAccountRole(id, old.Id, new() { Role = null, Version = old.Version }, Books.Maker)).ContinueWith(async done =>
        {
            Good(await done);
            var freed = await Account("Suppliers");
            Assert.Equal((null, FinanceAccountRole.Suppliers), (freed.Role, freed.Control));
            return await Books.Setup(s => s.SetAccountRole(id, freed.Id, new() { Role = FinanceAccountRole.Bank, Version = freed.Version }, Books.Maker));
        }).Unwrap(), "FinanceLedger.Role");
        old = await Account("Suppliers");
        Good(await Books.Setup(s => s.CloseAccount(id, old.Id, new() { Version = old.Version }, Books.Maker)));
        var other = Good(await Books.Setup(s => s.CreateAccount(id, new() { Number = "2010", Name = "New suppliers", Type = FinanceAccountType.Liability }, Books.Maker)));
        Good(await Books.Setup(s => s.SetAccountRole(id, other, new() { Role = FinanceAccountRole.Suppliers }, Books.Maker)));
        await Say(Bill(id, "B-2", Day(2, 1), 30));
        Assert.Equal((100m, 30m), ((await Ageing(id, Suppliers, Day(1, 15))).Total.Total, (await Ageing(id, Suppliers, End)).Total.Total));
        await Agrees(id, Day(1, 15), Day(1, 20), End);
    }

    protected async Task Each_step_needs_its_own_key_and_membership()
    {
        var id = await Company("trading", Books.Dollar);
        await Say(Bill(id, "B-1", Day(1, 10), 100), Paid(id, "P-1", Day(1, 12), 60, null, For("B-1")));
        var match = Good(await Open(async o => await o.Matches(id, (await Items(id, Suppliers)).Single().Id, false, Books.Maker))).Single().Id;
        var party = await Books.Party("Someone", company: id);
        async Task<T> Names<T>(Func<FinanceParties, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
        var steps = new Dictionary<string, Func<Guid, Task<Result>>>
        {
            [PermissionKeys.CanAllocateFinancePayment] = async who => await Open(o => o.Match(id, Pair(Day(2, 1), 0), who)),
            [PermissionKeys.CanReverseFinanceAllocation] = async who => await Open(o => o.Undo(id, match, new() { RequestId = Guid.NewGuid(), Date = Day(2, 1), Reason = "X" }, who)),
            [PermissionKeys.CanCreateFinanceParty] = async who => await Names(n => n.Create(id, new() { Name = "New" }, who)),
            [PermissionKeys.CanEditFinanceParty] = async who => await Names(n => n.Edit(id, party, new() { Name = "New" }, who)),
        };
        Assert.Equal(Keys.Where(key => !key.StartsWith("CanView") && new[] { "FinancePayment", "FinanceAllocation", "FinanceParty" }.Any(key.Contains) && !FinanceBankRules.BankKeys.Contains(key)).Order(), steps.Keys.Order());
        var outsider = await Books.Person(Keys);
        foreach (var (key, step) in steps)
        {
            var person = await Books.Person(Keys.Where(other => other != key).ToArray());
            Good(await Books.Setup(s => s.SetMembers(id, new() { UserIds = [Books.Maker, Books.Checker, person] }, Books.Maker)));
            Assert.Equal((key, "FinanceLedger.Permission"), (key, (await step(person)).Errors[0].Code));
            Assert.Equal((key, "FinanceLedger.Company"), (key, (await step(outsider)).Errors[0].Code));
        }
        Refused(await Open(o => o.Ageing(id, Suppliers, End, outsider)), "FinanceLedger.Company");
        Refused(await Open(o => o.Items(id, Suppliers, End, null, false, false, 1, 20, outsider)), "FinanceLedger.Company");
        Refused(await Open(o => o.Matches(id, match, false, outsider)), "FinanceLedger.Company");
        Refused(await Open(o => o.Preview(id, Pair(End, 0), outsider)), "FinanceLedger.Company");
        Refused(await Names(n => n.List(id, null, 1, 20, outsider)), "FinanceLedger.Company");
        // An item, a match or a name of one company cannot be reached through another.
        var second = await Company("trading", Books.Dollar);
        Refused(await Open(o => o.Undo(second, match, new() { RequestId = Guid.NewGuid(), Date = Day(2, 1), Reason = "X" }, Books.Maker)), "FinanceLedger.Match");
        Refused(await Names(n => n.Edit(second, party, new() { Name = "New" }, Books.Maker)), "FinanceLedger.Party");
        var bill = (await Items(id, Suppliers)).Single();
        Refused(await Open(o => o.Match(second, Pair(Day(2, 1), 0, (bill.Id, 1), (Guid.NewGuid(), 1)), Books.Maker)), "FinanceLedger.Item");
    }

    /// <summary>Two hundred random steps. A separate list of what should be open, kept by the test, must match ORYX on any day.</summary>
    protected async Task Random_work_agrees_with_the_ledger_and_with_a_separate_list_on_any_day()
    {
        var random = new Random(20260105);
        var id = await Company("trading", Books.Dollar);
        for (var month = 1; month <= 6; month++) foreach (var day in new[] { 1, 7, 13, 19, 25 }) await Books.Rate(11m + random.Next(0, 300) / 100m, Day(month, day), id);
        DateOnly Some() => Day(1, 1).AddDays(random.Next(0, 150));
        var facts = new List<FinanceEvent>();
        for (var i = 0; i < 60; i++)
        {
            var (customer, name, currency, value) = (i % 2 == 0, $"Name {random.Next(3)}", random.Next(3) == 0 ? Books.Cedi : Books.Dollar, random.Next(1, 100_000) / 100m);
            var bills = facts.Where(fact => fact.PartyName == name && fact.Amounts[0].CurrencyId == currency && fact.Type == (customer ? FinanceEventType.GoodsDelivered : FinanceEventType.SupplierInvoiced)).ToList();
            if (random.Next(5) < 3 || bills.Count == 0)
                facts.Add(New(id, customer ? FinanceEventType.GoodsDelivered : FinanceEventType.SupplierInvoiced, $"DOC-{i}", Some(), name, customer ? "sales" : "value", value, currency));
            else
            {
                var bill = bills[random.Next(bills.Count)];
                var settles = random.Next(4) == 0 ? Array.Empty<FinanceEventSettles>() : [For(bill.SourceKey)];
                facts.Add(New(id, customer ? FinanceEventType.CustomerPaid : FinanceEventType.SupplierPaid, $"PAY-{i}", Some(), name, customer ? "received" : "paid", value, currency, settles));
            }
        }
        await Say([.. facts]);
        Assert.Empty(Good(await Fact(f => f.List(id, FinanceEventStatus.Waiting, 1, 100, Books.Maker))).Data);
        for (var step = 0; step < 60; step++)
        {
            var area = random.Next(2) == 0 ? Customers : Suppliers;
            if (random.Next(4) == 0)
            {
                Guid[] made;
                await using (var db = Books.Open())
                    made = await db.FinanceMatches.Where(item => item.CompanyId == id && item.UndoesMatchId == null && (item.EventId == null || item.Event.Type != FinanceEventType.SettlementDifference) && !db.FinanceMatches.Any(other => other.UndoesMatchId == item.Id)).OrderBy(item => item.Date).ThenBy(item => item.CreatedAt).Select(item => item.Id).ToArrayAsync();
                if (made.Length > 0) await Open(o => o.Undo(id, made[random.Next(made.Length)], new() { RequestId = Guid.NewGuid(), Date = Day(6, 1).AddDays(random.Next(25)), Reason = "Random" }, Books.Maker));
                continue;
            }
            var open = await Items(id, area);
            var money = open.Where(item => !item.IsDocument).OrderBy(_ => random.Next()).FirstOrDefault();
            var document = money is null ? null : open.Where(item => item.IsDocument && item.PartyId == money.PartyId && item.AccountId == money.AccountId && item.Currency.Id == money.Currency.Id).OrderBy(_ => random.Next()).FirstOrDefault();
            if (document is null) continue;
            var amount = Math.Max(0.01m, Math.Round(Math.Min(money.CurrencyOpen, document.CurrencyOpen) * (random.Next(3) == 0 ? 1 : (decimal)random.NextDouble()), 2));
            var wanted = Pair(Day(6, 1).AddDays(random.Next(25)), 0, (money.Id, amount), (document.Id, amount));
            var preview = await Open(o => o.Preview(id, wanted, Books.Maker));
            if (preview.IsFailure) continue;
            wanted.ExchangeGain = preview.Value.ExchangeGain;
            await Open(o => o.Match(id, wanted, Books.Maker));
        }
        // Rebuilt from the raw rows, without the code under test.
        await using var read = Books.Open();
        var lines = await read.FinanceEntryLines.Where(line => line.Entry.CompanyId == id && line.PartyId != null).Select(line => new { line.Id, line.PartyId, line.Entry.Date, Signed = line.Debit - line.Credit, Customer = line.Account.Role == FinanceAccountRole.Customers }).ToListAsync();
        var taken = await read.FinanceMatchLines.Where(part => part.Match.CompanyId == id).Select(part => new { part.EntryLineId, part.Match.Date, part.Amount, part.Match.UndoesMatchId }).ToListAsync();
        Assert.True(taken.Count(item => item.UndoesMatchId != null) >= 4 && taken.Count > 60, $"Too little happened: {taken.Count}");
        var days = Enumerable.Range(0, 14).Select(_ => Day(1, 1).AddDays(random.Next(0, 180))).Append(End).ToArray();
        await Agrees(id, days);
        foreach (var day in days)
            foreach (var (area, customer) in new[] { (Customers, true), (Suppliers, false) })
            {
                var expected = lines.Where(line => line.Customer == customer && line.Date <= day).Select(line => (line.Id, Open: Math.Abs(line.Signed) - Math.Abs(taken.Where(part => part.EntryLineId == line.Id && part.Date <= day).Sum(part => part.Amount))))
                    .Where(item => item.Open != 0).OrderBy(item => item.Id).ToList();
                Assert.All(expected, item => Assert.True(item.Open > 0));
                Assert.Equal(expected, (await Items(id, area, day)).Select(item => (item.Id, item.Open)).OrderBy(item => item.Id));
            }
    }
}

public class FinanceOpenItemTests : FinanceOpenItemRules, IAsyncLifetime
{
    private readonly DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    public Task InitializeAsync() { Books = new(options); return Books.Start(); }
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact] public Task Sample_story() => The_sample_story_has_the_expected_open_items_and_agrees_every_day();
    [Fact] public Task Part_payments() => Part_payments_in_another_currency_close_the_bill_to_the_last_cent();
    [Fact] public Task Mistakes() => A_payment_is_never_put_down_to_the_rate_or_lost_by_mistake();
    [Fact] public Task By_hand() => Matching_by_hand_posts_the_rate_difference_and_undoing_it_takes_it_back();
    [Fact] public Task Reversals() => A_matched_entry_is_reversed_only_after_undoing_and_a_reversal_closes_its_items();
    [Fact] public Task Entries() => Entries_by_hand_name_the_customer_or_supplier_and_take_the_due_date();
    [Fact] public Task Lost_use() => An_account_that_loses_its_use_still_agrees_on_earlier_days();
    [Fact] public Task Keys_and_membership() => Each_step_needs_its_own_key_and_membership();
    [Fact] public Task Any_day() => Random_work_agrees_with_the_ledger_and_with_a_separate_list_on_any_day();
}

/// <summary>The same rules on real PostgreSQL, and those only a real database can show.</summary>
public class FinanceOpenItemPostgresTests(FinanceLedgerDatabase database) : FinanceOpenItemRules, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }

    [FinanceLedgerPostgresFact] public Task Sample_story() => Run(The_sample_story_has_the_expected_open_items_and_agrees_every_day);
    [FinanceLedgerPostgresFact] public Task Part_payments() => Run(Part_payments_in_another_currency_close_the_bill_to_the_last_cent);
    [FinanceLedgerPostgresFact] public Task Mistakes() => Run(A_payment_is_never_put_down_to_the_rate_or_lost_by_mistake);
    [FinanceLedgerPostgresFact] public Task By_hand() => Run(Matching_by_hand_posts_the_rate_difference_and_undoing_it_takes_it_back);
    [FinanceLedgerPostgresFact] public Task Reversals() => Run(A_matched_entry_is_reversed_only_after_undoing_and_a_reversal_closes_its_items);
    [FinanceLedgerPostgresFact] public Task Entries() => Run(Entries_by_hand_name_the_customer_or_supplier_and_take_the_due_date);
    [FinanceLedgerPostgresFact] public Task Lost_use() => Run(An_account_that_loses_its_use_still_agrees_on_earlier_days);
    [FinanceLedgerPostgresFact] public Task Keys_and_membership() => Run(Each_step_needs_its_own_key_and_membership);
    [FinanceLedgerPostgresFact] public Task Any_day() => Run(Random_work_agrees_with_the_ledger_and_with_a_separate_list_on_any_day);

    /// <summary>Oracle O23: twelve people settle the same bill at once, and together they never take more than it holds.</summary>
    [FinanceLedgerPostgresFact]
    public Task Matches_at_the_same_time_never_take_more_than_is_open() => Run(async () =>
    {
        var id = await Company("trading", Books.Dollar);
        await Say([Bill(id, "B-1", Day(1, 10), 100), .. Enumerable.Range(1, 12).Select(i => Paid(id, $"P-{i:00}", Day(1, 11), 30))]);
        var items = await Items(id, FinanceItemArea.Suppliers);
        var bill = items.Single(item => item.IsDocument).Id;
        var answers = await Task.WhenAll(items.Where(item => !item.IsDocument).Select(item => Open(o => o.Match(id, Pair(Day(1, 12), 0, (bill, 30), (item.Id, 30)), Books.Maker))));
        Assert.Equal(3, answers.Count(answer => answer.IsSuccess));
        Assert.Equal(10, (await Items(id, FinanceItemArea.Suppliers)).Single(item => item.IsDocument).Open);
        await Agrees(id, Day(1, 11), Day(1, 12));
    });

    [FinanceLedgerPostgresFact]
    public Task Direct_sql_cannot_make_change_or_remove_a_wrong_match() => Run(async () =>
    {
        var id = await Company("trading", Books.Dollar);
        await Say(Bill(id, "B-1", Day(1, 10), 100), Bill(id, "X-1", Day(1, 10), 100, party: "Another"), Paid(id, "P-1", Day(1, 11), 70), Paid(id, "P-2", Day(1, 11), 70));
        var items = (await Items(id, FinanceItemArea.Suppliers)).ToDictionary(item => item.Document, item => item.Id);
        var made = Good(await Open(o => o.Match(id, Pair(Day(1, 20), 0, (items["B-1"], 70), (items["P-1"], 70)), Books.Maker)));
        async Task Stopped(string sql)
        {
            await using var db = database.Open(); await using var transaction = await db.Database.BeginTransactionAsync();
            Assert.Equal("FL001", (await Assert.ThrowsAsync<PostgresException>(async () => { await db.Database.ExecuteSqlRawAsync(sql); await transaction.CommitAsync(); })).SqlState);
        }
        string Make(string date, int count, string undoes, params (string Item, decimal Amount)[] parts)
        {
            var match = Guid.NewGuid();
            return $"""
                INSERT INTO "FinanceMatches" ("Id", "CompanyId", "RequestId", "Date", "LineCount", "UndoesMatchId", "CreatedAt", "CreatedById") VALUES ('{match}', '{id}', gen_random_uuid(), '{date}', {count}, {undoes}, now(), '{Books.Maker}');
                """ + string.Concat(parts.Select(part => FormattableString.Invariant($"""INSERT INTO "FinanceMatchLines" ("Id", "MatchId", "EntryLineId", "Amount", "CurrencyAmount") VALUES (gen_random_uuid(), '{match}', '{items[part.Item]}', {part.Amount}, {part.Amount});""")));
        }
        await Stopped(Make("2026-01-21", 0, "NULL"));
        await Stopped(Make("2026-01-21", 2, "NULL", ("B-1", -30), ("P-2", 29)));
        await Stopped(Make("2026-01-21", 3, "NULL", ("B-1", -30), ("P-2", 30)));
        await Stopped(Make("2026-01-21", 2, "NULL", ("B-1", -31), ("P-2", 31)));
        await Stopped(Make("2026-01-21", 2, "NULL", ("B-1", 5), ("P-2", -5)));
        await Stopped(Make("2026-01-21", 2, "NULL", ("X-1", -30), ("P-2", 30)));
        await Stopped(Make("2026-01-09", 2, "NULL", ("B-1", -30), ("P-2", 30)));
        // Room today, but not on an earlier day once the older match counts too.
        await Stopped(Make("2026-01-21", 2, $"'{made}'", ("B-1", 60), ("P-1", -60)));
        await Stopped($"""UPDATE "FinanceMatches" SET "Date" = '2026-01-22' WHERE "Id" = '{made}'""");
        await Stopped($"""UPDATE "FinanceMatchLines" SET "Amount" = 1 WHERE "MatchId" = '{made}'""");
        await Stopped($"""INSERT INTO "FinanceMatchLines" ("Id", "MatchId", "EntryLineId", "Amount", "CurrencyAmount") VALUES (gen_random_uuid(), '{made}', '{items["P-2"]}', 0, 0)""");
        await Stopped($"""DELETE FROM "FinanceMatchLines" WHERE "MatchId" = '{made}'""");
        await Stopped($"""DELETE FROM "FinanceMatches" WHERE "Id" = '{made}'""");
        await Stopped("""TRUNCATE "FinanceMatches" CASCADE""");
        await Stopped($"""DELETE FROM "FinanceParties" WHERE "CompanyId" = '{id}'""");
        await Stopped($"""UPDATE "FinanceParties" SET "Key" = 'x' WHERE "CompanyId" = '{id}' AND "Name" = 'Seller'""");
        await Stopped($"""UPDATE "FinanceEntryLines" SET "DueDate" = '2026-12-01' WHERE "Id" = '{items["B-1"]}'""");
        await Fact(f => f.Record(Paid(id, "LATER", Day(1, 12), 5, null, For("NOT-YET")))); await PostAll();
        await Stopped($"""UPDATE "FinanceEvents" SET "Settles" = '[]' WHERE "CompanyId" = '{id}' AND "Reference" = 'LATER'""");
        // A closed month keeps its ageing: nothing can be matched or undone in it.
        await using (var db = database.Open()) await db.Database.ExecuteSqlInterpolatedAsync($"""UPDATE "FinancePeriods" SET "Status" = 2 WHERE "CompanyId" = {id} AND "Number" = 1""");
        await Stopped(Make("2026-01-21", 2, "NULL", ("B-1", -30), ("P-2", 30)));
        Refused(await Open(o => o.Undo(id, made, new() { RequestId = Guid.NewGuid(), Date = Day(1, 25), Reason = "Late" }, Books.Maker)), "FinanceLedger.PeriodClosed");
        Good(await Open(o => o.Match(id, Pair(Day(2, 1), 0, (items["B-1"], 30), (items["P-2"], 30)), Books.Maker)));
        await Agrees(id, Day(1, 19), Day(1, 20), Day(1, 31), Day(2, 1));
    });

    [FinanceLedgerPostgresFact]
    public Task A_reset_removes_matches_and_the_names_facts_brought() => Run(async () =>
    {
        var id = await Company("trading", Books.Dollar);
        await Books.Party("Kept", company: id);
        await Say(Bill(id, "B-1", Day(1, 10), 100), Paid(id, "P-1", Day(1, 12), 60, null, For("B-1")));
        var match = Good(await Open(async o => await o.Matches(id, (await Items(id, FinanceItemArea.Suppliers)).Single().Id, false, Books.Maker))).Single().Id;
        Good(await Open(o => o.Undo(id, match, new() { RequestId = Guid.NewGuid(), Date = Day(1, 20), Reason = "Test" }, Books.Maker)));
        Good(await Practice(p => p.Reset(id, Books.Maker)));
        await using var db = database.Open();
        Assert.Equal(["Kept"], await db.FinanceParties.Where(item => item.CompanyId == id).Select(item => item.Name).ToListAsync());
        Assert.False(await db.FinanceMatches.AnyAsync(item => item.CompanyId == id));
        await Say(Bill(id, "B-1", Day(1, 10), 100));
        await Agrees(id, End);
    });

    /// <summary>A company that was in use before this part: its earlier lines carry no name, and they still count.</summary>
    [FinanceLedgerPostgresFact]
    public async Task Lines_from_before_the_migration_are_open_items_without_a_name()
    {
        var other = new FinanceLedgerDatabase(); await other.InitializeAsync();
        try
        {
            Books = new(other.Options); await Books.Start();
            var id = await Company("trading", Books.Dollar);
            await Say(Bill(id, "B-1", Day(1, 10), 100));
            await using var db = other.Open();
            var migrator = db.GetService<IMigrator>();
            var all = db.Database.GetMigrations().ToList();
            var (before, target) = (all.Single(name => name.EndsWith("_AddFinanceStatementGroups")), all.Single(name => name.EndsWith("_AddFinancePaymentsAndBank")));
            await db.Database.ExecuteSqlRawAsync(migrator.GenerateScript(target, before));
            await db.Database.ExecuteSqlRawAsync(migrator.GenerateScript(before, target));
            await Agrees(id, Day(1, 9), Day(1, 10), End);
            Assert.Equal((100m, "Not named"), ((await Ageing(id, FinanceItemArea.Suppliers, End)).Total.Total, (await Ageing(id, FinanceItemArea.Suppliers, End)).Rows.Single().Name));
        }
        finally { await other.DisposeAsync(); }
    }
}
