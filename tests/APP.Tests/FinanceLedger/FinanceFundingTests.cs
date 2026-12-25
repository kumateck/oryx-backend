using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.PurchaseOrders;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;

namespace APP.Tests.FinanceLedger;

public class FinanceLoanMathTests
{
    private static DateOnly Day(int month, int day, int year = 2026) => new(year, month, day);

    [Fact]
    public void Interest_counts_the_day_of_drawing_and_not_the_day_of_repayment()
    {
        (DateOnly, decimal)[] rate = [(Day(1, 1), 9m)];
        // Example B of the research paper: 48,000 at 9% for 90 days of a 360-day year is 1,080, and 360 after 30 days.
        Assert.Equal((360m, 1_080m), (FinanceLoanMath.Interest([(Day(1, 1), 48_000)], rate, FinanceDayBasis.Days360, Day(1, 30)), FinanceLoanMath.Interest([(Day(1, 1), 48_000)], rate, FinanceDayBasis.Days360, Day(3, 31))));
        Assert.Equal(1_080m, FinanceLoanMath.Interest([(Day(1, 1), 48_000), (Day(4, 1), -48_000)], rate, FinanceDayBasis.Days360, Day(12, 31)));
        Assert.Equal(0m, FinanceLoanMath.Interest([(Day(1, 5), 100)], rate, FinanceDayBasis.Days360, Day(1, 4)));
        // A new rate counts from its first day; each year of 365 or 366 days for itself.
        Assert.Equal(100m, FinanceLoanMath.Interest([(Day(1, 1), 36_500)], [(Day(1, 1), 5), (Day(1, 11), 10)], FinanceDayBasis.Days365, Day(1, 15)));
        Assert.Equal(20m, FinanceLoanMath.Interest([(Day(12, 31, 2027), 36_500)], [(Day(1, 1), 10)], FinanceDayBasis.Days365, Day(1, 1, 2028)));
        Assert.Equal(73.1m, FinanceLoanMath.Interest([(Day(12, 31, 2027), 36_500 * 366)], [(Day(1, 1), 1m / 10m)], FinanceDayBasis.ActualYear, Day(1, 1, 2028)));
    }

    [Fact]
    public void A_plan_adds_up_to_the_amount_and_keeps_the_day_of_the_month()
    {
        Assert.Equal([Day(1, 31), Day(2, 28), Day(3, 31), Day(4, 15)], FinanceLoanMath.DueDays(Day(1, 1), Day(1, 31), 1, Day(4, 15)));
        List<DateOnly> days = [Day(1, 1), Day(2, 1), Day(3, 1)];
        Assert.Equal([33.33m, 33.33m, 33.34m], FinanceLoanMath.Instalments(FinanceRepaymentPlan.EqualPrincipal, 100, days, 9, 1).Select(item => item.Principal));
        Assert.Equal([100m], FinanceLoanMath.Instalments(FinanceRepaymentPlan.AtEnd, 100, days, 9, 1).Select(item => item.Principal));
        // 10,000 at 1% a month in three equal payments of 3,400.22.
        var plan = FinanceLoanMath.Instalments(FinanceRepaymentPlan.EqualPayments, 10_000, days, 12, 1);
        Assert.Equal([3_300.22m, 3_333.22m, 3_366.56m], plan.Select(item => item.Principal));
        // On time pays the oldest; early takes the last away.
        Assert.Equal([Day(2, 1), Day(3, 1)], FinanceLoanMath.Open(plan, 10_000, 3_300.22m, 0).Select(item => item.DueOn));
        Assert.Equal([Day(1, 1), Day(2, 1)], FinanceLoanMath.Open(plan, 10_000, 0, 3_366.56m).Select(item => item.DueOn));
    }

    [Fact]
    public void Fees_are_spread_to_the_last_day_without_a_rest()
    {
        decimal left = 100, seen = 0;
        for (var day = Day(1, 10); day < Day(2, 1); day = day.AddDays(7))
        {
            var share = FinanceLoanMath.FeeShare(left, day.AddDays(-1), day.AddDays(6), Day(2, 1)); (left, seen) = (left - share, seen + share);
        }
        Assert.Equal((0m, 100m), (left, seen));
    }
}

public abstract class FinanceFundingStory : FinanceCloseRules
{
    private const FinanceFundingGroup Loans = FinanceFundingGroup.Loans, Credits = FinanceFundingGroup.Credits, Guarantees = FinanceFundingGroup.Guarantees;
    private Guid id, bank, supplier;
    private int advice;

    private Task<T> Fund<T>(Func<FinanceFundings, Task<T>> work) => With(work, FinanceFundingChecks.Add);
    private Task<T> Facility<T>(Func<FinanceFacilities, Task<T>> work) => With(work, FinanceFundingChecks.Add);
    private Task<T> Book<T>(Func<FinanceFundingBooks, Task<T>> work) => With(work, FinanceFundingChecks.Add);
    private Task<T> View<T>(Func<FinanceFundingViews, Task<T>> work) => With(work, FinanceFundingChecks.Add);
    private Task<T> Promise<T>(Func<FinanceCovenants, Task<T>> work) => With(work, FinanceFundingChecks.Add);
    private Task<T> Setting<T>(Func<FinanceFundingSettingsService, Task<T>> work) => With(work, FinanceFundingChecks.Add);
    private Task<FinanceCloseMonthDto> Checks(Guid period) => With(async (FinanceClosing c) => Good(await c.Month(id, period, Later, Books.Maker)), FinanceFundingChecks.Add);

    private async Task Begin(decimal money = 1_000_000)
    {
        id = await Company("pharmaceutical", Books.Dollar); bank = await Books.Party("Example Bank", company: id); supplier = await Books.Party("Example Supplier", company: id);
        await Entry(id, Day(1, 1), "Bank", "Owners' capital", money);
    }

    private T Say<T>(T form, DateOnly date) where T : FinanceBankStepRequest { (form.RequestId, form.Date, form.Reference) = (Guid.NewGuid(), date, form.Reference ?? $"ADV-{++advice}"); return form; }

    private CreateFinanceFundingRequest Ask(FinanceFundingKind kind, string number, decimal amount, DateOnly start, DateOnly end, Action<CreateFinanceFundingRequest> more = null)
    {
        var form = new CreateFinanceFundingRequest { RequestId = Guid.NewGuid(), Kind = kind, Number = number, Purpose = "Materials", BankId = bank, CurrencyId = Books.Dollar, StartDate = start, Terms = new() { Amount = amount, EndDate = end } };
        if (kind is FinanceFundingKind.LetterOfCredit or FinanceFundingKind.ImportCollection or FinanceFundingKind.Guarantee) form.BeneficiaryId = supplier;
        if (kind == FinanceFundingKind.Guarantee) form.Guarantee = FinanceGuaranteeType.Performance;
        more?.Invoke(form); return form;
    }

    private static FinanceFundingGroup Of(FinanceFundingKind kind) => kind switch { FinanceFundingKind.Loan or FinanceFundingKind.TradeLoan => Loans, FinanceFundingKind.Guarantee => Guarantees, _ => Credits };

    private async Task<Guid> Agreed(CreateFinanceFundingRequest form)
    {
        var made = Good(await Fund(f => f.Create(id, Of(form.Kind), form, Books.Maker)));
        Refused(await Fund(f => f.Decide(id, Of(form.Kind), made, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        return Good(await Fund(f => f.Decide(id, Of(form.Kind), made, FinanceDecision.Approved, null, Books.Checker)));
    }

    private Task<Guid> Loan(string number, decimal amount, decimal rate, DateOnly start, DateOnly end, Action<CreateFinanceFundingRequest> more = null) =>
        Agreed(Ask(FinanceFundingKind.Loan, number, amount, start, end, form => { form.Terms.Rate = rate; more?.Invoke(form); }));

    private async Task<Guid> Issued(CreateFinanceFundingRequest form, DateOnly on)
    {
        var made = await Agreed(form); var group = Of(form.Kind);
        Good(await Fund(f => f.Advance(id, group, made, FinanceFundingStatus.Applied, new() { Date = on }, Books.Maker)));
        return Good(await Fund(f => f.Advance(id, group, made, FinanceFundingStatus.Issued, new() { Date = on, Reference = "BANK-" + form.Number }, Books.Maker)));
    }

    /// <summary>One person enters what the bank took, another approves it.</summary>
    private async Task<Guid> Paid(Task<Result<Guid>> asked)
    {
        var payment = Good(await asked);
        Refused(await Book(b => b.Decide(id, payment, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        return Good(await Book(b => b.Decide(id, payment, FinanceDecision.Approved, null, Books.Checker)));
    }

    private async Task Draw(Guid loan, DateOnly date, decimal amount, Action<DrawFinanceLoanRequest> more = null)
    {
        var form = Say(new DrawFinanceLoanRequest { Amount = amount }, date); more?.Invoke(form); Good(await Book(b => b.Draw(id, loan, form, Books.Maker)));
    }

    private Task Repay(Guid loan, DateOnly date, decimal principal, decimal interest, Action<RepayFinanceLoanRequest> more = null)
    {
        var form = Say(new RepayFinanceLoanRequest { Principal = principal, Interest = interest }, date); more?.Invoke(form); return Paid(Book(b => b.AskRepayment(id, loan, form, Books.Maker)));
    }

    private async Task<Guid> Papers(Guid credit, string reference, decimal amount, DateOnly on, params string[] differences) =>
        Good(await Fund(f => f.ReceiveDocuments(id, credit, new() { RequestId = Guid.NewGuid(), Reference = reference, Amount = amount, ReceivedOn = on, Differences = [.. differences] }, Books.Maker)));

    private Task<Result<Guid>> Accept(Guid credit, Guid papers, DateOnly on, DateOnly due, bool differences = false, string reason = null, Guid? who = null) =>
        Book(b => b.AcceptDocuments(id, credit, papers, new() { Date = on, DueOn = due, Reason = reason }, differences, who ?? Books.Checker));

    private Task<FinanceFundingDto> Read(FinanceFundingGroup group, Guid funding, DateOnly? today = null) => View(async v => Good(await v.Read(id, group, funding, today ?? End, Books.Maker)));
    private async Task<Dictionary<string, decimal>> Balances(DateOnly? on = null) => await Books.Balances(id, on ?? End);

    /// <summary>Goods that arrived and were billed. The daily facts do this; here it is one entry.</summary>
    private async Task Billed(DateOnly date, decimal amount, string owed = "Suppliers", Guid? to = null)
    {
        var accounts = await AccountsOf(id);
        CreateFinanceEntryLineRequest Line(string name, FinanceSide side, Guid? party = null) => new() { AccountId = accounts[name], Side = side, Amount = amount, CurrencyId = Books.Dollar, PartyId = party };
        var entry = Good(await Books.Ledger(l => l.Create(id, Request(date, Line("Stock in quarantine", FinanceSide.Debit), Line(owed, FinanceSide.Credit, to ?? supplier)), Books.Maker)));
        Good(await Books.Ledger(l => l.Approve(id, entry, Books.Checker)));
    }

    private async Task<Guid> LastEntry() { await using var db = Books.Open(); return await db.FinanceEntries.Where(item => item.CompanyId == id && item.Number != null).OrderByDescending(item => item.Number).Select(item => item.Id).FirstAsync(); }
    private async Task<Result<Guid>> Undo(Guid entry, DateOnly date) => await Books.Ledger(l => l.Reverse(id, entry, new() { RequestId = Guid.NewGuid(), Date = date, Reason = "Wrong" }, Books.Maker));
    private async Task Undone(Guid entry, DateOnly date) => Good(await Books.Ledger(async l => await l.Approve(id, Good(await Undo(entry, date)), Books.Checker)));

    /// <summary>The test that decides this area: on every day each loan, credit and guarantee adds up to its accounts.</summary>
    private async Task AgreesDaily(DateOnly from, DateOnly to)
    {
        await using var db = Books.Open();
        var accounts = await db.FinanceAccounts.Where(item => item.CompanyId == id && item.Funding != null).ToDictionaryAsync(item => item.Id, item => item.Funding!.Value);
        Assert.Equal(7, accounts.Count);
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var proof = await View(async v => Good(await v.Proof(id, day, Books.Maker)));
            Assert.True(proof.Agrees, $"{day}");
            var lines = Good(await Books.Ledger(l => l.TrialBalance(id, day, Books.Maker))).Lines.Where(line => accounts.ContainsKey(line.AccountId)).GroupBy(line => accounts[line.AccountId]).ToDictionary(group => group.Key, group => group.Sum(line => line.Debit - line.Credit));
            foreach (var row in proof.Rows) Assert.Equal((day, row.Role, lines.GetValueOrDefault(row.Role), 0m), (day, row.Role, row.Register, row.ByHand));
        }
        // No day of interest stands in the books twice.
        foreach (var loan in await db.FinanceFundings.Include(item => item.Steps).Where(item => item.CompanyId == id).ToListAsync())
        {
            var undone = loan.Steps.Select(item => item.UndoesStepId).ToHashSet();
            var days = loan.Steps.Where(item => item.InterestFrom is not null && !undone.Contains(item.Id)).SelectMany(item => Enumerable.Range(item.InterestFrom!.Value.DayNumber, item.InterestTo!.Value.DayNumber - item.InterestFrom.Value.DayNumber + 1)).ToList();
            Assert.Equal(days.Count, days.Distinct().Count());
        }
    }

    /// <summary>Example A of the research paper (TF1), then the papers that pay it.</summary>
    protected async Task A_letter_of_credit_paid_at_sight_gives_the_balances_of_the_example()
    {
        await Begin(100_000);
        var credit = await Issued(Ask(FinanceFundingKind.LetterOfCredit, "LC-1", 50_000, Day(1, 2), Day(6, 30), form => { form.MarginPercent = 20; form.Terms.LatestShipmentOn = Day(5, 31); }), Day(1, 3));
        await Paid(Book(b => b.AskMargin(id, credit, Say(new FinanceMarginRequest { Amount = 10_000 }, Day(1, 3)), Books.Maker)));
        await Paid(Book(b => b.AskFee(id, credit, null, Say(new FinanceBankFeeRequest { Amount = 500, Use = FinanceFeeUse.ImportCost }, Day(1, 3)), Books.Maker)));
        var balances = await Balances();
        Assert.Equal((10_000m, 500m, 89_500m), (balances["Deposits held by banks"], balances["Other creditors"], balances["Bank"]));

        // The goods arrive and are billed by the daily facts, as they always are; the charge joins them from the import.
        await Billed(Day(2, 1), 48_000);
        await Billed(Day(2, 1), 500, "Other creditors", bank);

        // TF2: more than the credit allows.
        Refused(await Fund(f => f.ReceiveDocuments(id, credit, new() { RequestId = Guid.NewGuid(), Reference = "X", Amount = 50_000.01m, ReceivedOn = Day(2, 2) }, Books.Maker)), "FinanceLedger.Drawing");
        var papers = await Papers(credit, "DOC-1", 48_000, Day(2, 2), "Weight list missing");
        // TF12: papers that differ need the person who may accept that, and never the one who entered them.
        Refused(await Accept(credit, papers, Day(2, 4), Day(2, 5)), "FinanceLedger.Differences");
        Refused(await Accept(credit, papers, Day(2, 4), Day(2, 5), true), "FinanceLedger.Reason");
        Refused(await Accept(credit, papers, Day(2, 4), Day(2, 5), true, "Agreed", Books.Maker), "FinanceLedger.OwnWork");
        var without = await Books.Person(Keys.Where(key => key != PermissionKeys.CanAcceptFinanceTradeDocumentDifferences).ToArray());
        Good(await Books.Setup(s => s.SetMembers(id, new() { UserIds = [Books.Maker, Books.Checker, without] }, Books.Maker)));
        Refused(await Accept(credit, papers, Day(2, 4), Day(2, 5), true, "Agreed", without), "FinanceLedger.Permission");
        Assert.Equal(FinanceDocumentsStatus.Waiting, (await Read(Credits, credit)).Documents.Single().Status);
        Refused(await Book(b => b.AskPapers(id, credit, papers, Say(new PayFinanceDocumentsRequest(), Day(2, 5)), Books.Maker)), "FinanceLedger.DocumentsStatus");
        Good(await Accept(credit, papers, Day(2, 4), Day(2, 5), true, "The list came by courier"));

        Refused(await Book(b => b.AskPapers(id, credit, papers, Say(new PayFinanceDocumentsRequest { FromMargin = 10_001 }, Day(2, 5)), Books.Maker)), "FinanceLedger.Margin");
        var form = Say(new PayFinanceDocumentsRequest { FromMargin = 10_000 }, Day(2, 5));
        await Paid(Book(b => b.AskPapers(id, credit, papers, form, Books.Maker)));
        // TF7: the same form is one payment, and the same papers are never paid again.
        Good(await Book(b => b.AskPapers(id, credit, papers, form, Books.Maker)));
        Refused(await Book(b => b.AskPapers(id, credit, papers, Say(new PayFinanceDocumentsRequest(), Day(2, 6)), Books.Maker)), "FinanceLedger.DocumentsStatus");
        Assert.Equal(new Dictionary<string, decimal> { ["Bank"] = 51_500, ["Stock in quarantine"] = 48_500, ["Owners' capital"] = -100_000 }.OrderBy(item => item.Key), (await Balances()).OrderBy(item => item.Key));
        await AgreesDaily(Day(1, 1), Day(2, 10));

        Good(await Fund(f => f.Close(id, Credits, credit, new() { Date = Day(2, 10), Evidence = "Letter 7" }, Books.Maker)));
        // Undoing the payment opens the credit again and gives the deposit back to it.
        await Undone(await LastEntry(), Day(2, 11));
        var open = await Read(Credits, credit);
        Assert.Equal((FinanceFundingStatus.Issued, FinanceDocumentsStatus.Accepted, 10_000m), (open.Status, open.Documents.Single().Status, open.Balances.Single().Amount));
        await Paid(Book(b => b.AskPapers(id, credit, papers, Say(new PayFinanceDocumentsRequest { FromMargin = 10_000 }, Day(2, 12)), Books.Maker)));
        Assert.Equal(51_500m, (await Balances())["Bank"]);
        await AgreesDaily(Day(2, 9), Day(2, 13));
    }

    /// <summary>Example B of the research paper: the bank pays, and the company repays after 90 days (TF9).</summary>
    protected async Task A_trade_loan_that_pays_the_papers_gives_the_interest_of_the_example()
    {
        await Begin(100_000);
        var facility = await Limit("Import line", 60_000, Day(1, 1), Day(12, 31));
        var credit = await Issued(Ask(FinanceFundingKind.LetterOfCredit, "LC-1", 50_000, Day(1, 1), Day(6, 30), form => { form.FacilityId = facility; form.MarginPercent = 20; form.DeferredDays = 30; }), Day(1, 1));
        await Paid(Book(b => b.AskMargin(id, credit, Say(new FinanceMarginRequest { Amount = 10_000 }, Day(1, 1)), Books.Maker)));
        var loan = await Agreed(Ask(FinanceFundingKind.TradeLoan, "TL-1", 48_000, Day(1, 1), Day(4, 2), form => { form.FacilityId = facility; form.PaysId = credit; form.Terms.Rate = 9; form.DayBasis = FinanceDayBasis.Days360; }));
        await Billed(Day(1, 1), 48_000);
        var papers = await Papers(credit, "DOC-1", 48_000, Day(1, 1));
        Good(await Accept(credit, papers, Day(1, 1), Day(1, 31)));
        var balances = await Balances();
        Assert.Equal(-48_000m, balances["Accepted import bills"]); Assert.DoesNotContain("Suppliers", balances.Keys);
        Refused(await Fund(f => f.RefuseDocuments(id, credit, papers, new() { Date = Day(1, 2), Reason = "Too late" }, Books.Checker)), "FinanceLedger.Decided");
        // Only the papers may draw this loan.
        Refused(await Book(b => b.Draw(id, loan, Say(new DrawFinanceLoanRequest { Amount = 1 }, Day(1, 2)), Books.Maker)), "FinanceLedger.LoanPays");
        await Paid(Book(b => b.AskPapers(id, credit, papers, Say(new PayFinanceDocumentsRequest { LoanId = loan, FromLoan = 48_000 }, Day(1, 1)), Books.Maker)));
        balances = await Balances();
        Assert.Equal((-48_000m, 90_000m), (balances["Import finance"], balances["Bank"]));

        Good(await Book(b => b.Accrue(id, loan, new() { Through = Day(1, 30) }, Books.Maker)));
        Assert.Equal((360m, -360m), ((await Balances(Day(1, 30)))["Interest and costs of loans"], (await Balances(Day(1, 30)))["Interest owed to banks"]));
        var position = await View(async v => Good(await v.Position(id, loan, Day(4, 1), Books.Maker)));
        Assert.Equal((48_000m, 1_080m), (position.Principal, position.Interest));
        await Repay(loan, Day(4, 1), 48_000, 1_080, form => form.Closes = true);
        Good(await Book(b => b.ReturnMargin(id, credit, Say(new FinanceMarginRequest { Amount = 10_000 }, Day(4, 1)), Books.Maker)));
        Assert.Equal(new Dictionary<string, decimal> { ["Bank"] = 50_920, ["Stock in quarantine"] = 48_000, ["Interest and costs of loans"] = 1_080, ["Owners' capital"] = -100_000 }.OrderBy(item => item.Key), (await Balances()).OrderBy(item => item.Key));
        Assert.Equal(FinanceFundingStatus.Closed, (await Read(Loans, loan)).Status);
        await AgreesDaily(Day(1, 1), Day(4, 3));
    }

    private async Task<Guid> Limit(string name, decimal limit, DateOnly from, DateOnly until, Guid? currency = null)
    {
        var made = Good(await Facility(f => f.Create(id, new() { RequestId = Guid.NewGuid(), Name = name, BankId = bank, CurrencyId = currency ?? Books.Dollar, Limit = limit, FromDate = from, ExpiresOn = until }, Books.Maker)));
        var version = (await Line(made, from)).Limits.Single().Id;
        Refused(await Facility(f => f.Decide(id, version, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        Good(await Facility(f => f.Decide(id, version, FinanceDecision.Approved, null, Books.Checker)));
        return made;
    }

    private async Task<FinanceFacilityDto> Line(Guid facility, DateOnly day) => Good(await Facility(f => f.List(id, day, Books.Maker))).Single(item => item.Id == facility);

    /// <summary>The company switches the second person off for these documents. That change itself needs two people.</summary>
    private async Task Alone(Guid company, params string[] keys)
    {
        foreach (var key in keys)
        {
            await using var db = Books.Open(); var settings = new FinanceSettings(db, [new FinanceFundingSecondPerson()]);
            var change = Good(await settings.Ask(company, new() { Key = key, Value = "off", Reason = "Small team" }, Books.Maker));
            Good(await settings.Decide(company, change, FinanceDecision.Approved, new() { Reason = "Agreed" }, Books.Checker));
        }
    }

    protected async Task A_company_may_let_one_person_decide_loans_but_never_what_a_bank_took()
    {
        await Begin(100_000);
        var before = Good(await Fund(f => f.Create(id, Loans, Ask(FinanceFundingKind.Loan, "L-0", 1_000, Day(1, 1), new(2028, 1, 1), form => form.Terms.Rate = 12), Books.Maker)));
        await Alone(id, [.. new FinanceFundingSecondPerson().All().Select(item => item.Key)]);
        // It keeps the rule it was made under.
        Refused(await Fund(f => f.Decide(id, Loans, before, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        async Task<Guid> Own(CreateFinanceFundingRequest form)
        {
            var made = Good(await Fund(f => f.Create(id, Of(form.Kind), form, Books.Maker)));
            Assert.True((await Read(Of(form.Kind), made)).OwnMayApprove);
            return Good(await Fund(f => f.Decide(id, Of(form.Kind), made, FinanceDecision.Approved, null, Books.Maker)));
        }
        var loan = await Own(Ask(FinanceFundingKind.Loan, "L-1", 120_000, Day(1, 1), new(2028, 1, 1), form => form.Terms.Rate = 12));
        await Own(Ask(FinanceFundingKind.Guarantee, "G-1", 5_000, Day(1, 1), Day(6, 30)));
        var line = Good(await Facility(f => f.Create(id, new() { RequestId = Guid.NewGuid(), Name = "Line", BankId = bank, CurrencyId = Books.Dollar, Limit = 50_000, FromDate = Day(1, 1), ExpiresOn = Day(12, 31) }, Books.Maker)));
        Assert.True((await Line(line, Day(1, 1))).Limits.Single().OwnMayApprove);
        var limit = (await Line(line, Day(1, 1))).Limits.Single().Id;
        Good(await Facility(f => f.Decide(id, limit, FinanceDecision.Approved, null, Books.Maker)));
        var terms = Good(await Fund(f => f.ChangeTerms(id, Loans, loan, new() { FromDate = Day(2, 15), Amount = 120_000, EndDate = new(2028, 1, 1), Rate = 6, Reason = "Bank letter" }, Books.Maker)));
        Assert.True((await Read(Loans, loan)).Terms.Single(item => item.Id == terms).OwnMayApprove);
        Good(await Fund(f => f.DecideTerms(id, Loans, loan, terms, FinanceDecision.Approved, null, Books.Maker)));
        // Money a bank took always waits for a second person.
        var fee = Good(await Book(b => b.AskFee(id, loan, null, Say(new FinanceBankFeeRequest { Amount = 500, Use = FinanceFeeUse.Expense }, Day(1, 3)), Books.Maker)));
        Refused(await Book(b => b.Decide(id, fee, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
    }

    /// <summary>A loan with monthly repayments, a fee, a rate change, early repayment and month ends.</summary>
    protected async Task A_loan_runs_from_drawing_to_the_last_repayment_and_agrees_every_day()
    {
        await Begin();
        var loan = await Loan("L-1", 120_000, 12, Day(1, 1), new(2028, 1, 1), form => { form.Plan = FinanceRepaymentPlan.EqualPrincipal; form.RepayEveryMonths = 6; form.InterestEveryMonths = 1; form.DayBasis = FinanceDayBasis.Days360; });
        await Draw(loan, Day(1, 1), 120_000, form => { form.FeeKept = 1_460; form.SpreadFee = true; });
        Refused(await Book(b => b.Draw(id, loan, Say(new DrawFinanceLoanRequest { Amount = 1 }, Day(1, 2)), Books.Maker)), "FinanceLedger.Drawing");
        Assert.Equal((1_118_540m, 1_460m, -120_000m), ((await Balances())["Bank"], (await Balances())["Loan fees still to spread"], (await Balances())["Loans due after a year"]));

        // 40 a day of interest and 2 a day of the fee. Running the month end again posts nothing.
        var january = Good(await Book(b => b.MonthEnd(id, new() { Through = Day(1, 31) }, Books.Maker)));
        Assert.Equal((1, 1), (january.Interest, january.Split));
        january = Good(await Book(b => b.MonthEnd(id, new() { Through = Day(1, 31) }, Books.Maker)));
        Assert.Equal((0, 0), (january.Interest, january.Split));
        var balances = await Balances(Day(1, 31));
        Assert.Equal((1_302m, -1_240m, 1_398m, -60_000m, -60_000m), (balances["Interest and costs of loans"], balances["Interest owed to banks"], balances["Loan fees still to spread"], balances["Loans due within a year"], balances["Loans due after a year"]));
        Refused(await Book(b => b.Accrue(id, loan, new() { Through = Day(1, 30) }, Books.Maker)), "FinanceLedger.FundingDates");

        // Interest far from what was worked out must be confirmed.
        var pay = Say(new RepayFinanceLoanRequest { Interest = 1_500 }, Day(2, 1));
        Refused(await Book(b => b.AskRepayment(id, loan, pay, Books.Maker)), "FinanceLedger.InterestDiffers");
        await Repay(loan, Day(2, 1), 0, 1_250);
        Assert.DoesNotContain("Interest owed to banks", (await Balances(Day(2, 1))).Keys);
        Assert.Equal(1_312m, (await Balances(Day(2, 1)))["Interest and costs of loans"]);

        // TF10: a new rate. What is in the books stays, and it cannot start on a day whose interest is booked.
        var terms = new FinanceFundingTermsRequest { FromDate = Day(1, 31), Amount = 120_000, EndDate = new(2028, 1, 1), Rate = 6, Reason = "Bank letter" };
        Refused(await Fund(f => f.ChangeTerms(id, Loans, loan, terms, Books.Maker)), "FinanceLedger.InterestDays");
        terms.FromDate = Day(2, 15);
        var changed = Good(await Fund(f => f.ChangeTerms(id, Loans, loan, terms, Books.Maker)));
        Refused(await Fund(f => f.DecideTerms(id, Loans, loan, changed, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        Good(await Fund(f => f.DecideTerms(id, Loans, loan, changed, FinanceDecision.Approved, null, Books.Checker)));
        Good(await Book(b => b.MonthEnd(id, new() { Through = Day(2, 28) }, Books.Maker)));
        // 14 days at 40 and 14 at 20.
        Assert.Equal((-840m, 1_302m), ((await Balances(Day(2, 28)))["Interest owed to banks"], (await Balances(Day(1, 31)))["Interest and costs of loans"]));

        // One entry for each month when nobody ran the month end for a while.
        Good(await Book(b => b.Accrue(id, loan, new() { Through = Day(6, 30) }, Books.Maker)));
        Assert.Equal([Day(1, 31), Day(2, 28), Day(3, 31), Day(4, 30), Day(5, 31), Day(6, 30)], (await Read(Loans, loan)).Steps.Where(step => step.Kind == FinanceFundingStepKind.InterestAccrued).Select(step => step.Date).Order());
        await Repay(loan, Day(7, 1), 30_000, 3_280);
        var shown = await Read(Loans, loan, Day(7, 1));
        Assert.Equal((90_000m, new DateOnly(2027, 1, 1)), (shown.Open, shown.Schedule.First(row => row.Principal > 0).DueOn));
        Assert.Equal((90_000m, 0m), (shown.Schedule.Sum(row => row.Principal), shown.Schedule[^1].Left));

        // Early money takes the last instalment away; what is due next stays.
        await Repay(loan, Day(7, 10), 30_000, 135, form => form.Early = true);
        Assert.Equal([new DateOnly(2027, 1, 1), new DateOnly(2027, 7, 1)], (await Read(Loans, loan, Day(7, 10))).Schedule.Where(row => row.Principal > 0).Select(row => row.DueOn));
        await AgreesDaily(Day(1, 1), Day(7, 12));

        // The rest is repaid: the charge of the bank and the fee that was left are costs, and nothing stays open.
        Refused(await Book(b => b.AskRepayment(id, loan, Say(new RepayFinanceLoanRequest { Principal = 60_000.01m }, Day(8, 1)), Books.Maker)), "FinanceLedger.FundingAmount");
        await Repay(loan, Day(8, 1), 60_000, 220, form => { form.Charge = 100; form.Closes = true; });
        balances = await Balances();
        Assert.Equal(["Bank", "Interest and costs of loans", "Owners' capital"], balances.Keys.Order());
        // All interest paid, the whole fee and the charge.
        Assert.Equal(1_250m + 3_280 + 135 + 220 + 1_460 + 100, balances["Interest and costs of loans"]);
        Assert.Empty((await Read(Loans, loan)).Balances);
        await AgreesDaily(Day(7, 31), Day(8, 2));
    }

    /// <summary>What is owed in another currency keeps its own rate; the difference on repaying goes to exchange, and month close values it.</summary>
    protected async Task A_loan_in_another_currency_keeps_its_rate_and_month_close_values_it_once()
    {
        await Begin();
        await Books.Rate(10m, Day(1, 1), id); await Books.Rate(12.5m, Day(1, 31), id); await Books.Rate(8m, Day(2, 10), id);
        var loan = await Loan("GHS-1", 100_000, 0, Day(1, 5), Day(6, 30), form => form.CurrencyId = Books.Cedi);
        await Draw(loan, Day(1, 5), 100_000);
        Assert.Equal((1_010_000m, -10_000m), ((await Balances())["Bank"], (await Balances())["Loans due after a year"]));
        Good(await Book(b => b.MonthEnd(id, new() { Through = Day(1, 31) }, Books.Maker)));

        var period = await Period(id, 1);
        var preview = await With(async (FinanceRevaluation r) => Good(await r.Preview(id, period, Books.Maker)), FinanceFundingChecks.Add);
        // 100,000 cedis are worth 8,000 at the closing rate: 2,000 less is owed. The money on the bank in cedis lost the same.
        Good(await With((FinanceRevaluation r) => r.Post(id, period, new() { RequestId = Guid.NewGuid(), ToPost = preview.ToPost }, Books.Maker), FinanceFundingChecks.Add));
        var balances = await Balances(Day(1, 31));
        Assert.Equal((-10_000m, 2_000m, -2_000m), (balances["Loans due within a year"], balances["Payables, change in exchange rates"], balances["Bank and cash, change in exchange rates"]));
        Assert.DoesNotContain("Payables, change in exchange rates", (await Balances(Day(2, 1))).Keys);

        // Half is repaid at 8 for one dollar: 6,250 for what is recorded at 5,000. The rest, to the last cent.
        await Repay(loan, Day(2, 10), 50_000, 0);
        balances = await Balances();
        Assert.Equal((-5_000m, 1_250m), (balances["Loans due within a year"], balances["Exchange gains and losses"]));
        // From an account in dollars, at the bank's own rate.
        var form = Say(new RepayFinanceLoanRequest { Principal = 50_000, Closes = true, BankCurrencyId = Books.Dollar, BankAmount = 3_000 }, Day(2, 11));
        Refused(await Book(b => b.AskRepayment(id, loan, form, Books.Maker)), "FinanceLedger.RateDiffers");
        form.BankAmount = 6_300;
        await Paid(Book(b => b.AskRepayment(id, loan, form, Books.Maker)));
        balances = await Balances();
        Assert.Equal((1_250m + 1_300, 1_010_000m - 6_250 - 6_300), (balances["Exchange gains and losses"], balances["Bank"]));
        Assert.DoesNotContain("Loans due within a year", balances.Keys);
        await AgreesDaily(Day(1, 4), Day(2, 12));
    }

    protected async Task A_facility_never_carries_more_than_its_limit_and_gets_its_room_back()
    {
        await Begin();
        var facility = await Limit("Line", 100_000, Day(1, 1), Day(6, 30));
        async Task<(decimal?, decimal?, decimal?)> Room(DateOnly day) { var line = await Line(facility, day); return (line.Used, line.Reserved, line.Available); }
        var credit = await Agreed(Ask(FinanceFundingKind.LetterOfCredit, "LC-1", 50_000, Day(1, 2), Day(3, 31), form => { form.FacilityId = facility; form.Terms.TolerancePercent = 10; form.MarginPercent = 10; }));
        Assert.Equal((0m, 55_000m, 45_000m), await Room(Day(1, 2)));
        var over = Good(await Fund(f => f.Create(id, Loans, Ask(FinanceFundingKind.Loan, "L-1", 45_000.01m, Day(1, 2), Day(12, 31), form => form.FacilityId = facility), Books.Maker)));
        Refused(await Fund(f => f.Decide(id, Loans, over, FinanceDecision.Approved, null, Books.Checker)), "FinanceLedger.FacilityLimit");
        Good(await Fund(f => f.Decide(id, Loans, over, FinanceDecision.Rejected, new() { Reason = "Too much" }, Books.Checker)));
        var revolving = await Loan("L-1", 45_000, 0, Day(1, 2), Day(12, 31), form => { form.FacilityId = facility; form.Revolving = true; });
        await Draw(revolving, Day(1, 3), 45_000); await Repay(revolving, Day(1, 4), 20_000, 0); await Draw(revolving, Day(1, 5), 5_000);
        Refused(await Book(b => b.Draw(id, revolving, Say(new DrawFinanceLoanRequest { Amount = 15_000.01m }, Day(1, 5)), Books.Maker)), "FinanceLedger.Drawing");
        Assert.Equal((30_000m, 70_000m, 0m), await Room(Day(1, 5))); Assert.True((await Line(facility, Day(1, 5))).Warn);

        Good(await Fund(f => f.Advance(id, Credits, credit, FinanceFundingStatus.Applied, new() { Date = Day(1, 3) }, Books.Maker)));
        Good(await Fund(f => f.Advance(id, Credits, credit, FinanceFundingStatus.Issued, new() { Date = Day(1, 4), Reference = "B-1" }, Books.Maker)));
        await Paid(Book(b => b.AskMargin(id, credit, Say(new FinanceMarginRequest { Amount = 5_000 }, Day(1, 4)), Books.Maker)));
        // An amendment counts only once the bank confirmed it, and it needs room too.
        var more = Good(await Fund(f => f.ChangeTerms(id, Credits, credit, new() { FromDate = Day(1, 10), Amount = 60_000, TolerancePercent = 10, EndDate = Day(4, 30), Reason = "More" }, Books.Maker)));
        Refused(await Fund(f => f.DecideTerms(id, Credits, credit, more, FinanceDecision.Approved, null, Books.Checker)), "FinanceLedger.FacilityLimit");
        Good(await Fund(f => f.DecideTerms(id, Credits, credit, more, FinanceDecision.Rejected, new() { Reason = "No room" }, Books.Checker)));
        var longer = Good(await Fund(f => f.ChangeTerms(id, Credits, credit, new() { FromDate = Day(1, 10), Amount = 50_000, TolerancePercent = 10, EndDate = Day(4, 30), Reason = "Later" }, Books.Maker)));
        Good(await Fund(f => f.DecideTerms(id, Credits, credit, longer, FinanceDecision.Approved, null, Books.Checker)));
        Assert.Equal((Day(3, 31), true), ((await Read(Credits, credit)).Current.EndDate, (await Read(Credits, credit)).Terms[0].WaitsForBank));
        Good(await Fund(f => f.ConfirmTerms(id, Credits, credit, longer, new() { Date = Day(1, 12), Reference = "MT707" }, Books.Maker)));
        Assert.Equal((Day(3, 31), Day(4, 30)), ((await Read(Credits, credit, Day(1, 11))).Current.EndDate, (await Read(Credits, credit, Day(1, 12))).Current.EndDate));

        // TF8: it expires unused. The room and the deposit come back only with the bank's letter.
        Assert.Equal((85_000m, 15_000m, 0m), await Room(Day(5, 5)));
        Refused(await Fund(f => f.Close(id, Credits, credit, new() { Date = Day(5, 5) }, Books.Maker)), "FinanceLedger.FundingEvidence");
        Refused(await Fund(f => f.Close(id, Credits, credit, new() { Date = Day(5, 5), Evidence = "Letter" }, Books.Maker)), "FinanceLedger.FundingOpen");
        Refused(await Book(b => b.ReturnMargin(id, credit, Say(new FinanceMarginRequest { Amount = 5_001 }, Day(5, 5)), Books.Maker)), "FinanceLedger.Margin");
        Good(await Book(b => b.ReturnMargin(id, credit, Say(new FinanceMarginRequest { Amount = 5_000 }, Day(5, 5)), Books.Maker)));
        Good(await Fund(f => f.Close(id, Credits, credit, new() { Date = Day(5, 5), Evidence = "Letter" }, Books.Maker)));
        Assert.Equal((30_000m, 15_000m, 55_000m), await Room(Day(5, 6)));
        Refused(await Facility(f => f.Close(id, facility, new() { Date = Day(5, 6) }, Books.Maker)), "FinanceLedger.FacilityUsed");
        // The fee of the whole line is a cost.
        await Paid(Book(b => b.AskFee(id, null, facility, Say(new FinanceBankFeeRequest { Amount = 75 }, Day(5, 6)), Books.Maker)));
        Assert.Equal(75m, (await Balances())["Fees of banks for loans and trade credit"]);
        await AgreesDaily(Day(1, 1), Day(1, 13));
    }

    protected async Task Money_the_bank_took_waits_for_a_second_person_and_one_advice_counts_once()
    {
        await Begin();
        var loan = await Loan("L-1", 1_000, 0, Day(1, 1), Day(12, 31)); await Draw(loan, Day(1, 1), 1_000);
        var form = Say(new RepayFinanceLoanRequest { Principal = 100, Reference = "SWIFT-9" }, Day(1, 5));
        var first = Good(await Book(b => b.AskRepayment(id, loan, form, Books.Maker)));
        Assert.Equal(1_001_000m, (await Balances())["Bank"]);
        Assert.Equal(first, Good(await Book(b => b.AskRepayment(id, loan, form, Books.Maker))));
        Refused(await Book(b => b.AskRepayment(id, loan, Say(new RepayFinanceLoanRequest { Principal = 100, Reference = "swift-9" }, Day(1, 5)), Books.Maker)), "FinanceLedger.PaymentWaiting");
        Refused(await Fund(f => f.Close(id, Loans, loan, new() { Date = Day(1, 6), Evidence = "X" }, Books.Maker)), "FinanceLedger.PaymentWaiting");
        Refused(await Book(b => b.Decide(id, first, FinanceDecision.Rejected, null, Books.Checker)), "FinanceLedger.Reason");
        Good(await Book(b => b.Decide(id, first, FinanceDecision.Rejected, new() { Reason = "Wrong day" }, Books.Checker)));
        Refused(await Book(b => b.Decide(id, first, FinanceDecision.Approved, null, Books.Checker)), "FinanceLedger.Decided");
        // A rejected one may be entered again.
        await Paid(Book(b => b.AskRepayment(id, loan, Say(new RepayFinanceLoanRequest { Principal = 100, Reference = "SWIFT-9" }, Day(1, 6)), Books.Maker)));
        Refused(await Book(b => b.AskRepayment(id, loan, Say(new RepayFinanceLoanRequest { Principal = 100, Reference = "SWIFT-9" }, Day(1, 7)), Books.Maker)), "FinanceLedger.BankReference");
        // Approving checks again: two payments of 600 fit alone, but not together.
        var one = Good(await Book(b => b.AskRepayment(id, loan, Say(new RepayFinanceLoanRequest { Principal = 600 }, Day(1, 8)), Books.Maker)));
        var two = Good(await Book(b => b.AskRepayment(id, loan, Say(new RepayFinanceLoanRequest { Principal = 600 }, Day(1, 8)), Books.Maker)));
        Good(await Book(b => b.Decide(id, one, FinanceDecision.Approved, null, Books.Checker)));
        Refused(await Book(b => b.Decide(id, two, FinanceDecision.Approved, null, Books.Checker)), "FinanceLedger.FundingAmount");
        var list = (await View(async v => Good(await v.PaymentList(id, FinanceDecision.AwaitingApproval, 1, 10, Books.Maker)))).Data.Single();
        Assert.Equal((two, "L-1", 600m, "principal"), (list.Id, list.For, list.Amount, list.Parts.Single().Name));
        await AgreesDaily(Day(1, 1), Day(1, 9));
    }

    protected async Task Steps_are_undone_newest_first_and_interest_may_be_posted_again()
    {
        await Begin();
        var loan = await Loan("L-1", 36_000, 10, Day(1, 1), Day(12, 31), form => form.DayBasis = FinanceDayBasis.Days360);
        await Draw(loan, Day(1, 1), 36_000); var drawn = await LastEntry();
        Good(await Book(b => b.Accrue(id, loan, new() { Through = Day(1, 10) }, Books.Maker)));
        // The split came last.
        var split = await LastEntry();
        Refused(await Undo(drawn, Day(1, 11)), "FinanceLedger.FundingMoved");
        await Undone(split, Day(1, 11));
        Guid interest; await using (var db = Books.Open()) interest = await db.FinanceFundingSteps.Where(item => item.FundingId == loan && item.InterestTo != null).Select(item => item.EntryId).SingleAsync();
        await Undone(interest, Day(1, 11));
        Assert.Null((await Read(Loans, loan)).InterestThrough);
        Good(await Book(b => b.Accrue(id, loan, new() { Through = Day(1, 31) }, Books.Maker)));
        Assert.Equal(-310m, (await Balances(Day(1, 31)))["Interest owed to banks"]);
        await AgreesDaily(Day(1, 1), Day(2, 1));
    }

    protected async Task A_guarantee_is_called_within_its_amount_and_the_deposit_pays_first()
    {
        await Begin();
        var form = Ask(FinanceFundingKind.Guarantee, "G-1", 10_000, Day(1, 1), Day(6, 30), form => form.MarginPercent = 50);
        var guarantee = await Issued(form, Day(1, 2));
        await Paid(Book(b => b.AskMargin(id, guarantee, Say(new FinanceMarginRequest { Amount = 5_000 }, Day(1, 2)), Books.Maker)));
        Refused(await Book(b => b.AskGuaranteeCall(id, guarantee, Say(new FinanceGuaranteeCallRequest { Amount = 10_001 }, Day(2, 1)), Books.Maker)), "FinanceLedger.Drawing");
        await Paid(Book(b => b.AskGuaranteeCall(id, guarantee, Say(new FinanceGuaranteeCallRequest { Amount = 7_000, FromMargin = 5_000 }, Day(2, 1)), Books.Maker)));
        var balances = await Balances();
        Assert.Equal((7_000m, 993_000m), (balances["Guarantees called by others"], balances["Bank"])); Assert.DoesNotContain("Deposits held by banks", balances.Keys);
        Assert.Equal(3_000m, (await Read(Guarantees, guarantee)).Open);
        await AgreesDaily(Day(1, 1), Day(2, 2));
        // The registers do not open each other's records.
        Refused(await View(v => v.Read(id, Loans, guarantee, End, Books.Maker)), "FinanceLedger.Funding");
        Refused(await Fund(f => f.Close(id, Credits, guarantee, new() { Date = Day(3, 1), Evidence = "X" }, Books.Maker)), "FinanceLedger.Funding");
    }

    /// <summary>TF3: the order changes after the credit was issued. ORYX says so and keeps the old terms.</summary>
    protected async Task A_changed_purchase_order_asks_for_an_amendment()
    {
        await Begin();
        var order = Guid.NewGuid(); var line = Guid.NewGuid();
        await using (var db = Books.Open())
        {
            var seller = new DOMAIN.Entities.Procurement.Suppliers.Supplier { Id = Guid.NewGuid(), Name = "Example Chemicals" };
            var asked = new DOMAIN.Entities.Requisitions.SourceRequisition { Id = Guid.NewGuid(), Code = "SR-1", SupplierId = seller.Id };
            db.Suppliers.Add(seller); db.SourceRequisitions.Add(asked);
            db.PurchaseOrders.Add(new PurchaseOrder { Id = order, Code = "PO-1", SupplierId = seller.Id, SourceRequisitionId = asked.Id, ExpectedDeliveryDate = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc) });
            await db.SaveChangesAsync();
        }
        var credit = await Issued(Ask(FinanceFundingKind.LetterOfCredit, "LC-1", 1_000, Day(1, 1), Day(6, 30), form => { form.BeneficiaryId = null; form.PurchaseOrderIds = [order]; }), Day(1, 2));
        var shown = await Read(Credits, credit);
        Assert.Equal(("Example Chemicals", "PO-1", 0), (shown.Beneficiary, shown.Orders.Single().Code, shown.Orders.Single().Changes.Count));
        await using (var db = Books.Open()) { (await db.PurchaseOrders.SingleAsync(item => item.Id == order)).ExpectedDeliveryDate = new(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc); await db.SaveChangesAsync(); }
        shown = await Read(Credits, credit);
        Assert.Contains("1 April 2026", shown.Orders.Single().Changes.Single()); Assert.Equal(Day(6, 30), shown.Current.EndDate);
        var terms = Good(await Fund(f => f.ChangeTerms(id, Credits, credit, new() { FromDate = Day(1, 5), Amount = 1_000, EndDate = Day(7, 31), Reason = "Later delivery" }, Books.Maker)));
        Good(await Fund(f => f.DecideTerms(id, Credits, credit, terms, FinanceDecision.Approved, null, Books.Checker)));
        Assert.Single((await Read(Credits, credit)).Orders.Single().Changes);
        Good(await Fund(f => f.ConfirmTerms(id, Credits, credit, terms, new() { Date = Day(1, 6), Reference = "MT707" }, Books.Maker)));
        Assert.Empty((await Read(Credits, credit)).Orders.Single().Changes);
        Assert.Contains((await View(async v => Good(await v.Orders(id, "po-1", Books.Maker)))), item => item.Id == order);
    }

    protected async Task Due_dates_settings_and_the_month_close_see_what_is_missing()
    {
        await Begin();
        var january = await Period(id, 1);
        var loan = await Loan("L-1", 36_000, 10, Day(1, 1), Day(12, 31), form => { form.DayBasis = FinanceDayBasis.Days360; form.Plan = FinanceRepaymentPlan.EqualPrincipal; form.RepayEveryMonths = 3; });
        await Draw(loan, Day(1, 1), 36_000);
        var credit = await Issued(Ask(FinanceFundingKind.LetterOfCredit, "LC-1", 1_000, Day(1, 1), Day(3, 31), form => form.Terms.LatestShipmentOn = Day(3, 1)), Day(1, 2));
        async Task<string[]> Due(DateOnly today, int? days = null) => (await View(async v => Good(await v.DueSoon(id, today, days, Books.Maker)))).Select(item => $"{item.Kind} {item.DueOn:MM-dd}{(item.Late ? " late" : "")}").ToArray();
        Assert.Equal(["LatestShipment 03-01", "CreditExpires 03-31"], await Due(Day(3, 1)));
        Assert.Equal(["LatestShipment 03-01", "CreditExpires 03-31", "Repayment 04-01", "LoanInterest 04-01"], (await Due(Day(3, 2))).Select(text => text.Replace(" late", "")));
        Assert.Equal("LatestShipment 03-01 late", (await Due(Day(3, 2)))[0]);
        // The company looks further ahead; one person changes it and another approves.
        Assert.Equal(30, Good(await Setting(s => s.Read(id, Books.Maker))).DueSoonDays);
        FinanceFundingSettingRequest wish = new() { DueSoonDays = 1, InterestCheckPercent = 0, RateCheckPercent = 5, Reason = "Closer" };
        var version = Good(await Setting(s => s.Prepare(id, wish, Books.Maker)));
        Refused(await Setting(s => s.Decide(id, version, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        Assert.Equal(30, Good(await Setting(s => s.Read(id, Books.Maker))).DueSoonDays);
        Good(await Setting(s => s.Decide(id, version, FinanceDecision.Approved, null, Books.Checker)));
        Assert.Equal(["LatestShipment 03-01"], await Due(Day(3, 1)));

        async Task<string> State(string key) => (await Checks(january)).Tasks.Single(item => item.Key == key).State.ToString();
        Assert.Equal(("Blocked", "Ready", "Ready"), (await State("loan-interest"), await State("funding-payments"), await State("funding-agrees")));
        Good(await Book(b => b.MonthEnd(id, new() { Through = Day(1, 31) }, Books.Maker)));
        var payment = Good(await Book(b => b.AskFee(id, credit, null, Say(new FinanceBankFeeRequest { Amount = 5 }, Day(1, 31)), Books.Maker)));
        Assert.Equal(("Ready", "Blocked"), (await State("loan-interest"), await State("funding-payments")));
        Good(await Book(b => b.Decide(id, payment, FinanceDecision.Approved, null, Books.Checker)));
        // An entry by hand on these accounts is shown apart and breaks nothing.
        await Entry(id, Day(1, 31), "Bank", "Loans due after a year", 7);
        var proof = await View(async v => Good(await v.Proof(id, Day(1, 31), Books.Maker)));
        Assert.True(proof.Agrees); Assert.Equal(-7m, proof.Rows.Single(row => row.Role == FinanceAccountRole.LoansAfterYear).ByHand);
        Assert.Equal("Ready", await State("funding-agrees"));
        var ready = Good(await Books.Begin(s => s.Readiness(id, End, Books.Maker)));
        Assert.Contains(ready.Checks, item => item.Code == FinanceCheckCode.LoanInterest); Assert.Contains(ready.Checks, item => item.Code == FinanceCheckCode.FundingDue);
    }

    protected async Task Promises_to_banks_are_worked_out_from_the_entries_and_confirmed_once()
    {
        await Begin(1_000);
        var loan = await Loan("L-1", 500, 0, Day(1, 1), new(2030, 1, 1)); await Draw(loan, Day(1, 1), 500);
        CreateFinanceCovenantRequest Ask(string name, FinanceCovenantMeasure measure, bool least, decimal limit) => new() { RequestId = Guid.NewGuid(), Name = name, FundingId = loan, Measure = measure, AtLeast = least, Limit = limit, FirstTestOn = Day(1, 31), EveryMonths = 1, OwnerId = Books.Maker };
        foreach (var form in new[] { Ask("A", FinanceCovenantMeasure.DebtToEquity, false, 0.52m), Ask("B", FinanceCovenantMeasure.Equity, true, 2_000), Ask("C", FinanceCovenantMeasure.InterestCover, true, 2), Ask("D", FinanceCovenantMeasure.CurrentRatio, true, 1), Ask("E", FinanceCovenantMeasure.BankDebt, false, 1_000) })
            Good(await Promise(p => p.Create(id, form, Books.Maker)));
        Refused(await Promise(p => p.Create(id, new() { RequestId = Guid.NewGuid(), Name = "F", Measure = FinanceCovenantMeasure.Equity, FirstTestOn = Day(1, 1), OwnerId = Books.Maker }, Books.Maker)), "FinanceLedger.CovenantFor");
        var list = Good(await Promise(p => p.List(id, Day(1, 15), Books.Maker)));
        Assert.Equal([("A", 0.5m, FinanceCovenantState.Close), ("B", 1_000m, FinanceCovenantState.NotMet), ("C", null, FinanceCovenantState.Met), ("D", null, FinanceCovenantState.Met), ("E", 500m, FinanceCovenantState.Met)],
            list.Select(item => (item.Name, item.Value, item.State)));
        var broken = list[1];
        Refused(await Promise(p => p.Confirm(id, broken.Id, new() { TestedOn = Day(1, 31) }, Day(1, 30), Books.Maker)), "FinanceLedger.CovenantDates");
        Refused(await Promise(p => p.Confirm(id, broken.Id, new() { TestedOn = Day(1, 31) }, Day(1, 31), Books.Maker)), "FinanceLedger.CovenantNote");
        Good(await Promise(p => p.Confirm(id, broken.Id, new() { TestedOn = Day(1, 31), Note = "The bank waived it" }, Day(1, 31), Books.Maker)));
        Refused(await Promise(p => p.Confirm(id, broken.Id, new() { TestedOn = Day(1, 31), Note = "Again" }, Day(1, 31), Books.Maker)), "FinanceLedger.CovenantDates");
        broken = Good(await Promise(p => p.List(id, Day(1, 31), Books.Maker)))[1];
        Assert.Equal((Day(2, 28), 1_000m, false), (broken.NextTestOn, broken.Tests.Single().Value, broken.Tests.Single().Met));
        Good(await Promise(p => p.End(id, broken.Id, new() { Date = Day(2, 1) }, Books.Maker)));
        Assert.Null(Good(await Promise(p => p.List(id, Day(2, 1), Books.Maker))).Single(item => item.Id == broken.Id).NextTestOn);
    }

    /// <summary>Every write, with the one key it needs. Holding all the other ledger keys is not enough, and a stranger sees nothing.</summary>
    protected async Task Every_funding_write_needs_its_own_key_and_membership()
    {
        await Begin(); var any = Guid.NewGuid();
        FinanceDecisionRequest no = new() { Reason = "X" }; FinanceFundingProgressRequest step = new() { Date = Day(1, 1), Reference = "X" };
        var writes = new List<(string Key, Func<Guid, Task<Result>> Write)>
        {
            (PermissionKeys.CanCreateFinanceFacility, async who => await Facility(f => f.Create(id, new(), who))), (PermissionKeys.CanEditFinanceFacilityLimit, async who => await Facility(f => f.ChangeLimit(id, any, new(), who))),
            (PermissionKeys.CanApproveFinanceFacilityLimit, async who => await Facility(f => f.Decide(id, any, FinanceDecision.Approved, null, who))), (PermissionKeys.CanRejectFinanceFacilityLimit, async who => await Facility(f => f.Decide(id, any, FinanceDecision.Rejected, no, who))),
            (PermissionKeys.CanCloseFinanceFacility, async who => await Facility(f => f.Close(id, any, new(), who))),
            (PermissionKeys.CanRecordFinanceLoanDrawing, async who => await Book(b => b.Draw(id, any, new(), who))), (PermissionKeys.CanCreateFinanceLoanRepayment, async who => await Book(b => b.AskRepayment(id, any, new(), who))),
            (PermissionKeys.CanPostFinanceLoanInterest, async who => await Book(b => b.Accrue(id, any, new(), who))), (PermissionKeys.CanPostFinanceLoanInterest, async who => await Book(b => b.MonthEnd(id, new(), who))),
            (PermissionKeys.CanReceiveFinanceTradeDocuments, async who => await Fund(f => f.ReceiveDocuments(id, any, new(), who))), (PermissionKeys.CanAcceptFinanceTradeDocuments, async who => await Book(b => b.AcceptDocuments(id, any, any, new(), false, who))),
            (PermissionKeys.CanAcceptFinanceTradeDocumentDifferences, async who => await Book(b => b.AcceptDocuments(id, any, any, new(), true, who))), (PermissionKeys.CanRefuseFinanceTradeDocuments, async who => await Fund(f => f.RefuseDocuments(id, any, any, new(), who))),
            (PermissionKeys.CanCreateFinanceTradeDocumentPayment, async who => await Book(b => b.AskPapers(id, any, any, new(), who))), (PermissionKeys.CanCreateFinanceGuaranteeCall, async who => await Book(b => b.AskGuaranteeCall(id, any, new(), who))),
            (PermissionKeys.CanCreateFinanceBankFee, async who => await Book(b => b.AskFee(id, any, null, new(), who))), (PermissionKeys.CanCreateFinanceMarginPayment, async who => await Book(b => b.AskMargin(id, any, new(), who))),
            (PermissionKeys.CanRecordFinanceMarginReturn, async who => await Book(b => b.ReturnMargin(id, any, new(), who))),
            (PermissionKeys.CanApproveFinanceFundingPayment, async who => await Book(b => b.Decide(id, any, FinanceDecision.Approved, null, who))), (PermissionKeys.CanRejectFinanceFundingPayment, async who => await Book(b => b.Decide(id, any, FinanceDecision.Rejected, no, who))),
            (PermissionKeys.CanCreateFinanceCovenant, async who => await Promise(p => p.Create(id, new(), who))), (PermissionKeys.CanConfirmFinanceCovenantTest, async who => await Promise(p => p.Confirm(id, any, new(), End, who))), (PermissionKeys.CanEndFinanceCovenant, async who => await Promise(p => p.End(id, any, new(), who))),
            (PermissionKeys.CanEditFinanceFundingSettings, async who => await Setting(s => s.Prepare(id, new(), who))), (PermissionKeys.CanApproveFinanceFundingSettings, async who => await Setting(s => s.Decide(id, any, FinanceDecision.Approved, null, who))),
            (PermissionKeys.CanRejectFinanceFundingSettings, async who => await Setting(s => s.Decide(id, any, FinanceDecision.Rejected, no, who))),
        };
        foreach (var group in Enum.GetValues<FinanceFundingGroup>())
        {
            var name = group switch { Loans => "FinanceLoan", Credits => "FinanceTradeCredit", _ => "FinanceGuarantee" };
            writes.AddRange([
                ("CanCreate" + name, async who => await Fund(f => f.Create(id, group, new(), who))), ("CanApprove" + name, async who => await Fund(f => f.Decide(id, group, any, FinanceDecision.Approved, null, who))),
                ("CanReject" + name, async who => await Fund(f => f.Decide(id, group, any, FinanceDecision.Rejected, no, who))), ("CanEdit" + name + "Terms", async who => await Fund(f => f.ChangeTerms(id, group, any, new(), who))),
                ("CanApprove" + name + "Terms", async who => await Fund(f => f.DecideTerms(id, group, any, any, FinanceDecision.Approved, null, who))), ("CanReject" + name + "Terms", async who => await Fund(f => f.DecideTerms(id, group, any, any, FinanceDecision.Rejected, no, who))),
                ("CanClose" + name, async who => await Fund(f => f.Close(id, group, any, new(), who))),
            ]);
            if (group != Loans) writes.AddRange([("CanRecord" + name + "BankStep", async who => await Fund(f => f.Advance(id, group, any, FinanceFundingStatus.Applied, step, who))), ("CanRecord" + name + "BankStep", async who => await Fund(f => f.ConfirmTerms(id, group, any, any, step, who)))]);
        }
        string[] words = ["FinanceFacilit", "FinanceLoan", "FinanceTradeCredit", "FinanceTradeDocument", "FinanceGuarantee", "FinanceBankFee", "FinanceMargin", "FinanceFunding", "FinanceCovenant"];
        Assert.Equal(Keys.Where(key => !key.StartsWith("CanView") && words.Any(key.Contains)).Order(), writes.Select(item => item.Key).Distinct().Order());
        var stranger = await Books.Person(Keys); List<Guid> members = [Books.Maker, Books.Checker];
        foreach (var key in writes.Select(item => item.Key).Distinct().ToList())
        {
            var (without, only) = (await Books.Person(Keys.Where(other => other != key).ToArray()), await Books.Person(key));
            Good(await Books.Setup(s => s.SetMembers(id, new() { UserIds = [.. members, without, only] }, Books.Maker)));
            foreach (var write in writes.Where(item => item.Key == key).Select(item => item.Write))
            {
                foreach (var (who, code) in new[] { (without, "FinanceLedger.Permission"), (stranger, "FinanceLedger.Company") })
                {
                    var refused = await write(who); Assert.True(refused.IsFailure, key); Assert.Equal((key, code), (key, refused.Errors[0].Code));
                }
                // With this one key alone the work begins; only the empty form stops it.
                var begun = await write(only);
                if (begun.IsFailure) Assert.DoesNotContain(begun.Errors[0].Code, new[] { "FinanceLedger.Permission", "FinanceLedger.Company" });
            }
        }
        Refused(await View(v => v.List(id, Loans, null, null, 1, 10, stranger)), "FinanceLedger.Company"); Refused(await View(v => v.Read(id, Loans, any, End, stranger)), "FinanceLedger.Company");
        Refused(await View(v => v.Position(id, any, End, stranger)), "FinanceLedger.Company"); Refused(await View(v => v.PaymentList(id, null, 1, 10, stranger)), "FinanceLedger.Company");
        Refused(await View(v => v.Proof(id, End, stranger)), "FinanceLedger.Company"); Refused(await View(v => v.DueSoon(id, End, null, stranger)), "FinanceLedger.Company"); Refused(await View(v => v.Options(id, stranger)), "FinanceLedger.Company");
        Refused(await View(v => v.Names(id, stranger)), "FinanceLedger.Company"); Refused(await View(v => v.Orders(id, null, stranger)), "FinanceLedger.Company"); Refused(await View(v => v.Shipments(id, any, null, stranger)), "FinanceLedger.Company");
        Refused(await Facility(f => f.List(id, End, stranger)), "FinanceLedger.Company"); Refused(await Promise(p => p.List(id, End, stranger)), "FinanceLedger.Company"); Refused(await Promise(p => p.Options(id, stranger)), "FinanceLedger.Company");
        Refused(await Setting(s => s.Read(id, stranger)), "FinanceLedger.Company");
        // A record of one company is not found from another.
        var loan = await Loan("L-1", 10, 0, Day(1, 1), Day(2, 1)); var mine = id; await Begin();
        Refused(await View(v => v.Read(id, Loans, loan, End, Books.Maker)), "FinanceLedger.Funding"); Refused(await Book(b => b.Draw(id, loan, Say(new DrawFinanceLoanRequest { Amount = 1 }, Day(1, 1)), Books.Maker)), "FinanceLedger.Funding");
        Refused(await Fund(f => f.Create(id, Loans, Ask(FinanceFundingKind.Loan, "L", 1, Day(1, 1), Day(2, 1), form => form.BankId = null), Books.Maker)), "FinanceLedger.Bank");
        Assert.NotEqual(mine, id);
    }

    /// <summary>For the database tests: a loan with a drawing and interest, a waiting payment and settings.</summary>
    private protected async Task<(Guid Company, Guid Loan)> Prepared()
    {
        await Begin(); await Limit("Line", 5_000, Day(1, 1), Day(12, 31));
        var loan = await Loan("L-1", 36_000, 10, Day(1, 1), Day(12, 31), form => form.DayBasis = FinanceDayBasis.Days360); await Draw(loan, Day(1, 1), 36_000);
        Good(await Book(b => b.Accrue(id, loan, new() { Through = Day(1, 10) }, Books.Maker)));
        Good(await Book(b => b.AskRepayment(id, loan, Say(new RepayFinanceLoanRequest { Principal = 1 }, Day(1, 12)), Books.Maker)));
        Good(await Setting(s => s.Prepare(id, new() { DueSoonDays = 5, Reason = "X" }, Books.Maker)));
        var promise = Good(await Promise(p => p.Create(id, new() { RequestId = Guid.NewGuid(), Name = "P", FundingId = loan, Measure = FinanceCovenantMeasure.Equity, AtLeast = true, Limit = 1, FirstTestOn = Day(1, 5), OwnerId = Books.Maker }, Books.Maker)));
        Good(await Promise(p => p.Confirm(id, promise, new() { TestedOn = Day(1, 5) }, End, Books.Maker)));
        var credit = await Issued(Ask(FinanceFundingKind.LetterOfCredit, "LC-1", 1_000, Day(1, 1), Day(6, 30)), Day(1, 2)); await Papers(credit, "DOC-1", 10, Day(1, 3));
        return (id, loan);
    }
}

public class FinanceFundingTests : FinanceFundingStory, IAsyncLifetime
{
    public async Task InitializeAsync()
    {
        Books = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options); await Books.Start();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact] public Task Sight_credit() => A_letter_of_credit_paid_at_sight_gives_the_balances_of_the_example();
    [Fact] public Task Trade_loan() => A_trade_loan_that_pays_the_papers_gives_the_interest_of_the_example();
    [Fact] public Task Loan_life() => A_loan_runs_from_drawing_to_the_last_repayment_and_agrees_every_day();
    [Fact] public Task Other_currency() => A_loan_in_another_currency_keeps_its_rate_and_month_close_values_it_once();
    [Fact] public Task Facilities() => A_facility_never_carries_more_than_its_limit_and_gets_its_room_back();
    [Fact] public Task Second_person() => Money_the_bank_took_waits_for_a_second_person_and_one_advice_counts_once();
    [Fact] public Task One_person() => A_company_may_let_one_person_decide_loans_but_never_what_a_bank_took();
    [Fact] public Task Undoing() => Steps_are_undone_newest_first_and_interest_may_be_posted_again();
    [Fact] public Task Guarantee() => A_guarantee_is_called_within_its_amount_and_the_deposit_pays_first();
    [Fact] public Task Order_changes() => A_changed_purchase_order_asks_for_an_amendment();
    [Fact] public Task Due_and_close() => Due_dates_settings_and_the_month_close_see_what_is_missing();
    [Fact] public Task Covenants() => Promises_to_banks_are_worked_out_from_the_entries_and_confirmed_once();
    [Fact] public Task Permissions() => Every_funding_write_needs_its_own_key_and_membership();
}

public class FinanceFundingPostgresTests(FinanceLedgerDatabase database) : FinanceFundingStory, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }

    [FinanceLedgerPostgresFact] public Task Sight_credit() => Run(A_letter_of_credit_paid_at_sight_gives_the_balances_of_the_example);
    [FinanceLedgerPostgresFact] public Task Trade_loan() => Run(A_trade_loan_that_pays_the_papers_gives_the_interest_of_the_example);
    [FinanceLedgerPostgresFact] public Task Loan_life() => Run(A_loan_runs_from_drawing_to_the_last_repayment_and_agrees_every_day);
    [FinanceLedgerPostgresFact] public Task Other_currency() => Run(A_loan_in_another_currency_keeps_its_rate_and_month_close_values_it_once);
    [FinanceLedgerPostgresFact] public Task Facilities() => Run(A_facility_never_carries_more_than_its_limit_and_gets_its_room_back);
    [FinanceLedgerPostgresFact] public Task Second_person() => Run(Money_the_bank_took_waits_for_a_second_person_and_one_advice_counts_once);
    [FinanceLedgerPostgresFact] public Task One_person() => Run(A_company_may_let_one_person_decide_loans_but_never_what_a_bank_took);
    [FinanceLedgerPostgresFact] public Task Undoing() => Run(Steps_are_undone_newest_first_and_interest_may_be_posted_again);
    [FinanceLedgerPostgresFact] public Task Guarantee() => Run(A_guarantee_is_called_within_its_amount_and_the_deposit_pays_first);
    [FinanceLedgerPostgresFact] public Task Order_changes() => Run(A_changed_purchase_order_asks_for_an_amendment);
    [FinanceLedgerPostgresFact] public Task Due_and_close() => Run(Due_dates_settings_and_the_month_close_see_what_is_missing);
    [FinanceLedgerPostgresFact] public Task Covenants() => Run(Promises_to_banks_are_worked_out_from_the_entries_and_confirmed_once);
    [FinanceLedgerPostgresFact] public Task Permissions() => Run(Every_funding_write_needs_its_own_key_and_membership);

    [FinanceLedgerPostgresFact]
    public Task Direct_sql_cannot_go_around_the_rules_and_a_reset_starts_clean() => Run(async () =>
    {
        async Task Stopped(string sql)
        {
            await using var db = database.Open(); await using var transaction = await db.Database.BeginTransactionAsync();
            var error = await Assert.ThrowsAsync<PostgresException>(async () => { await db.Database.ExecuteSqlRawAsync(sql.Replace("{", "{{").Replace("}", "}}")); await transaction.CommitAsync(); });
            Assert.True(error.SqlState == "FL001", $"{error.SqlState} {error.MessageText}: {sql}");
        }
        var (company, loan) = await Prepared();
        string[] all = ["FinanceFacilities", "FinanceFacilityLimits", "FinanceFundings", "FinanceFundingTerms", "FinanceFundingSteps", "FinanceFundingMoves", "FinanceFundingDocuments", "FinanceFundingPayments", "FinanceFundingSettings", "FinanceCovenants", "FinanceCovenantTests"];
        foreach (var table in all)
        {
            await using (var db = database.Open()) Assert.True(await db.Database.SqlQueryRaw<int>($"SELECT count(*)::int AS \"Value\" FROM \"{table}\"").SingleAsync() > 0, table);
            await Stopped($"""DELETE FROM "{table}" """); await Stopped($"""TRUNCATE "{table}" CASCADE""");
        }
        await Stopped("""TRUNCATE "FinanceFundingOrders" """);
        await Stopped($"""UPDATE "FinanceFundings" SET "Number" = 'X' WHERE "Id" = '{loan}'"""); await Stopped($"""UPDATE "FinanceFundings" SET "Status" = 4 WHERE "Id" = '{loan}'"""); await Stopped($"""UPDATE "FinanceFundings" SET "Status" = 0 WHERE "Id" = '{loan}'""");
        await Stopped($"""UPDATE "FinanceFundingTerms" SET "Rate" = 1 WHERE "FundingId" = '{loan}'"""); await Stopped($"""UPDATE "FinanceFundingTerms" SET "Status" = 2, "DecisionReason" = 'x' WHERE "FundingId" = '{loan}'"""); await Stopped($"""UPDATE "FinanceFundingTerms" SET "DecidedById" = "CreatedById" WHERE "FundingId" = '{loan}'""");
        await Stopped($"""UPDATE "FinanceFacilityLimits" SET "Limit" = 9 WHERE "FacilityId" IN (SELECT "Id" FROM "FinanceFacilities" WHERE "CompanyId" = '{company}')""");
        await Stopped($"""UPDATE "FinanceFundingSteps" SET "Amount" = 1 WHERE "FundingId" = '{loan}'"""); await Stopped($"""UPDATE "FinanceFundingMoves" SET "Ledger" = 1 WHERE "FundingId" = '{loan}'""");
        await Stopped($"""UPDATE "FinanceFundingDocuments" SET "Amount" = 1 WHERE "FundingId" IN (SELECT "Id" FROM "FinanceFundings" WHERE "CompanyId" = '{company}')""");
        await Stopped($"""UPDATE "FinanceCovenantTests" SET "Met" = false WHERE "CovenantId" IN (SELECT "Id" FROM "FinanceCovenants" WHERE "CompanyId" = '{company}')"""); await Stopped($"""UPDATE "FinanceCovenants" SET "Limit" = 0 WHERE "CompanyId" = '{company}'""");
        foreach (var table in new[] { "FinanceFundingPayments", "FinanceFundingSettings" })
        {
            await Stopped($"""UPDATE "{table}" SET "Status" = 1, "DecidedAt" = now(), "DecidedById" = "CreatedById" WHERE "CompanyId" = '{company}'""");
            await Stopped($"""UPDATE "{table}" SET "Status" = 1 WHERE "CompanyId" = '{company}'"""); await Stopped($"""UPDATE "{table}" SET "CreatedById" = '{Books.Checker}' WHERE "CompanyId" = '{company}'""");
        }
        // A move or a second time the same interest without an entry that carries it.
        await Stopped($"""INSERT INTO "FinanceFundingMoves" ("Id", "CompanyId", "EntryId", "FundingId", "Role", "Amount", "Ledger") SELECT gen_random_uuid(), "CompanyId", "EntryId", "FundingId", 73, 1, 1 FROM "FinanceFundingMoves" WHERE "FundingId" = '{loan}' LIMIT 1""");
        await Stopped($"""
            INSERT INTO "FinanceFundingSteps" ("Id", "CompanyId", "RequestId", "Order", "FundingId", "Kind", "Date", "Amount", "InterestFrom", "InterestTo", "Principal", "Early", "EntryId", "CreatedAt", "CreatedById")
            SELECT gen_random_uuid(), "CompanyId", gen_random_uuid(), 99, "FundingId", "Kind", "Date", "Amount", "InterestTo", "InterestTo", 0, false, "EntryId", now(), "CreatedById" FROM "FinanceFundingSteps" WHERE "FundingId" = '{loan}' AND "InterestTo" IS NOT NULL
            """);
        Good(await Practice(p => p.Reset(company, Books.Maker)));
        await using var clean = database.Open();
        Assert.Equal((0, 0, 0), (await clean.FinanceFundings.CountAsync(item => item.CompanyId == company), await clean.FinanceFacilities.CountAsync(item => item.CompanyId == company), await clean.FinanceFundingSteps.CountAsync(item => item.CompanyId == company)));
        // The company's own settings and names are not part of the practice entries.
        Assert.Equal(1, await clean.FinanceFundingSettings.CountAsync(item => item.CompanyId == company));
    });

    /// <summary>Many people press the same buttons at once: no interest day twice, no drawing above the loan, one posting for each payment.</summary>
    [FinanceLedgerPostgresFact]
    public Task The_same_work_at_the_same_moment_counts_once() => Run(async () =>
    {
        var (company, loan) = await Prepared();
        async Task<Result> With(Func<FinanceFundingBooks, Task<Result>> work)
        {
            await using var db = database.Open(); var ledger = new FinanceLedgerService(db); return await work(new(db, ledger, Facts(db), new(db, ledger)));
        }
        Guid payment; await using (var db = database.Open()) payment = await db.FinanceFundingPayments.Where(item => item.CompanyId == company).Select(item => item.Id).SingleAsync();
        var decided = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => With(async b => await b.Decide(company, payment, FinanceDecision.Approved, null, Books.Checker))));
        Assert.Equal(1, decided.Count(item => item.IsSuccess));
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => With(async b => await b.MonthEnd(company, new() { Through = Day(1, 31) }, Books.Maker))));
        await using (var db = database.Open())
            Assert.Equal([Day(1, 10), Day(1, 11), Day(1, 31)], await db.FinanceFundingSteps.Where(item => item.FundingId == loan && item.InterestTo != null).OrderBy(item => item.InterestTo).Select(item => item.InterestTo!.Value).ToListAsync());
        await using (var db = database.Open()) Assert.True(Good(await new FinanceFundingViews(db).Proof(company, Day(1, 31), Books.Maker)).Agrees);
    });
}
