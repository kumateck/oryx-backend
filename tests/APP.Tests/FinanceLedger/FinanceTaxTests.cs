using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;

namespace APP.Tests.FinanceLedger;

public class FinanceTaxRuleTests
{
    private static readonly FinancePackTaxReturnDto Vat = FinancePacks.Latest("ghana").Tax.Returns.Single(item => item.Key == "VAT");

    [Theory]
    [InlineData(4.99, 0)]
    [InlineData(5, 0.05)]
    [InlineData(40, 0.4)]
    [InlineData(95, 0.95)]
    [InlineData(95.01, 1)]
    public void The_share_that_can_be_claimed_follows_the_limits_of_the_country(double taxable, double expected) => Assert.Equal((decimal)expected, FinanceTaxReturns.Share((decimal)taxable, 100, Vat));

    [Fact]
    public void Due_days_are_the_fifteenth_or_the_last_working_day()
    {
        var withheld = FinancePacks.Latest("ghana").Tax.Returns.Single(item => item.Key == "WHT");
        Assert.Equal(new DateOnly(2026, 2, 15), FinanceTaxReturns.DueDate(withheld, new(2026, 1, 31)));
        Assert.Equal(new DateOnly(2026, 2, 27), FinanceTaxReturns.DueDate(Vat, new(2026, 1, 31)));
    }

    [Fact]
    public void Every_code_of_a_country_pack_can_work_and_names_its_source_and_return()
    {
        foreach (var pack in FinancePacks.All.Where(pack => pack.Tax is not null))
        {
            Assert.Equal(pack.Tax.Codes.Count, pack.Tax.Codes.DistinctBy(item => item.Code).Count());
            Assert.All(pack.Tax.Codes, item =>
            {
                Assert.Null(FinanceTaxCodes.Wrong(FinanceTaxCodes.Made(Guid.NewGuid(), pack, item, Guid.NewGuid())));
                Assert.True(item.Return is null || pack.Tax.Returns.Any(known => known.Key == item.Return), item.Code);
            });
            string[] needed = [pack.Tax.IncomeTax.GeneralCode, .. pack.Tax.IncomeTax.LevyCodes];
            Assert.All(needed, code => Assert.Equal(FinanceTaxKind.Profit, pack.Tax.Codes.Single(item => item.Code == code).Kind));
        }
    }
}

public abstract class FinanceTaxRules : FinanceOpenItemRules
{
    private protected static readonly DateOnly Today = new(2027, 6, 1);

    private protected async Task<T> Codes<T>(Func<FinanceTaxCodes, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private protected async Task<T> Taxes<T>(Func<FinanceTaxes, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, new(db))); }
    private protected async Task<T> Returns<T>(Func<FinanceTaxReturns, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, new(db))); }
    private protected async Task<T> Reports<T>(Func<FinanceTaxReports, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private protected async Task<T> Income<T>(Func<FinanceIncomeTax, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, new(db))); }

    /// <summary>A company whose tax is in cedi, with every code of the pack approved except the ones left out.</summary>
    private protected async Task<Guid> Taxed(Guid currency, params string[] waiting)
    {
        var id = await Company("pharmaceutical", currency);
        await using (var db = Books.Open()) { (await db.FinanceCompanies.SingleAsync(item => item.Id == id)).TaxCurrencyId = Books.Cedi; await db.SaveChangesAsync(); }
        foreach (var code in Good(await Codes(c => c.List(id, Books.Maker))).Where(item => !waiting.Contains(item.Code))) Good(await Codes(c => c.Decide(id, code.Id, FinanceDecision.Approved, null, Books.Checker)));
        return id;
    }

    private protected static FinanceEventTax Tax(string code, decimal value, Guid currency, string evidence = null, bool credit = false) => new() { Code = code, Base = value, CurrencyId = currency, Evidence = evidence, Credit = credit };
    private protected FinanceEvent With(FinanceEvent fact, params FinanceEventTax[] taxes) { fact.Taxes = [.. taxes]; return fact; }

    private protected async Task<Dictionary<string, Guid>> Named(Guid id) => Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).ToDictionary(item => item.Name, item => item.Id);

    private protected async Task<Guid> Buyer(Guid id, string name = "Buyer") => await Books.Party(name + Guid.NewGuid().ToString("N")[..6], company: id);

    private protected async Task<Guid> Document(Guid id, string code, DateOnly date, decimal value, Guid currency, Guid? party, string account, string evidence = null, bool credit = false, string document = "DOC", params FinanceTaxAssessed[] assessed)
    {
        var accounts = await Named(id);
        var made = Good(await Taxes(t => t.Enter(id, new()
        {
            RequestId = Guid.NewGuid(), Code = code, Date = date, Base = value, CurrencyId = currency, PartyId = party, Document = document, AccountId = account is null ? null : accounts[account], Evidence = evidence, Credit = credit, Assessed = [.. assessed],
        }, Books.Maker)));
        return Good(await Books.Ledger(l => l.Approve(id, made, Books.Checker)));
    }

    private protected async Task<Guid> File(Guid id, string kind, DateOnly month, DateOnly? entry = null)
    {
        var made = Good(await Returns(r => r.Prepare(id, new() { RequestId = Guid.NewGuid(), Return = kind, Month = month, EntryDate = entry ?? month.AddMonths(1).AddDays(-1) }, Today, Books.Maker)));
        return Good(await Returns(r => r.Decide(id, made, FinanceDecision.Approved, null, Books.Checker)));
    }

    private protected async Task<Guid> Pay(Guid id, FinanceTaxPaymentKind kind, DateOnly date, decimal amount, Guid? filing = null)
    {
        var made = Good(await Returns(r => r.Pay(id, new() { RequestId = Guid.NewGuid(), Kind = kind, ReturnId = filing, Date = date, Amount = amount, Reference = "Receipt" }, Books.Maker)));
        var entry = Good(await Returns(r => r.PaymentList(id, Books.Maker))).Single(item => item.Id == made).Entry.Id;
        return Good(await Books.Ledger(l => l.Approve(id, entry, Books.Checker)));
    }

    private protected async Task<List<FinanceTaxLineDto>> TaxLines(Guid id, FinanceTaxLineView view = FinanceTaxLineView.All, DateOnly? asOf = null) => Good(await Reports(r => r.Lines(id, view, null, asOf ?? End, null, null, 1, 100, Books.Maker))).Data;

    /// <summary>The test that decides this area: on each day every tax account is its tax lines and what settled them, and nothing else.</summary>
    private protected async Task TaxAgrees(Guid id, params DateOnly[] days)
    {
        foreach (var day in days)
        {
            var balance = Good(await Books.Ledger(l => l.TrialBalance(id, day, Books.Maker))).Lines.ToDictionary(line => line.AccountId, line => line.Debit - line.Credit);
            var report = Good(await Reports(r => r.Report(id, null, day, Books.Maker)));
            Assert.Equal(10, report.Accounts.Count);
            foreach (var account in report.Accounts)
                Assert.True((account.Agrees, account.Ledger, account.ByHand) == (true, balance.GetValueOrDefault(account.AccountId), 0m), $"{account.Name} on {day}: {account.Ledger} is {account.TaxLines} and {account.Settled} and {account.ByHand} by hand; the ledger has {balance.GetValueOrDefault(account.AccountId)}");
            // The totals people read are the same figures, added up another way.
            decimal Of(FinanceAccountRole role) => report.Accounts.Single(item => item.Use == role).TaxLines;
            decimal Sum(bool claimable, params FinanceTaxKind[] kinds) => report.Totals.Where(item => kinds.Contains(item.Kind) && item.Claimable == claimable).Sum(item => item.LedgerAmount);
            Assert.Equal((-Sum(false, FinanceTaxKind.Sale), -Sum(false, FinanceTaxKind.WithheldFromSupplier), Sum(false, FinanceTaxKind.WithheldByCustomer), Sum(true, FinanceTaxKind.Purchase, FinanceTaxKind.Import)),
                (Of(FinanceAccountRole.TaxOnSales), Of(FinanceAccountRole.TaxWithheldFromSuppliers), Of(FinanceAccountRole.TaxWithheldByCustomers), Of(FinanceAccountRole.ClaimableTax)));
        }
    }

    protected async Task Rates_come_from_the_pack_wait_for_approval_and_change_on_their_day()
    {
        var id = await Taxed(Books.Cedi, "SALE");
        var asked = new FinanceTaxQuoteRequest { Code = "SALE", Base = 1000, CurrencyId = Books.Cedi, Date = Day(3, 1) };
        Refused(await Taxes(t => t.Quote(id, asked, Books.Maker)), "FinanceLedger.TaxCode");
        var waiting = Good(await Codes(c => c.List(id, Books.Maker))).Single(item => item.Code == "SALE");
        Assert.Equal((FinanceDecision.AwaitingApproval, "ghana-v3", new DateOnly(2026, 12, 24)), (waiting.Status, waiting.Pack, waiting.SourceDate));
        Refused(await Codes(c => c.Decide(id, waiting.Id, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        Good(await Codes(c => c.Decide(id, waiting.Id, FinanceDecision.Approved, null, Books.Checker)));
        var quote = Good(await Taxes(t => t.Quote(id, asked, Books.Maker)));
        Assert.Equal((200m, 1200m, "Preview, not checked by a tax adviser"), (quote.Tax, quote.Total, quote.Notice));
        Assert.Equal([("VAT", 150m), ("NHIL", 25m), ("GETFund levy", 25m)], quote.Parts.Select(item => (item.Name, item.Amount)));

        // The next version starts in April. March keeps its rate, whenever it is asked.
        CreateFinanceTaxCodeRequest next = new() { Code = "SALE", Name = "Sale", Kind = FinanceTaxKind.Sale, Parts = [new() { Name = "VAT", Rate = 17.5m }], Return = "VAT", FromDate = Day(4, 1), Source = "Invented law", SourceDate = Day(3, 1) };
        var made = Good(await Codes(c => c.Create(id, next, Books.Maker)));
        Refused(await Codes(c => c.Create(id, next, Books.Maker)), "FinanceLedger.TaxCodeWaiting");
        Good(await Codes(c => c.Decide(id, made, FinanceDecision.Approved, null, Books.Checker)));
        Assert.Equal((200m, 200m, 175m), (Good(await Taxes(t => t.Quote(id, asked, Books.Maker))).Tax, await On(Day(3, 31)), await On(Day(4, 1))));
        next.Code = "ODD"; next.Parts = [new() { Name = "VAT", Rate = 10, On = ["Duty"] }];
        Refused(await Codes(c => c.Create(id, next, Books.Maker)), "FinanceLedger.TaxCode");
        next.Parts = [new() { Name = "VAT", Rate = 10 }]; next.Return = "NONE";
        Refused(await Codes(c => c.Create(id, next, Books.Maker)), "FinanceLedger.TaxReturn");
        async Task<decimal> On(DateOnly date) { asked.Date = date; return Good(await Taxes(t => t.Quote(id, asked, Books.Maker))).Tax; }

        // A company in another country has none of these rates, and works by its own codes.
        var other = Good(await Books.Setup(s => s.CreateCompany(new() { LegalName = "Practice elsewhere", LedgerCurrencyId = Books.Dollar, YearStart = Day(1, 1), IndustryPack = "trading" }, Books.Maker)));
        Good(await Books.Setup(s => s.SetMembers(other, new() { UserIds = [Books.Maker, Books.Checker] }, Books.Maker)));
        Assert.Empty(Good(await Codes(c => c.List(other, Books.Maker)))); Refused(await Taxes(t => t.Quote(other, asked, Books.Maker)), "FinanceLedger.TaxCode");
        await using (var db = Books.Open()) { (await db.FinanceCompanies.SingleAsync(item => item.Id == other)).TaxCurrencyId = Books.Dollar; await db.SaveChangesAsync(); }
        next.Code = "SALE"; next.Return = null;
        var own = Good(await Codes(c => c.Create(other, next, Books.Maker))); Good(await Codes(c => c.Decide(other, own, FinanceDecision.Approved, null, Books.Checker)));
        Assert.Equal(100, Good(await Taxes(t => t.Quote(other, new() { Code = "SALE", Base = 1000, CurrencyId = Books.Dollar, Date = Day(5, 1) }, Books.Maker))).Tax);
    }

    protected async Task Every_tax_report_equals_the_ledger_on_every_day_while_rates_move()
    {
        var id = await Taxed(Books.Dollar); var buyer = await Buyer(id); var seller = await Buyer(id, "Seller");
        for (var month = 1; month <= 5; month++) for (var day = 1; day <= 25; day += 6) await Books.Rate(12m + month * 0.37m + day * 0.011m, Day(month, day), id);
        await Document(id, "SALE", Day(1, 8), 12_345.67m, Books.Cedi, buyer, "Sales", document: "S-1");
        await Document(id, "SALE", Day(1, 20), 1_000m, Books.Dollar, buyer, "Sales", document: "S-2");
        await Document(id, "SALE-EXPORT", Day(1, 21), 5_000m, Books.Dollar, buyer, "Sales", document: "S-3");
        await Document(id, "SALE-EXEMPT", Day(1, 22), 700m, Books.Dollar, buyer, "Sales", document: "S-4");
        await Document(id, "SALE", Day(1, 27), 333.33m, Books.Cedi, buyer, "Sales", credit: true, document: "S-5");
        await Document(id, "BUY", Day(1, 9), 9_999.99m, Books.Cedi, seller, "Administration", "INV-1", document: "B-1");
        await Document(id, "BUY", Day(1, 15), 2_000m, Books.Cedi, seller, "Administration", document: "B-2");
        await Document(id, "BUY-SHARED", Day(1, 16), 777.77m, Books.Dollar, seller, "Administration", "INV-3", document: "B-3");
        await Document(id, "BUY-LOST", Day(1, 17), 500m, Books.Dollar, seller, "Administration", "INV-4", document: "B-4");
        await Document(id, "IMPORT", Day(1, 18), 50_000m, Books.Cedi, null, null, "SAD-1", document: "I-1", assessed: [new() { Part = "Import duty", Amount = 2_500 }, new() { Part = "EXIM levy", Amount = 375 }]);
        await Say(Bill(id, "B-5", Day(1, 10), 120, Books.Cedi), With(Paid(id, "P-5", Day(1, 25), 113, Books.Cedi, For("B-5")), Tax("WHT-SERVICES", 93.33m, Books.Cedi)));
        await Say(Bill(id, "B-6", Day(1, 10), 100_000, Books.Cedi), With(Paid(id, "P-6", Day(1, 26), 92_500, Books.Cedi, For("B-6")), Tax("WHT-SERVICES", 100_000, Books.Cedi)));
        Assert.Null(await Why(id, "P-6"));
        var januaryVat = await File(id, "VAT", Day(1, 1), Day(2, 3)); var withheld = await File(id, "WHT", Day(1, 1));
        await Say(Bill(id, "B-7", Day(2, 5), 500)); await Document(id, "SALE", Day(2, 6), 80_000, Books.Cedi, buyer, "Sales", document: "S-7");
        await Pay(id, FinanceTaxPaymentKind.Return, Day(2, 14), 7_000, withheld); await Pay(id, FinanceTaxPaymentKind.Return, Day(2, 15), 500, withheld);
        await Pay(id, FinanceTaxPaymentKind.Import, Day(2, 16), 1_000); await Pay(id, FinanceTaxPaymentKind.Instalment, Day(3, 31), 4_000);
        // Its invoice came in February, so it is claimed then.
        var late = (await TaxLines(id, FinanceTaxLineView.MissingProof)).First(item => item.Document == "B-2");
        Good(await Reports(r => r.SetEvidence(id, late.Id, new() { Evidence = "INV-2", Date = Day(2, 20) }, Books.Maker)));
        var february = await File(id, "VAT", Day(2, 1));
        Assert.Contains(await TaxLines(id), item => item.Document == "B-2" && item.InReturn);
        // A reversal counts in its own month.
        var entry = (await TaxLines(id)).First(item => item.Document == "S-7").EntryId;
        var back = Good(await Books.Ledger(l => l.Reverse(id, entry, new() { RequestId = Guid.NewGuid(), Date = Day(3, 5), Reason = "Sent twice" }, Books.Maker))); Good(await Books.Ledger(l => l.Approve(id, back, Books.Checker)));
        var march = Good(await Returns(r => r.Preview(id, "VAT", Day(3, 1), Books.Maker)));
        Assert.Equal(-16_000, march.Charged);
        await File(id, "VAT", Day(3, 1));
        await TaxAgrees(id, [.. Enumerable.Range(0, 100).Select(day => Day(1, 1).AddDays(day)), End]);
        await Agrees(id, Day(1, 31), Day(2, 28), Day(3, 31), End);

        // The return holds the figures of the documents, in the tax currency.
        var list = Good(await Returns(r => r.List(id, Books.Maker)));
        var first = list.Single(item => item.Id == januaryVat);
        Assert.Equal(first.Charged - first.Claimed - first.Withheld, first.Due);
        Assert.Equal((0m, 0m), (list.Single(item => item.Id == withheld).Payable - 7_500, list.Single(item => item.Id == withheld).Paid - 7_500));
        // Nothing is left on the accounts a return emptied, and what is due is the returns less the payments.
        var report = Good(await Reports(r => r.Report(id, null, End, Books.Maker)));
        Assert.Equal(0, report.Accounts.Single(item => item.Use == FinanceAccountRole.TaxWithheldFromSuppliers).Ledger);
        Assert.Equal(0, report.Accounts.Single(item => item.Use == FinanceAccountRole.TaxOnSales).Ledger);
        Assert.Equal(0, report.Accounts.Single(item => item.Use == FinanceAccountRole.ClaimableTax).Ledger);
        Assert.Equal((0m, true), (report.SalesWithoutCode, list.Single(item => item.Id == february).Status == FinanceDecision.Approved));
    }

    protected async Task Shared_purchase_tax_is_claimed_by_the_share_of_taxable_sales()
    {
        var id = await Taxed(Books.Cedi); var buyer = await Buyer(id); var seller = await Buyer(id, "Seller");
        await Document(id, "BUY-SHARED", Day(1, 5), 250_000, Books.Cedi, seller, "Administration", "INV-1", document: "B-1");
        // Without sales there is no share, so the tax waits for a month that has them.
        Assert.Equal((0m, 0m), (Good(await Returns(r => r.Preview(id, "VAT", Day(1, 1), Books.Maker))).Claimed, Good(await Returns(r => r.Preview(id, "VAT", Day(1, 1), Books.Maker))).Lost));
        await Document(id, "SALE", Day(1, 20), 400_000, Books.Cedi, buyer, "Sales", document: "S-1"); await Document(id, "SALE-EXEMPT", Day(1, 21), 600_000, Books.Cedi, buyer, "Sales", document: "S-2");
        var made = Good(await Returns(r => r.Preview(id, "VAT", Day(1, 1), Books.Maker)));
        Assert.Equal((80_000m, 20_000m, 30_000m, 60_000m), (made.Charged, made.Claimed, made.Lost, made.Due));
        Assert.Equal((new DateOnly(2026, 2, 27), 400_000m, 1_000_000m), (made.DueDate, made.TaxableSales, made.AllSales));
        await File(id, "VAT", Day(1, 1));
        var balances = await Books.Balances(id, End);
        Assert.Equal((30_000m, -60_000m), (balances["Tax that cannot be claimed"], balances["Tax due to the tax office"]));
        await TaxAgrees(id, Day(1, 5), Day(1, 31), End);
    }

    protected async Task Tax_kept_back_from_a_supplier_starts_above_the_yearly_amount_and_gets_a_certificate()
    {
        var id = await Taxed(Books.Cedi);
        await Say(Bill(id, "B-1", Day(1, 5), 1_500, Books.Cedi), With(Paid(id, "P-1", Day(1, 10), 1_500, Books.Cedi, For("B-1")), Tax("WHT-SERVICES", 1_500, Books.Cedi)));
        Assert.Equal((0m, true), ((await TaxLines(id)).Single().Amount, (await TaxLines(id)).Single().Reason.Contains("Tax is kept back above 2,000.00")));
        // 120,000 with tax, on a value of 100,000: 7,500 is kept back and the bill is settled whole.
        await Say(Bill(id, "B-2", Day(2, 5), 120_000, Books.Cedi), With(Paid(id, "P-2", Day(2, 10), 112_500, Books.Cedi, For("B-2")), Tax("WHT-SERVICES", 100_000, Books.Cedi)));
        Assert.Empty(await Items(id, FinanceItemArea.Suppliers));
        var kept = (await TaxLines(id, FinanceTaxLineView.CertificatesToIssue)).Single();
        Assert.Equal(7_500, kept.Amount);
        Assert.Equal("WHT-2026-0001", Good(await Reports(r => r.IssueCertificate(id, kept.Id, new() { Date = Day(2, 11) }, Books.Maker))));
        Refused(await Reports(r => r.IssueCertificate(id, kept.Id, new() { Date = Day(2, 11) }, Books.Maker)), "FinanceLedger.TaxEvidence");
        Refused(await Reports(r => r.SetEvidence(id, (TaxLines(id)).Result.Single(item => item.Amount == 0).Id, new() { Evidence = "MINE", Date = Day(2, 11) }, Books.Maker)), "FinanceLedger.TaxEvidence");
        Assert.Empty(await TaxLines(id, FinanceTaxLineView.CertificatesToIssue));

        // A supplier with a certificate of exemption is paid whole until its last day.
        var name = kept.PartyId!.Value;
        Refused(await Reports(r => r.EditParty(id, name, new() { ExemptionReference = "EX-9" }, Books.Maker)), "FinanceLedger.TaxParty");
        Good(await Reports(r => r.EditParty(id, name, new() { TaxNumber = "C000123", ExemptionReference = "EX-9", ExemptUntil = Day(3, 31) }, Books.Maker)));
        Refused(await Reports(r => r.EditParty(id, name, new() { TaxNumber = "X" }, Books.Maker)), "FinanceLedger.Changed");
        async Task<FinanceTaxQuoteDto> Ask(DateOnly date) => Good(await Taxes(t => t.Quote(id, new() { Code = "WHT-SERVICES", Base = 1_000, CurrencyId = Books.Cedi, Date = date, PartyId = name }, Books.Maker)));
        var free = await Ask(Day(3, 31));
        Assert.Equal((0m, 1_000m, true), (free.Tax, free.Total, free.Explanation.Contains("EX-9"))); Assert.Equal((75m, 925m), ((await Ask(Day(4, 1))).Tax, (await Ask(Day(4, 1))).Total));
        // The year starts again in January.
        Assert.Equal(75, (await Ask(End)).Tax);

        // Tax kept back by a customer lowers the company's own tax only with the certificate.
        var buyer = await Buyer(id); await Document(id, "SALE", Day(2, 12), 10_000, Books.Cedi, buyer, "Sales", document: "S-1");
        var received = New(id, FinanceEventType.CustomerPaid, "R-1", Day(2, 20), "Hospital", "received", 1_130, Books.Cedi);
        await Say(With(received, Tax("OWN-WHT-VAT", 1_000, Books.Cedi)));
        Assert.Null(await Why(id, "R-1"));
        Assert.Equal((0m, 2_000m), (Good(await Returns(r => r.Preview(id, "VAT", Day(2, 1), Books.Maker))).Withheld, Good(await Returns(r => r.Preview(id, "VAT", Day(2, 1), Books.Maker))).Due));
        var awaited = (await TaxLines(id, FinanceTaxLineView.CertificatesAwaited)).Single();
        Good(await Reports(r => r.SetEvidence(id, awaited.Id, new() { Evidence = "CERT-1", Date = Day(2, 25) }, Books.Maker)));
        Assert.Equal((70m, 1_930m), (Good(await Returns(r => r.Preview(id, "VAT", Day(2, 1), Books.Maker))).Withheld, Good(await Returns(r => r.Preview(id, "VAT", Day(2, 1), Books.Maker))).Due));
        await TaxAgrees(id, Day(1, 31), Day(2, 10), Day(2, 28), End);
    }

    protected async Task An_approved_return_locks_its_month_and_the_next_one_carries_a_credit()
    {
        var id = await Taxed(Books.Cedi); var buyer = await Buyer(id); var seller = await Buyer(id, "Seller");
        await Document(id, "BUY", Day(1, 5), 10_000, Books.Cedi, seller, "Administration", "INV-1", document: "B-1"); await Document(id, "SALE", Day(1, 6), 4_000, Books.Cedi, buyer, "Sales", document: "S-1");
        PrepareFinanceTaxReturnRequest january = new() { RequestId = Guid.NewGuid(), Return = "VAT", Month = Day(1, 1), EntryDate = Day(1, 31) };
        Refused(await Returns(r => r.Prepare(id, january, Day(1, 31), Books.Maker)), "FinanceLedger.TaxPeriod");
        var made = Good(await Returns(r => r.Prepare(id, january, Today, Books.Maker)));
        Assert.Equal(made, Good(await Returns(r => r.Prepare(id, january, Today, Books.Maker))));
        Refused(await Returns(r => r.Decide(id, made, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        // Its entry is decided with the return, not by itself.
        var entry = Good(await Returns(r => r.List(id, Books.Maker))).Single().Entry.Id;
        Refused(await Books.Ledger(l => l.Approve(id, entry, Books.Checker)), "FinanceLedger.TaxEntry"); Refused(await Books.Ledger(l => l.Reject(id, entry, new() { Reason = "X" }, Books.Checker)), "FinanceLedger.TaxEntry");
        // Tax posted meanwhile makes it out of date.
        var extra = await Document(id, "SALE", Day(1, 7), 500, Books.Cedi, buyer, "Sales", document: "S-2");
        Refused(await Returns(r => r.Decide(id, made, FinanceDecision.Approved, null, Books.Checker)), "FinanceLedger.Changed");
        Good(await Returns(r => r.Decide(id, made, FinanceDecision.Rejected, new() { Reason = "Prepare it again" }, Books.Checker)));
        var waiting = Good(await Taxes(t => t.Enter(id, new() { RequestId = Guid.NewGuid(), Code = "SALE", Date = Day(1, 8), Base = 1, CurrencyId = Books.Cedi, PartyId = buyer, Document = "S-9", AccountId = Named(id).Result["Sales"] }, Books.Maker)));
        var filed = await File(id, "VAT", Day(1, 1));
        Assert.Equal((-1_100m, 0m), (Good(await Returns(r => r.List(id, Books.Maker))).Single(item => item.Id == filed).Due, Good(await Returns(r => r.List(id, Books.Maker))).Single(item => item.Id == filed).Payable));

        // Nothing with this tax goes into January any more: by hand, waiting, as a fact, or as a reversal.
        Refused(await Books.Ledger(l => l.Approve(id, waiting, Books.Checker)), "FinanceLedger.TaxFiled");
        Refused(await Taxes(t => t.Enter(id, new() { RequestId = Guid.NewGuid(), Code = "SALE", Date = Day(1, 9), Base = 1, CurrencyId = Books.Cedi, PartyId = buyer, Document = "S-3", AccountId = Named(id).Result["Sales"] }, Books.Maker)), "FinanceLedger.TaxFiled");
        await Say(With(Bill(id, "B-9", Day(1, 9), 100, Books.Cedi), Tax("BUY", 100, Books.Cedi, "INV-9"))); Assert.Contains("is approved, so no more tax", await Why(id, "B-9"));
        Refused(await Books.Ledger(l => l.Reverse(id, extra, new() { RequestId = Guid.NewGuid(), Date = Day(1, 31), Reason = "X" }, Books.Maker)), "FinanceLedger.TaxFiled");
        var settling = Good(await Returns(r => r.List(id, Books.Maker))).Single(item => item.Id == filed).Entry.Id;
        Refused(await Books.Ledger(l => l.Reverse(id, settling, new() { RequestId = Guid.NewGuid(), Date = Day(2, 1), Reason = "X" }, Books.Maker)), "FinanceLedger.TaxEntry");
        // What has no tax still can, and a new rate cannot start inside the filed month.
        await Say(Bill(id, "B-10", Day(1, 9), 100, Books.Cedi)); Assert.Null(await Why(id, "B-10"));
        var changed = Good(await Codes(c => c.Create(id, new() { Code = "SALE", Name = "Sale", Kind = FinanceTaxKind.Sale, Parts = [new() { Name = "VAT", Rate = 1 }], Return = "VAT", FromDate = Day(1, 15), Source = "Law", SourceDate = Day(1, 1) }, Books.Maker)));
        Refused(await Codes(c => c.Decide(id, changed, FinanceDecision.Approved, null, Books.Checker)), "FinanceLedger.TaxFiled");

        // Months follow each other, and February pays what is left after the credit.
        Refused(await Returns(r => r.Prepare(id, new() { RequestId = Guid.NewGuid(), Return = "VAT", Month = Day(3, 1), EntryDate = Day(3, 31) }, Today, Books.Maker)), "FinanceLedger.TaxPeriod");
        await Document(id, "SALE", Day(2, 6), 10_000, Books.Cedi, buyer, "Sales", document: "S-4"); var second = await File(id, "VAT", Day(2, 1));
        Assert.Equal((2_000m, 900m), (Good(await Returns(r => r.List(id, Books.Maker))).Single(item => item.Id == second).Due, Good(await Returns(r => r.List(id, Books.Maker))).Single(item => item.Id == second).Payable));
        Refused(await Returns(r => r.Pay(id, new() { RequestId = Guid.NewGuid(), Kind = FinanceTaxPaymentKind.Return, ReturnId = second, Date = Day(3, 1), Amount = 900.01m, Reference = "X" }, Books.Maker)), "FinanceLedger.TaxPayment");
        await Pay(id, FinanceTaxPaymentKind.Return, Day(3, 1), 900, second);
        Assert.Equal(0, (await Books.Balances(id, End)).GetValueOrDefault("Tax due to the tax office"));
        Refused(await Returns(r => r.Pay(id, new() { RequestId = Guid.NewGuid(), Kind = FinanceTaxPaymentKind.Return, ReturnId = second, Date = Day(3, 1), Amount = 1, Reference = "X" }, Books.Maker)), "FinanceLedger.TaxPayment");
        Good(await Returns(r => r.RecordFiling(id, second, new() { Reference = "GRA-1", Date = Day(3, 2) }, Books.Maker))); Refused(await Returns(r => r.RecordFiling(id, second, new() { Reference = "GRA-2", Date = Day(3, 2) }, Books.Maker)), "FinanceLedger.TaxFiling");
        // The calendar shows January as late and February as done.
        var due = Good(await Returns(r => r.Calendar(id, Day(3, 5), Books.Maker))).Where(item => item.Name == "VAT and levies").ToList();
        Assert.Equal([(true, false), (false, true), (false, false)], due.Select(item => (item.Late, item.Done)));
        await TaxAgrees(id, Day(1, 31), Day(2, 28), Day(3, 1), End);
    }

    protected async Task Tax_that_cannot_be_claimed_is_a_cost_and_a_claim_ends_after_its_time()
    {
        var id = await Taxed(Books.Cedi); var buyer = await Buyer(id); var seller = await Buyer(id, "Seller");
        // Duty is worked out on the value, and VAT on the value with the duty.
        var import = await Taxes(t => t.Quote(id, new() { Code = "IMPORT", Base = 1_000, CurrencyId = Books.Cedi, Date = Day(1, 5), Assessed = [new() { Part = "Import duty", Amount = 100 }, new() { Part = "EXIM levy", Amount = 5 }] }, Books.Maker));
        Assert.Equal([("Import duty", 100m, false), ("NHIL", 27.5m, true), ("GETFund levy", 27.5m, true), ("VAT", 165m, true), ("ECOWAS levy", 5m, false), ("African Union levy", 2m, false), ("EXIM levy", 5m, false), ("Special import levy", 20m, false)],
            Good(import).Parts.Select(item => (item.Name, item.Amount, item.Claimable)));
        Assert.Equal((220m, 132m), (import.Value.Claimable, import.Value.Cost));
        Refused(await Taxes(t => t.Quote(id, new() { Code = "IMPORT", Base = 1_000, CurrencyId = Books.Cedi, Date = Day(1, 5) }, Books.Maker)), "FinanceLedger.TaxPart");
        // Goods whose value already holds the lost tax are not charged with it again.
        var inside = With(Bill(id, "B-1", Day(1, 5), 1_200, Books.Cedi), Tax("BUY-LOST", 1_000, Books.Cedi, "INV-1")); inside.Taxes[0].CostInValue = true;
        await Say(inside, With(Bill(id, "B-2", Day(1, 5), 1_000, Books.Cedi), Tax("BUY-LOST", 1_000, Books.Cedi, "INV-2")));
        Assert.Equal((200m, -2_400m), ((await Books.Balances(id, End))["Tax that cannot be claimed"], (await Books.Balances(id, End))["Suppliers"]));

        // No invoice came within six months, so the tax becomes a cost in the return of August.
        await Document(id, "BUY", Day(1, 10), 5_000, Books.Cedi, seller, "Administration", document: "B-3");
        await Document(id, "SALE", Day(7, 6), 1_000, Books.Cedi, buyer, "Sales", document: "S-1");
        var july = Good(await Returns(r => r.Preview(id, "VAT", Day(7, 1), Books.Maker))); var june = Good(await Returns(r => r.Preview(id, "VAT", Day(6, 1), Books.Maker)));
        Assert.Equal((0m, 1, 1_000m), (june.Expired, june.WithoutInvoice, june.WithoutInvoiceAmount)); Assert.Equal((1_000m, 0, 200m), (july.Expired, july.WithoutInvoice, july.Due));
        await File(id, "VAT", Day(7, 1));
        Assert.Equal((1_200m, 0m), ((await Books.Balances(id, End))["Tax that cannot be claimed"], (await Books.Balances(id, End)).GetValueOrDefault("VAT and levies recoverable")));
        await TaxAgrees(id, Day(1, 31), Day(7, 31), End);
    }

    protected async Task Income_tax_gives_the_worked_examples_and_posts_only_what_changed()
    {
        var id = await Taxed(Books.Cedi); var accounts = await Named(id); var buyer = await Buyer(id);
        async Task Hand(DateOnly date, string debit, string credit, decimal amount) => await Books.Post(id, date,
            new CreateFinanceEntryLineRequest { AccountId = accounts[debit], Side = FinanceSide.Debit, CurrencyId = Books.Cedi, Amount = amount }, new CreateFinanceEntryLineRequest { AccountId = accounts[credit], Side = FinanceSide.Credit, CurrencyId = Books.Cedi, Amount = amount });
        await Hand(Day(1, 5), "Bank", "Owners' capital", 500_000); await Hand(Day(6, 1), "Cash on hand", "Other income", 1_000_000);
        foreach (var month in new[] { 3, 6, 9 }) await Pay(id, FinanceTaxPaymentKind.Instalment, Day(month, 28), 60_000);
        // Customers kept back 62,000, and gave a certificate for 60,000 of it.
        FinanceEvent Kept(string key, decimal tax, string proof) => With(New(id, FinanceEventType.CustomerPaid, key, Day(10, 1), "Hospital", "received", 1, Books.Cedi), new FinanceEventTax { Code = "OWN-WHT", Base = 2_000_000, CurrencyId = Books.Cedi, Evidence = proof, Assessed = [new() { Part = "Withholding tax", Amount = tax }] });
        await Say(Kept("R-1", 60_000, "CERT-1"), Kept("R-2", 2_000, null));
        FinanceIncomeTaxInput input = new()
        {
            GeneralCode = "CIT", LevyCodes = ["GSL"],
            Adjustments = [new() { Name = "Depreciation", Amount = 200_000, Reason = "Not a tax cost" }, new() { Name = "Capital allowance", Amount = -300_000, Reason = "Schedule 3" }, new() { Name = "Stock provision", Amount = 40_000, Reason = "Not allowed yet" },
                new() { Name = "Unrealised exchange loss", Amount = 30_000, Reason = "Not realised" }, new() { Name = "Gift never allowed", Amount = 10_000, Permanent = true, Reason = "A gift" }],
            Differences = [new() { Name = "Machines", BookValue = 100_000, TaxValue = 0 }, new() { Name = "Stock provision", BookValue = 0, TaxValue = 40_000 }, new() { Name = "Exchange loss", BookValue = 0, TaxValue = 30_000 }],
        };
        Task<Result<Guid>> Prepare(FinanceIncomeTaxKind kind = FinanceIncomeTaxKind.Final) => Income(i => i.Prepare(id, new() { RequestId = Guid.NewGuid(), Kind = kind, ToDate = End, Input = input }, Books.Maker));
        async Task<FinanceIncomeTaxPaperDto> Paper(Guid paper) => Good(await Income(i => i.List(id, Books.Maker))).Single(item => item.Id == paper);

        // Example O.
        var made = Good(await Prepare()); var shown = await Paper(made); var result = shown.Result;
        Assert.Equal((1_000_000m, 980_000m, 245_000m, 25_000m, 7_500m), (result.ProfitBeforeTax, result.Chargeable, result.IncomeTax, result.Levy, result.DeferredTax));
        Assert.Equal((180_000m, 60_000m, 2_000m, 5_000m), (result.PaidInAdvance, result.ProvenCertificates, result.UnprovenCertificates, result.StillToPay));
        Assert.Equal([("Profit before tax at the general rate", 250_000m), ("Gift never allowed", 2_500m), ("Income tax charge", 252_500m)], result.WhyNotGeneralRate.Select(item => (item.Name, item.Amount)));
        // An account nobody decided about stops it, and so does the person who prepared it.
        Refused(await Income(i => i.Decide(id, made, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        Assert.Equal(["4200 Other income"], shown.AccountsWithoutLabel); Refused(await Income(i => i.Decide(id, made, FinanceDecision.Approved, null, Books.Checker)), "FinanceLedger.IncomeTaxLabels");
        Good(await Income(i => i.SetLabel(id, accounts["Other income"], new() { Label = FinanceTaxLabel.Counts }, Books.Maker)));
        Good(await Income(i => i.Decide(id, made, FinanceDecision.Approved, null, Books.Checker)));
        var balances = await Books.Balances(id, End);
        Assert.Equal((277_500m, -7_500m, -30_000m, 0m, 2_000m), (balances["Income tax expense"], balances["Deferred tax"], balances["Income tax payable"], balances.GetValueOrDefault("Income tax paid in advance"), balances["Tax withheld by customers"]));
        await TaxAgrees(id, Day(9, 30), Day(12, 30), End);

        // Example P, prepared again: only the difference is posted.
        input.Shares = [new() { Code = "CIT-EXPORT", Amount = 200_000, Proof = "Approval 7" }];
        var second = Good(await Prepare()); Assert.Equal((211_000m, 270_000m), ((await Paper(second)).Result.IncomeTax, (await Paper(second)).Result.AlreadyPosted));
        Good(await Income(i => i.Decide(id, second, FinanceDecision.Approved, null, Books.Checker)));
        Assert.Equal((243_500m, 4_000m), ((await Books.Balances(id, End))["Income tax expense"], (await Books.Balances(id, End))["Income tax payable"]));
        // Something posted afterwards marks it out of date.
        Assert.False((await Paper(second)).OutOfDate); await Hand(Day(12, 1), "Cash on hand", "Other income", 1); Assert.True((await Paper(second)).OutOfDate);
        await TaxAgrees(id, End);

        input.Shares[0].Proof = null; Refused(await Prepare(), "FinanceLedger.IncomeTax"); input.Shares = [];
        input.Losses = [new() { Year = 2020, Available = 10, Used = 10 }]; Refused(await Prepare(), "FinanceLedger.IncomeTax");
        input.Losses = [new() { Year = 2021, Available = 10_000, Used = 10_000 }]; Assert.Equal(970_001, (await Paper(Good(await Prepare(FinanceIncomeTaxKind.Estimate)))).Result.Chargeable);
        Refused(await Prepare(), "FinanceLedger.IncomeTaxWaiting");
    }

    protected async Task Deferred_tax_follows_the_tax_currency_and_an_asset_needs_a_reason()
    {
        // Example Q: a machine in dollar books whose tax value is in cedi.
        var id = await Taxed(Books.Dollar); await Books.Rate(13m, End, id);
        FinanceIncomeTaxInput input = new() { GeneralCode = "CIT", Differences = [new() { Name = "Machine", BookValue = 90_000, TaxValue = 840_000, InTaxCurrency = true }] };
        Task<Result<Guid>> Prepare() => Income(i => i.Prepare(id, new() { RequestId = Guid.NewGuid(), Kind = FinanceIncomeTaxKind.Final, ToDate = End, Input = input }, Books.Maker));
        var made = Good(await Prepare());
        Assert.Equal(6_346.15m, Good(await Income(i => i.List(id, Books.Maker))).Single().Result.DeferredTax);
        Good(await Income(i => i.Decide(id, made, FinanceDecision.Approved, null, Books.Checker)));
        Assert.Equal((6_346.15m, -6_346.15m), ((await Books.Balances(id, End))["Income tax expense"], (await Books.Balances(id, End))["Deferred tax"]));
        await TaxAgrees(id, End);
        input.Differences[0].BookValue = 0; Refused(await Prepare(), "FinanceLedger.IncomeTax");
        input.DeferredAssetReason = "Orders for two years are signed"; Good(await Prepare());

        // A law for next year already sets deferred tax, while this year keeps its rate.
        var other = await Taxed(Books.Cedi); var accounts = await Named(other);
        await Books.Post(other, Day(6, 1), new CreateFinanceEntryLineRequest { AccountId = accounts["Bank"], Side = FinanceSide.Debit, CurrencyId = Books.Cedi, Amount = 1_000 }, new CreateFinanceEntryLineRequest { AccountId = accounts["Other income"], Side = FinanceSide.Credit, CurrencyId = Books.Cedi, Amount = 1_000 });
        var law = Good(await Codes(c => c.Create(other, new() { Code = "CIT", Name = "Company income tax", Kind = FinanceTaxKind.Profit, Parts = [new() { Name = "Income tax", Rate = 30 }], FromDate = new(2027, 1, 1), Source = "Invented law", SourceDate = Day(12, 1) }, Books.Maker)));
        Good(await Codes(c => c.Decide(other, law, FinanceDecision.Approved, null, Books.Checker)));
        Good(await Income(i => i.Prepare(other, new() { RequestId = Guid.NewGuid(), Kind = FinanceIncomeTaxKind.Final, ToDate = End, Input = new() { GeneralCode = "CIT", Differences = [new() { Name = "Machine", BookValue = 100 }] } }, Books.Maker)));
        var result = Good(await Income(i => i.List(other, Books.Maker))).Single().Result; Assert.Equal((250m, 30m), (result.IncomeTax, result.DeferredTax));
    }

    protected async Task A_pack_gives_an_own_account_only_a_tax_use()
    {
        var id = Good(await Books.Setup(s => s.CreateCompany(new() { LegalName = "Practice own accounts", LedgerCurrencyId = Books.Dollar, YearStart = Day(1, 1) }, Books.Maker)));
        async Task<Guid> Own(string number, string name, FinanceAccountType type) => Good(await Books.Setup(s => s.CreateAccount(id, new() { Number = number, Name = name, Type = type }, Books.Maker)));
        await Own("2300", "Our VAT", FinanceAccountType.Liability); await Own("1450", "Wrong type", FinanceAccountType.Expense); await Own("1000", "Our bank", FinanceAccountType.Asset);
        async Task Apply(string key) { var version = (await Books.Setup(s => s.Companies(Books.Maker))).Single(item => item.Id == id).Version; Good(await Books.Begin(s => s.ApplyPack(id, new() { Key = key, Version = version, PackVersion = FinancePacks.Latest(key)!.Version }, Books.Maker))); }
        var shown = Good(await Books.Begin(s => s.PackChange(id, "ghana", Books.Maker)));
        Assert.Equal([("2300", "Our VAT", (FinanceAccountRole?)FinanceAccountRole.TaxOnSales)], shown.UsesGiven.Select(item => (item.Number, item.Name, item.Role)));
        Assert.DoesNotContain(shown.Skipped, item => item.Number == "2300"); Assert.Contains(shown.Skipped, item => item.Number == "1450"); Assert.Contains("SALE", shown.TaxCodes);
        await Apply("ghana"); await Apply("trading");
        var accounts = Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).ToDictionary(item => item.Number);
        Assert.Equal((FinanceAccountRole.TaxOnSales, "Our VAT"), (accounts["2300"].Role!.Value, accounts["2300"].Name));
        Assert.Null(accounts["1450"].Role); Assert.Null(accounts["1000"].Role);
        Assert.Empty(Good(await Books.Begin(s => s.PackChange(id, "ghana", Books.Maker))).TaxCodes);
    }

    protected async Task Every_tax_write_needs_its_own_key_and_membership()
    {
        var id = await Taxed(Books.Cedi); var any = Guid.NewGuid();
        var writes = new Dictionary<string, Func<Guid, Task<Result>>>
        {
            [PermissionKeys.CanCreateFinanceTaxCode] = async who => await Codes(c => c.Create(id, new(), who)),
            [PermissionKeys.CanApproveFinanceTaxCode] = async who => await Codes(c => c.Decide(id, any, FinanceDecision.Approved, null, who)),
            [PermissionKeys.CanRejectFinanceTaxCode] = async who => await Codes(c => c.Decide(id, any, FinanceDecision.Rejected, new() { Reason = "X" }, who)),
            [PermissionKeys.CanCreateFinanceTaxDocument] = async who => await Taxes(t => t.Enter(id, new() { RequestId = any }, who)),
            [PermissionKeys.CanEditFinanceTaxEvidence] = async who => await Reports(r => r.SetEvidence(id, any, new() { Evidence = "X" }, who)),
            [PermissionKeys.CanIssueFinanceTaxCertificate] = async who => await Reports(r => r.IssueCertificate(id, any, new(), who)),
            [PermissionKeys.CanEditFinanceTaxParty] = async who => await Reports(r => r.EditParty(id, any, new(), who)),
            [PermissionKeys.CanCreateFinanceTaxReturn] = async who => await Returns(r => r.Prepare(id, new() { RequestId = any }, Today, who)),
            [PermissionKeys.CanApproveFinanceTaxReturn] = async who => await Returns(r => r.Decide(id, any, FinanceDecision.Approved, null, who)),
            [PermissionKeys.CanRejectFinanceTaxReturn] = async who => await Returns(r => r.Decide(id, any, FinanceDecision.Rejected, new() { Reason = "X" }, who)),
            [PermissionKeys.CanRecordFinanceTaxFiling] = async who => await Returns(r => r.RecordFiling(id, any, new() { Reference = "X" }, who)),
            [PermissionKeys.CanCreateFinanceTaxPayment] = async who => await Returns(r => r.Pay(id, new() { RequestId = any }, who)),
            [PermissionKeys.CanCreateFinanceIncomeTax] = async who => await Income(i => i.Prepare(id, new() { RequestId = any }, who)),
            [PermissionKeys.CanApproveFinanceIncomeTax] = async who => await Income(i => i.Decide(id, any, FinanceDecision.Approved, null, who)),
            [PermissionKeys.CanRejectFinanceIncomeTax] = async who => await Income(i => i.Decide(id, any, FinanceDecision.Rejected, new() { Reason = "X" }, who)),
            [PermissionKeys.CanEditFinanceTaxAccountLabels] = async who => await Income(i => i.SetLabel(id, any, new(), who)),
        };
        Assert.Equal(Keys.Where(key => !key.StartsWith("CanView") && (key.Contains("FinanceTax") || key.Contains("FinanceIncomeTax"))).Order(), writes.Keys.Order());
        var stranger = await Books.Person(Keys);
        foreach (var (key, write) in writes)
        {
            var with = await Books.Person(key); var without = await Books.Person(Keys.Where(other => other != key).ToArray());
            Good(await Books.Setup(s => s.SetMembers(id, new() { UserIds = [Books.Maker, Books.Checker, with, without] }, Books.Maker)));
            string Code(Result result) => result.IsSuccess ? "done" : result.Errors[0].Code;
            Assert.Equal((key, "FinanceLedger.Permission"), (key, Code(await write(without)))); Assert.Equal((key, "FinanceLedger.Company"), (key, Code(await write(stranger))));
            // With the key alone it gets as far as the request itself.
            Assert.DoesNotContain(Code(await write(with)), new[] { "FinanceLedger.Permission", "FinanceLedger.Company" });
        }
        Refused(await Codes(c => c.List(id, stranger)), "FinanceLedger.Company"); Refused(await Reports(r => r.Report(id, null, End, stranger)), "FinanceLedger.Company"); Refused(await Returns(r => r.List(id, stranger)), "FinanceLedger.Company");
        Refused(await Returns(r => r.Calendar(id, End, stranger)), "FinanceLedger.Company"); Refused(await Income(i => i.List(id, stranger)), "FinanceLedger.Company"); Refused(await Taxes(t => t.Quote(id, new(), stranger)), "FinanceLedger.Company");
    }
}

public class FinanceTaxTests : FinanceTaxRules, IAsyncLifetime
{
    public async Task InitializeAsync()
    {
        Books = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options); await Books.Start();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact] public Task Code_versions() => Rates_come_from_the_pack_wait_for_approval_and_change_on_their_day();
    [Fact] public Task Reports_agree() => Every_tax_report_equals_the_ledger_on_every_day_while_rates_move();
    [Fact] public Task Shared() => Shared_purchase_tax_is_claimed_by_the_share_of_taxable_sales();
    [Fact] public Task Withholding() => Tax_kept_back_from_a_supplier_starts_above_the_yearly_amount_and_gets_a_certificate();
    [Fact] public Task Filed_month() => An_approved_return_locks_its_month_and_the_next_one_carries_a_credit();
    [Fact] public Task Lost_tax() => Tax_that_cannot_be_claimed_is_a_cost_and_a_claim_ends_after_its_time();
    [Fact] public Task Income_tax() => Income_tax_gives_the_worked_examples_and_posts_only_what_changed();
    [Fact] public Task Deferred_tax() => Deferred_tax_follows_the_tax_currency_and_an_asset_needs_a_reason();
    [Fact] public Task Own_accounts() => A_pack_gives_an_own_account_only_a_tax_use();
    [Fact] public Task Permissions() => Every_tax_write_needs_its_own_key_and_membership();
}

public class FinanceTaxPostgresTests(FinanceLedgerDatabase database) : FinanceTaxRules, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }

    [FinanceLedgerPostgresFact] public Task Code_versions() => Run(Rates_come_from_the_pack_wait_for_approval_and_change_on_their_day);
    [FinanceLedgerPostgresFact] public Task Reports_agree() => Run(Every_tax_report_equals_the_ledger_on_every_day_while_rates_move);
    [FinanceLedgerPostgresFact] public Task Shared() => Run(Shared_purchase_tax_is_claimed_by_the_share_of_taxable_sales);
    [FinanceLedgerPostgresFact] public Task Withholding() => Run(Tax_kept_back_from_a_supplier_starts_above_the_yearly_amount_and_gets_a_certificate);
    [FinanceLedgerPostgresFact] public Task Filed_month() => Run(An_approved_return_locks_its_month_and_the_next_one_carries_a_credit);
    [FinanceLedgerPostgresFact] public Task Lost_tax() => Run(Tax_that_cannot_be_claimed_is_a_cost_and_a_claim_ends_after_its_time);
    [FinanceLedgerPostgresFact] public Task Income_tax() => Run(Income_tax_gives_the_worked_examples_and_posts_only_what_changed);
    [FinanceLedgerPostgresFact] public Task Deferred_tax() => Run(Deferred_tax_follows_the_tax_currency_and_an_asset_needs_a_reason);
    [FinanceLedgerPostgresFact] public Task Own_accounts() => Run(A_pack_gives_an_own_account_only_a_tax_use);
    [FinanceLedgerPostgresFact] public Task Permissions() => Run(Every_tax_write_needs_its_own_key_and_membership);

    [FinanceLedgerPostgresFact]
    public Task Direct_sql_cannot_change_tax_or_a_filed_month() => Run(async () =>
    {
        async Task Stopped(string sql)
        {
            await using var db = database.Open(); await using var transaction = await db.Database.BeginTransactionAsync();
            var error = await Assert.ThrowsAsync<PostgresException>(async () => { await db.Database.ExecuteSqlRawAsync(sql.Replace("{", "{{").Replace("}", "}}")); await transaction.CommitAsync(); });
            Assert.True(error.SqlState == "FL001", $"{error.SqlState} {error.MessageText}: {sql}");
        }
        var id = await Taxed(Books.Cedi, "SALE-EXEMPT"); var buyer = await Buyer(id);
        await Document(id, "SALE", Day(1, 6), 4_000, Books.Cedi, buyer, "Sales", document: "S-1");
        var late = Good(await Taxes(t => t.Enter(id, new() { RequestId = Guid.NewGuid(), Code = "SALE", Date = Day(1, 8), Base = 100, CurrencyId = Books.Cedi, PartyId = buyer, Document = "S-2", AccountId = Named(id).Result["Sales"] }, Books.Maker)));
        await Stopped($"""UPDATE "FinanceTaxCodes" SET "Status" = 1, "DecidedById" = "CreatedById" WHERE "CompanyId" = '{id}' AND "Code" = 'SALE-EXEMPT'""");
        await Stopped($"""UPDATE "FinanceTaxCodes" SET "Parts" = '[]' WHERE "CompanyId" = '{id}' AND "Code" = 'SALE'""");
        await Stopped($"""UPDATE "FinanceTaxLines" SET "TaxAmount" = 1 WHERE "CompanyId" = '{id}'""");
        await Stopped($"""INSERT INTO "FinanceTaxLines" SELECT (line).* FROM (SELECT jsonb_populate_record(line, jsonb_build_object('Id', gen_random_uuid(), 'EntryLineId', NULL)) AS line FROM "FinanceTaxLines" line JOIN "FinanceEntries" entry ON entry."Id" = line."EntryId" WHERE line."CompanyId" = '{id}' AND entry."Status" = 1 LIMIT 1) made""");
        var filed = await File(id, "VAT", Day(1, 1));
        await Stopped($"""UPDATE "FinanceEntries" SET "Status" = 1, "Number" = 99, "DecidedAt" = now(), "DecidedById" = '{Books.Checker}' WHERE "Id" = '{late}'""");
        await Stopped($"""UPDATE "FinanceTaxReturns" SET "Due" = 1 WHERE "Id" = '{filed}'"""); await Stopped($"""UPDATE "FinanceTaxReturns" SET "Status" = 2 WHERE "Id" = '{filed}'""");
        await Stopped($"""UPDATE "FinanceTaxReturnLines" SET "ReturnId" = "ReturnId" WHERE "CompanyId" = '{id}'""");
        Good(await Returns(r => r.RecordFiling(id, filed, new() { Reference = "GRA-1", Date = Day(2, 2) }, Books.Maker)));
        await Stopped($"""UPDATE "FinanceTaxReturns" SET "FiledReference" = 'x' WHERE "Id" = '{filed}'""");
        await Pay(id, FinanceTaxPaymentKind.Return, Day(2, 2), 100, filed); await Stopped($"""UPDATE "FinanceTaxPayments" SET "Amount" = 1 WHERE "CompanyId" = '{id}'""");
        foreach (var table in new[] { "FinanceTaxCodes", "FinanceTaxLines", "FinanceTaxReturns", "FinanceTaxReturnLines", "FinanceTaxPayments" }) await Stopped($"""DELETE FROM "{table}" WHERE "CompanyId" = '{id}'""");
        foreach (var table in new[] { "FinanceTaxLines", "FinanceTaxReturns", "FinanceTaxReturnLines", "FinanceTaxPayments", "FinanceIncomeTaxPapers", "FinanceTaxCodes" }) await Stopped($"""TRUNCATE "{table}" CASCADE""");

        // A practice company can start again. Its codes and their approval stay.
        Good(await Books.Ledger(l => l.Reject(id, late, new() { Reason = "Too late" }, Books.Checker)));
        await using (var db = Books.Open())
        {
            Good(await Practice(p => p.Reset(id, Books.Maker)));
            Assert.Equal((0, 0, 0, 27), (await db.FinanceTaxLines.CountAsync(item => item.CompanyId == id), await db.FinanceTaxReturns.CountAsync(item => item.CompanyId == id), await db.FinanceTaxPayments.CountAsync(item => item.CompanyId == id), await db.FinanceTaxCodes.CountAsync(item => item.CompanyId == id)));
        }
        await Document(id, "SALE", Day(1, 6), 1, Books.Cedi, buyer, "Sales", document: "S-1");
    });
}
