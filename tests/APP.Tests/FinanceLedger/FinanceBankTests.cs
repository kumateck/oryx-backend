using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;

namespace APP.Tests.FinanceLedger;

/// <summary>Payments, receipts, statements and reconciliation. Every bank, name and number is invented. Days are counted from today, because payments happen now.</summary>
public abstract class FinanceBankRules : FinanceOpenItemRules
{
    private protected const string Number = "0099 1234 5678", Csv = "Date,Description,Reference,Debit,Credit,Balance\n";
    private protected static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);
    private protected static DateOnly Ago(int days) => Today.AddDays(-days);
    private protected static FinanceLedgerOptions Rules(int days = 0) => new() { Enabled = true, NewBankDetailDays = days };

    private protected async Task<T> Bank<T>(Func<FinanceBankAccounts, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private protected async Task<T> Detail<T>(Func<FinancePartyBankDetails, Task<T>> work, int days = 0) { await using var db = Books.Open(); return await work(new(db, Options.Create(Rules(days)))); }
    private protected async Task<T> Runs<T>(Func<FinancePaymentRuns, Task<T>> work, int days = 0) { await using var db = Books.Open(); return await work(new(db, new(db), Options.Create(Rules(days)))); }
    private protected async Task<T> Pay<T>(Func<FinancePayments, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, new(db), Facts(db), new(db, Facts(db)), Options.Create(Rules()))); }
    private protected async Task<T> Receipt<T>(Func<FinanceReceipts, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, new(db), Facts(db), new(db, Facts(db)))); }
    private protected async Task<T> Statement<T>(Func<FinanceBankStatements, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private protected async Task<T> Matching<T>(Func<FinanceBankMatching, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, Facts(db))); }
    private protected async Task<T> Signing<T>(Func<FinanceBankReconciliations, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }

    /// <summary>A company whose year began some months ago, so the days around today are in its open months on any day the tests run.</summary>
    private protected async Task<Guid> Firm()
    {
        var start = new DateOnly(Today.Year, Today.Month, 1).AddMonths(-6);
        var id = Good(await Books.Setup(s => s.CreateCompany(new() { LegalName = "Practice " + Guid.NewGuid().ToString("N")[..8], LedgerCurrencyId = Books.Dollar, YearStart = start, CountryPack = "ghana", IndustryPack = "trading" }, Books.Maker)));
        Good(await Books.Setup(s => s.SetMembers(id, new() { UserIds = [Books.Maker, Books.Checker] }, Books.Maker)));
        return id;
    }

    private protected async Task<Guid> Account(Guid id, string name = "Bank", string number = Number, Guid? currency = null, decimal limit = 10_000, decimal daily = 20_000)
    {
        var accounts = Good(await Books.Setup(s => s.Accounts(id, Books.Maker)));
        var ledger = accounts.FirstOrDefault(item => item.Name == name)?.Id ?? Good(await Books.Setup(s => s.CreateAccount(id, new() { Number = (7000 + accounts.Count).ToString(), Name = name, Type = FinanceAccountType.Asset }, Books.Maker)));
        var made = Good(await Bank(b => b.Create(id, new() { Name = $"{name} account", BankName = "Example Bank", AccountNumber = number, CurrencyId = currency ?? Books.Dollar, LedgerAccountId = ledger, PaymentLimit = limit, DailyLimit = daily }, Books.Maker)));
        return Good(await Bank(b => b.Decide(id, made, FinanceDecision.Approved, null, Books.Checker)));
    }

    private protected async Task<Guid> Details(Guid id, Guid party, Guid? currency = null, string number = "11112222333", FinancePaymentMethod method = FinancePaymentMethod.Transfer)
    {
        var made = Good(await Detail(d => d.Create(id, Asked(party, currency ?? Books.Dollar, number, method), Books.Maker)));
        return Good(await Detail(d => d.Approve(id, made, new() { CalledPerson = "Ama, accounts", CalledOn = Today }, Books.Checker)));
    }
    private protected static CreateFinancePartyBankDetailRequest Asked(Guid party, Guid currency, string number, FinancePaymentMethod method = FinancePaymentMethod.Transfer) =>
        new() { PartyId = party, Method = method, CurrencyId = currency, BankName = "Supplier Bank", AccountName = "Seller Limited", AccountNumber = number, Evidence = "Signed letter" };

    private protected static CreateFinancePaymentRunRequest Run(Guid bank, params (Guid Id, decimal Amount)[] bills) =>
        new() { RequestId = Guid.NewGuid(), BankAccountId = bank, PayDate = Today, Items = bills.Select(item => new FinancePaymentRequestItem { Id = item.Id, Amount = item.Amount }).ToList() };
    private protected async Task<Guid> Approved(Guid id, CreateFinancePaymentRunRequest request)
    {
        var run = Good(await Runs(r => r.Create(id, request, Books.Maker)));
        return Good(await Runs(r => r.Approve(id, run, new(), Books.Checker)));
    }
    private protected async Task<FinancePaymentRunDto> Read(Guid id, Guid run) => Good(await Runs(r => r.Run(id, run, Books.Maker)));
    private protected async Task<FinancePaymentRunDto> Sent(Guid id, CreateFinancePaymentRunRequest request)
    {
        var run = await Approved(id, request);
        Good(await Pay(p => p.MakeFile(id, run, new(), Books.Maker)));
        return await Read(id, run);
    }
    private protected Task<Result<int>> Confirm(Guid id, params Guid[] payments) => Pay(p => p.Confirm(id, new() { PaymentIds = [.. payments], Date = Today }, Books.Maker));
    private protected async Task<Dictionary<string, FinanceOpenItemDto>> Bills(Guid id) => (await Items(id, FinanceItemArea.Suppliers, Today)).ToDictionary(item => item.Document);
    private protected static ImportFinanceBankStatementRequest File(string text, DateOnly? to = null) => new() { FileName = "statement.csv", FileContent = text, CoversTo = to };
    private protected static string Line(DateOnly day, string words, string reference, decimal amount, decimal balance) =>
        FormattableString.Invariant($"{day:yyyy-MM-dd},{words},{reference},{(amount < 0 ? -amount : 0m):0.00},{(amount > 0 ? amount : 0m):0.00},{balance:0.00}\n");
    private protected async Task<List<FinanceBankLineSuggestionDto>> Free(Guid id, Guid bank) => Good(await Matching(m => m.Lines(id, bank, 1, 100, Books.Maker))).Data;
    private protected async Task<FinanceBankReportDto> Report(Guid id, Guid bank, DateOnly day) => Good(await Signing(s => s.Report(id, bank, day, Books.Maker)));

    protected async Task Two_people_decide_a_bank_account_its_limits_and_where_a_supplier_is_paid()
    {
        var id = await Firm();
        var ledger = Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).ToDictionary(item => item.Name, item => item.Id);
        CreateFinanceBankAccountRequest wanted = new() { Name = "Main", BankName = "Example Bank", AccountNumber = Number, CurrencyId = Books.Dollar, LedgerAccountId = ledger["Bank"], PaymentLimit = 100, DailyLimit = 200 };
        foreach (var (change, code) in new (Action<CreateFinanceBankAccountRequest>, string)[] { (r => r.AccountNumber = "12", "FinanceLedger.AccountNumber"), (r => r.PaymentLimit = 0, "FinanceLedger.Limits"), (r => r.DailyLimit = 50, "FinanceLedger.Limits"), (r => r.LedgerAccountId = ledger["Suppliers"], "FinanceLedger.Account"), (r => r.Swift = "ABC", "FinanceLedger.Swift") })
        {
            var wrong = new CreateFinanceBankAccountRequest { Name = wanted.Name, BankName = wanted.BankName, AccountNumber = wanted.AccountNumber, CurrencyId = wanted.CurrencyId, LedgerAccountId = wanted.LedgerAccountId, PaymentLimit = 100, DailyLimit = 200 };
            change(wrong); Refused(await Bank(b => b.Create(id, wrong, Books.Maker)), code);
        }
        var bank = Good(await Bank(b => b.Create(id, wanted, Books.Maker)));
        Refused(await Bank(b => b.Decide(id, bank, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        Good(await Bank(b => b.Decide(id, bank, FinanceDecision.Approved, null, Books.Checker)));
        var shown = Assert.Single(Good(await Bank(b => b.List(id, Books.Maker))));
        Assert.Equal(("•••• 5678", FinanceDecision.Approved, 100m), (shown.MaskedNumber, shown.Status, shown.PaymentLimit));
        Assert.Equal("009912345678", Good(await Bank(b => b.Number(id, bank, Books.Maker))).AccountNumber);
        Good(await Bank(b => b.AskLimits(id, bank, new() { PaymentLimit = 500, DailyLimit = 900, Version = shown.Version }, Books.Maker)));
        Assert.Equal((100m, 500m), (Good(await Bank(b => b.List(id, Books.Maker)))[0].PaymentLimit, Good(await Bank(b => b.List(id, Books.Maker)))[0].NewPaymentLimit));
        Refused(await Bank(b => b.Decide(id, bank, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        Good(await Bank(b => b.Decide(id, bank, FinanceDecision.Approved, null, Books.Checker)));
        Assert.Equal((500m, 900m), (Good(await Bank(b => b.List(id, Books.Maker)))[0].PaymentLimit, Good(await Bank(b => b.List(id, Books.Maker)))[0].DailyLimit));

        await Say(Bill(id, "B-1", Today, 50), Bill(id, "X-1", Today, 50, party: "Another"));
        var (seller, another) = ((await Bills(id))["B-1"].PartyId!.Value, (await Bills(id))["X-1"].PartyId!.Value);
        await Details(id, another, number: "555-111-222");
        var detail = Good(await Detail(d => d.Create(id, Asked(seller, Books.Dollar, "555 111 222"), Books.Maker)));
        Assert.Contains("Another has the same number.", Good(await Detail(d => d.List(id, seller, null, false, null, 1, 10, Books.Maker))).Data.Single().Warnings);
        Refused(await Detail(d => d.Approve(id, detail, new() { CalledPerson = "Ama", CalledOn = Today }, Books.Maker)), "FinanceLedger.OwnWork");
        Refused(await Detail(d => d.Approve(id, detail, new() { CalledOn = Today }, Books.Checker)), "FinanceLedger.Called");
        Good(await Detail(d => d.Approve(id, detail, new() { CalledPerson = "Ama", CalledOn = Today }, Books.Checker)));
        // Newly approved details wait some days before the first payment.
        var bill = (await Bills(id))["B-1"].Id;
        Refused(await Runs(r => r.Create(id, Run(bank, (bill, 50)), Books.Maker), 3), "FinanceLedger.PaymentBlocked");
        Assert.Contains("can be used from", Good(await Runs(r => r.Choices(id, Today, FinancePaymentMethod.Transfer, Today, null, seller, null, 1, 10, Books.Maker), 3)).Data.Single().Blocked);
        var later = Run(bank, (bill, 50)); later.PayDate = Today.AddDays(3);
        Good(await Runs(r => r.Create(id, later, Books.Maker), 3));
        // A new number replaces the old one only when it is approved.
        var newer = await Details(id, seller, number: "777888999");
        var all = Good(await Detail(d => d.List(id, seller, null, true, null, 1, 10, Books.Maker))).Data;
        Assert.Equal((newer, "Replaced by newer details"), (all.Single(item => item.EndedAt is null).Id, all.Single(item => item.EndedAt is not null).EndReason));
    }

    protected async Task A_payment_goes_from_open_bill_to_ledger_and_back()
    {
        var id = await Firm(); var bank = await Account(id, limit: 500, daily: 600);
        await Say(Bill(id, "B-1", Ago(2), 300), Bill(id, "B-2", Ago(1), 100), Bill(id, "BIG", Ago(1), 900));
        var bills = await Bills(id); var seller = bills["B-1"].PartyId!.Value;
        Refused(await Runs(r => r.Create(id, Run(bank, (bills["B-1"].Id, 300)), Books.Maker)), "FinanceLedger.PaymentBlocked");
        await Details(id, seller);
        Refused(await Runs(r => r.Create(id, Run(bank, (bills["B-1"].Id, 300.01m)), Books.Maker)), "FinanceLedger.PaymentAmount");
        Refused(await Runs(r => r.Create(id, Run(bank, (bills["BIG"].Id, 501)), Books.Maker)), "FinanceLedger.PaymentLimit");
        var request = Run(bank, (bills["B-1"].Id, 300), (bills["B-2"].Id, 40));
        var run = Good(await Runs(r => r.Create(id, request, Books.Maker)));
        Assert.Equal(run, Good(await Runs(r => r.Create(id, request, Books.Maker))));
        // What a payment takes is taken: by another run, and by hand.
        Refused(await Runs(r => r.Create(id, Run(bank, (bills["B-2"].Id, 61)), Books.Maker)), "FinanceLedger.PaymentAmount");
        await Say(Paid(id, "ADVANCE", Ago(1), 100));
        var advance = (await Bills(id))["ADVANCE"].Id;
        Refused(await Open(o => o.Match(id, Pair(Today, 0, (bills["B-2"].Id, 61), (advance, 61)), Books.Maker)), "FinanceLedger.InPayment");
        var choice = Good(await Runs(r => r.Choices(id, Today, FinancePaymentMethod.Transfer, Today, null, null, "B-2", 1, 10, Books.Maker))).Data.Single();
        Assert.Equal((100m, 40m, 60m, 100m, (string)null), (choice.Open, choice.InPayments, choice.Available, choice.NotMatched, choice.Blocked));
        Refused(await Runs(r => r.Approve(id, run, new(), Books.Maker)), "FinanceLedger.OwnWork");
        Refused(await Pay(p => p.MakeFile(id, run, new(), Books.Maker)), "FinanceLedger.NotApproved");
        // A hold set after the run was prepared stops its approval.
        var hold = Good(await Runs(r => r.Hold(id, new() { PartyId = seller, Reason = "Wrong delivery" }, Books.Maker)));
        Refused(await Runs(r => r.Approve(id, run, new(), Books.Checker)), "FinanceLedger.PaymentBlocked");
        Good(await Runs(r => r.Release(id, hold, new() { Reason = "Settled" }, Books.Maker)));
        Good(await Runs(r => r.Approve(id, run, new(), Books.Checker)));
        Refused(await Runs(r => r.Create(id, Run(bank, (bills["BIG"].Id, 270)), Books.Maker)), "FinanceLedger.DailyLimit");

        var file = Good(await Pay(p => p.MakeFile(id, run, new() { Format = FinancePaymentFileFormat.Iso20022 }, Books.Maker)));
        Assert.Equal((file.Content, file.Hash), (Good(await Pay(p => p.MakeFile(id, run, new() { Format = FinancePaymentFileFormat.Csv }, Books.Checker))).Content, file.Hash));
        Assert.Contains("<InstdAmt Ccy=\"USD\">340.00</InstdAmt>", file.Content);
        Assert.Contains("11112222333", file.Content);
        Assert.True(Good(await Pay(p => p.CheckFile(id, run, new() { FileContent = file.Content }, Books.Maker))).Same);
        Assert.False(Good(await Pay(p => p.CheckFile(id, run, new() { FileContent = file.Content.Replace("11112222333", "99990000111") }, Books.Maker))).Same);
        var payment = Assert.Single((await Read(id, run)).Lines);
        Assert.Equal((FinancePaymentStatus.Sent, "Seller Limited, Supplier Bank, •••• 2333", 340m), (payment.Status, payment.PaidTo, payment.Amount));
        // Nothing is in the ledger until the bank paid.
        Assert.Equal(1_300m, (await Ageing(id, FinanceItemArea.Suppliers, Today)).Total.Total + 100);
        Good(await Confirm(id, payment.Id));
        Refused(await Confirm(id, payment.Id), "FinanceLedger.PaymentStep");
        Assert.Equal((-440m, 60m), ((await Books.Balances(id, Today))["Bank"], (await Bills(id))["B-2"].Open));
        Assert.DoesNotContain("B-1", (await Bills(id)).Keys);
        await Agrees(id, Ago(2), Ago(1), Today);

        payment = (await Read(id, run)).Lines[0];
        Refused(await Books.Ledger(l => l.Reverse(id, payment.PaidEntryId!.Value, new() { RequestId = Guid.NewGuid(), Date = Today, Reason = "Wrong" }, Books.Maker)), "FinanceLedger.PaymentEntry");
        Refused(await Pay(p => p.Fail(id, payment.Id, new() { Reason = "Late" }, Books.Maker)), "FinanceLedger.PaymentStep");
        Good(await Pay(p => p.Return(id, payment.Id, new() { Date = Today, Reason = "Account closed" }, Books.Maker)));
        Refused(await Pay(p => p.Return(id, payment.Id, new() { Date = Today, Reason = "Again" }, Books.Maker)), "FinanceLedger.PaymentStep");
        bills = await Bills(id);
        Assert.Equal((300m, 100m, -100m), (bills["B-1"].Open, bills["B-2"].Open, (await Books.Balances(id, Today))["Bank"]));
        // The money that went out and came back closes itself, and only the advance is left without a bill.
        Assert.Equal(["ADVANCE", "B-1", "B-2", "BIG"], bills.Keys.Order());
        await Agrees(id, Ago(2), Ago(1), Today);
        Good(await Sent(id, Run(bank, (bills["B-1"].Id, 200))) is { } again ? await Pay(p => p.Fail(id, again.Lines[0].Id, new() { Reason = "Bank refused it" }, Books.Maker)) : default);
        Assert.Equal(300m, Good(await Runs(r => r.Choices(id, Today, FinancePaymentMethod.Transfer, Today, null, null, "B-1", 1, 10, Books.Maker))).Data.Single().Available);
    }

    protected async Task A_bill_in_another_currency_is_paid_with_what_really_left_the_bank()
    {
        var id = await Firm(); await Books.Rate(12m, Ago(3), id); await Books.Rate(12.5m, Today, id);
        var bank = await Account(id, "Cedi bank", currency: Books.Cedi, limit: 5_000, daily: 5_000);
        await Say(Bill(id, "B-1", Ago(3), 100), Bill(id, "C-1", Ago(3), 1_200, Books.Cedi));
        var bills = await Bills(id); var seller = bills["B-1"].PartyId!.Value;
        await Details(id, seller); await Details(id, seller, Books.Cedi);
        // 401 dollars would be 5,012.50 cedis.
        await Say(Bill(id, "B-9", Ago(3), 401)); var large = (await Bills(id))["B-9"].Id;
        Refused(await Runs(r => r.Create(id, Run(bank, (large, 401)), Books.Maker)), "FinanceLedger.PaymentLimit");
        var run = await Sent(id, Run(bank, (bills["B-1"].Id, 100), (bills["C-1"].Id, 1_200)));
        Assert.Equal(2, run.Lines.Count);
        var (dollars, cedis) = (run.Lines.Single(item => item.Currency.Id == Books.Dollar).Id, run.Lines.Single(item => item.Currency.Id == Books.Cedi).Id);
        Refused(await Confirm(id, dollars, cedis), "FinanceLedger.BankAmount");
        Refused(await Confirm(id, dollars), "FinanceLedger.BankAmount");
        // 126 instead of 1,260 would become a large exchange gain.
        Refused(await Pay(p => p.Confirm(id, new() { PaymentIds = [dollars], Date = Today, BankAmount = 126 }, Books.Maker)), "FinanceLedger.BankAmount");
        Good(await Pay(p => p.Confirm(id, new() { PaymentIds = [dollars], Date = Today, BankAmount = 1_260 }, Books.Maker)));
        Good(await Confirm(id, cedis));
        var balances = await Books.Balances(id, Today);
        // 1,260 at 12.5 is 100.80 for a bill of 100; 1,200 at 12.5 is 96 for a bill recorded at 100.
        Assert.Equal((-196.80m, 0.80m - 4m), (balances["Cedi bank"], balances["Exchange gains and losses"]));
        Good(await Pay(p => p.Return(id, dollars, new() { Date = Today, Reason = "Refused" }, Books.Maker)));
        Assert.Equal(100m, (await Bills(id))["B-1"].Open);
        Assert.Equal((0m, -2_460m + 1_260m), ((await Report(id, bank, Ago(1))).LedgerBalance, (await Report(id, bank, Today)).LedgerBalance));
        await Agrees(id, Ago(3), Today);
    }

    protected async Task Cheques_need_their_number_and_a_run_can_leave_payments_out()
    {
        var id = await Firm(); var bank = await Account(id);
        await Say(Bill(id, "B-1", Today, 10), Bill(id, "X-1", Today, 20, party: "Another"));
        var bills = await Bills(id);
        var request = Run(bank, (bills["B-1"].Id, 10), (bills["X-1"].Id, 20)); request.Method = FinancePaymentMethod.Cheque;
        var run = Good(await Runs(r => r.Create(id, request, Books.Maker)));
        var lines = (await Read(id, run)).Lines;
        Refused(await Runs(r => r.Approve(id, run, new() { LeaveOut = [lines[0].Id] }, Books.Checker)), "FinanceLedger.Reason");
        Good(await Runs(r => r.Approve(id, run, new() { LeaveOut = [lines[0].Id], Reason = "Not due" }, Books.Checker)));
        Refused(await Pay(p => p.MakeFile(id, run, new(), Books.Maker)), "FinanceLedger.FileMethod");
        SendFinancePaymentsRequest Cheque(Guid payment, string number) => new() { Payments = [new() { Id = payment, Reference = number }] };
        Refused(await Pay(p => p.Send(id, run, Cheque(lines[0].Id, "1"), Books.Maker)), "FinanceLedger.PaymentStep");
        Refused(await Pay(p => p.Send(id, run, Cheque(lines[1].Id, " "), Books.Maker)), "FinanceLedger.Cheque");
        Good(await Pay(p => p.Send(id, run, Cheque(lines[1].Id, "000123"), Books.Maker)));
        var next = Run(bank, (lines[0].Items[0].Id, lines[0].Amount)); next.Method = FinancePaymentMethod.Cheque;
        var other = await Approved(id, next);
        Refused(await Pay(p => p.Send(id, other, Cheque((Read(id, other).Result).Lines[0].Id, "000123"), Books.Maker)), "FinanceLedger.Cheque");
        // One bank line is enough for several payments, and one account cannot close while a payment is under way.
        Refused(await Bank(async b => await b.Close(id, bank, new() { Version = (await b.List(id, Books.Maker)).Value[0].Version }, Books.Maker)), "FinanceLedger.BankAccountBusy");
    }

    protected async Task Money_from_customers_and_between_accounts_is_posted_once_and_can_go_back()
    {
        var id = await Firm(); await Books.Rate(12m, Ago(3), id); await Books.Rate(12.5m, Today, id);
        var (main, cedi) = (await Account(id), await Account(id, "Cedi bank", "00771122", Books.Cedi));
        await Say(New(id, FinanceEventType.GoodsDelivered, "INV-1", Ago(3), "Buyer", "sales", 500));
        var invoice = Assert.Single(await Items(id, FinanceItemArea.Customers, Today));
        CreateFinanceReceiptRequest Money(decimal amount, string reference, params (Guid Id, decimal Amount)[] items) =>
            new() { RequestId = Guid.NewGuid(), BankAccountId = main, PartyId = invoice.PartyId!.Value, Date = Ago(1), Amount = amount, Reference = reference, Items = items.Select(item => new FinancePaymentRequestItem { Id = item.Id, Amount = item.Amount }).ToList() };
        Refused(await Receipt(r => r.Record(id, Money(100, "T-1", (invoice.Id, 101)), Books.Maker)), "FinanceLedger.MatchAmount");
        var request = Money(320, "T-1", (invoice.Id, 300));
        var receipt = Good(await Receipt(r => r.Record(id, request, Books.Maker)));
        Assert.Equal(receipt, Good(await Receipt(r => r.Record(id, request, Books.Maker))));
        Refused(await Receipt(r => r.Record(id, Money(320, "T-1"), Books.Maker)), "FinanceLedger.ReceiptTwice");
        Assert.Equal([(true, 200m), (false, 20m)], (await Items(id, FinanceItemArea.Customers, Today)).Select(item => (item.IsDocument, item.Open)));
        var shown = Assert.Single(Good(await Receipt(r => r.List(id, main, "buyer", 1, 10, Books.Maker))).Data);
        Refused(await Books.Ledger(l => l.Reverse(id, shown.EntryId, new() { RequestId = Guid.NewGuid(), Date = Today, Reason = "Bounced" }, Books.Maker)), "FinanceLedger.PaymentEntry");
        Good(await Receipt(r => r.Return(id, receipt, new() { Date = Today, Reason = "Bounced" }, Books.Maker)));
        Refused(await Receipt(r => r.Return(id, receipt, new() { Date = Today, Reason = "Bounced" }, Books.Maker)), "FinanceLedger.PaymentStep");
        Assert.Equal((500m, false), (Assert.Single(await Items(id, FinanceItemArea.Customers, Today)).Open, (await Books.Balances(id, Today)).ContainsKey("Bank")));
        await Agrees(id, Ago(3), Ago(1), Today);

        RecordFinanceBankTransferRequest move = new() { RequestId = Guid.NewGuid(), FromId = main, ToId = cedi, SentOn = Ago(1), SentAmount = 100, ReceivedOn = Today, ReceivedAmount = 1_240, Reference = "MOVE" };
        var moved = Good(await Receipt(r => r.Transfer(id, move, Books.Maker)));
        Assert.Equal(moved, Good(await Receipt(r => r.Transfer(id, move, Books.Maker))));
        Assert.Equal(100m, (await Books.Balances(id, Ago(1)))["Money between bank accounts"]);
        var balances = await Books.Balances(id, Today);
        Assert.Equal((-100m, 99.20m, 0.80m, false), (balances["Bank"], balances["Cedi bank"], balances["Exchange gains and losses"], balances.ContainsKey("Money between bank accounts")));
        Assert.Equal(("Bank account", "Cedi bank account", 1_240m), Good(await Receipt(r => r.Transfers(id, 1, 10, Books.Maker))).Data.Select(item => (item.From, item.To, item.ReceivedAmount)).Single());
        move.RequestId = Guid.NewGuid(); move.ReceivedAmount = 12_400;
        Refused(await Receipt(r => r.Transfer(id, move, Books.Maker)), "FinanceLedger.BankAmount");
    }

    protected async Task Statements_follow_each_other_and_agree_with_the_ledger_on_any_day()
    {
        var id = await Firm(); var bank = await Account(id);
        await Say(New(id, FinanceEventType.MoneyIntroduced, "OPEN", Ago(10), "Owner", "value", 1_000), Bill(id, "B-1", Ago(9), 300), Bill(id, "X-1", Ago(9), 50, party: "Another"), New(id, FinanceEventType.GoodsDelivered, "INV-1", Ago(9), "Buyer Stores", "sales", 250));
        var buyer = (await Items(id, FinanceItemArea.Customers, Today)).Single();
        // The books have this on one day and the bank on the next.
        Good(await Receipt(r => r.Record(id, new() { RequestId = Guid.NewGuid(), BankAccountId = bank, PartyId = buyer.PartyId!.Value, Date = Ago(6), Amount = 250, Reference = "TRX-88231", Items = [new() { Id = buyer.Id, Amount = 250 }] }, Books.Maker)));
        var first = Csv + Line(Ago(8), "Monthly fee", "", -5, 995) + Line(Ago(5), "Buyer Stores", "TRX-88231", 250, 1_245);
        var preview = Good(await Statement(s => s.Preview(id, bank, File(first), Books.Maker)));
        Assert.Equal(((string)null, 1_000m, 1_245m, 2), (preview.Problem, preview.Opening, preview.Closing, preview.NewLines));
        Good(await Statement(s => s.Import(id, bank, File(first), Books.Maker)));
        Refused(await Statement(s => s.Import(id, bank, File(first), Books.Maker)), "FinanceLedger.Statement");
        Assert.Contains("may be missing", Good(await Statement(s => s.Preview(id, bank, File(Csv + Line(Ago(3), "Gap", "", -1, 1_243)), Books.Maker))).Problem);
        // The next file repeats a day the first one had, and goes on.
        var second = Csv + Line(Ago(5), "Buyer Stores", "TRX-88231", 250, 1_245) + Line(Ago(3), "Interest", "", 2, 1_247);
        Good(await Statement(s => s.Import(id, bank, File(second, Ago(2)), Books.Maker)));
        var list = Good(await Statement(s => s.List(id, bank, 1, 10, Books.Maker))).Data;
        Assert.Equal([(1, 1), (2, 0)], list.Select(item => (item.NewLines, item.KnownLines)));

        var free = await Free(id, bank);
        Assert.Equal([1_000m, -5m, 250m, 2m], free.Select(item => item.Line.Amount));
        Assert.True(free[0].Line.IsOpening);
        Assert.Equal((false, false, true, false), (free[0].IsCertain, free[1].IsCertain, free[2].IsCertain, free[3].IsCertain));
        Assert.Equal(["Same amount", "1 day apart", "Same reference", "Same name"], free[2].Candidates[0].Reasons);
        Assert.Equal(1, Good(await Matching(m => m.Accept(id, bank, new() { StatementLineIds = free.Select(item => item.Line.Id).ToList() }, Books.Maker))));
        Refused(await Matching(m => m.Match(id, bank, new() { RequestId = Guid.NewGuid(), StatementLineIds = [free[1].Line.Id], EntryLineIds = free[0].Candidates[0].Ids }, Books.Maker)), "FinanceLedger.BankMatchAmount");
        Good(await Matching(m => m.Match(id, bank, new() { RequestId = Guid.NewGuid(), StatementLineIds = [free[0].Line.Id], EntryLineIds = free[0].Candidates[0].Ids }, Books.Maker)));
        Assert.Contains("must still be matched", (await Report(id, bank, Ago(2))).Blocked);
        Refused(await Matching(m => m.PostCost(id, free[1].Line.Id, new() { Kind = FinanceBankCostKind.InterestReceived }, Books.Maker)), "FinanceLedger.BankCost");
        Good(await Matching(m => m.PostCost(id, free[1].Line.Id, new() { Kind = FinanceBankCostKind.Charge }, Books.Maker)));
        Good(await Matching(m => m.PostCost(id, free[3].Line.Id, new() { Kind = FinanceBankCostKind.InterestReceived }, Books.Maker)));
        Assert.Empty(await Free(id, bank));

        // On the day in between the books had the money and the bank did not, whatever is matched since.
        var between = await Report(id, bank, Ago(6));
        Assert.Equal((1_245m, 995m, 250m, 0m, true, (string)null), (between.LedgerBalance, between.StatementBalance, between.NotAtBank, between.NotInBooks, between.Agrees, between.Blocked));
        for (var days = 12; days >= 0; days--) Assert.True((await Report(id, bank, Ago(days))).Agrees, $"{days} days ago");
        Assert.Contains("No statement covers", (await Report(id, bank, Ago(1))).Blocked);

        Refused(await Signing(s => s.Prepare(id, bank, new() { AsOf = Ago(1) }, Books.Maker)), "FinanceLedger.Reconciliation");
        var sign = Good(await Signing(s => s.Prepare(id, bank, new() { AsOf = Ago(2) }, Books.Maker)));
        Refused(await Signing(s => s.Approve(id, sign, Books.Maker)), "FinanceLedger.OwnWork");
        Good(await Signing(s => s.Approve(id, sign, Books.Checker)));
        Refused(await Signing(s => s.Prepare(id, bank, new() { AsOf = Ago(3) }, Books.Maker)), "FinanceLedger.Signed");
        var match = Good(await Matching(m => m.Matches(id, bank, false, 1, 10, Books.Maker))).Data;
        Assert.Equal(4, match.Count);
        Refused(await Matching(m => m.Undo(id, match[0].Id, new() { Reason = "Wrong" }, Books.Maker)), "FinanceLedger.Signed");
        // An entry dated in the agreed time shows up as a change.
        await Say(New(id, FinanceEventType.MoneyIntroduced, "LATE", Ago(4), "Owner", "value", 7));
        Assert.True(Good(await Signing(s => s.List(id, bank, 1, 10, Books.Maker))).Data.Single().LedgerChanged);
        Good(await Signing(s => s.Reopen(id, sign, new() { Reason = "Late entry" }, Books.Checker)));
        Good(await Matching(m => m.Undo(id, match[0].Id, new() { Reason = "Wrong" }, Books.Maker)));
        Assert.Single(await Free(id, bank));
        Assert.Equal((1_247m, 1_247m), (Good(await Signing(s => s.Kept(id, sign, Books.Maker))).LedgerBalance, (await Report(id, bank, Ago(2))).StatementBalance));
    }

    protected async Task A_line_of_the_bank_confirms_payments_and_the_cash_position_shows_what_is_left()
    {
        var id = await Firm(); var bank = await Account(id);
        await Say(New(id, FinanceEventType.MoneyIntroduced, "OPEN", Ago(2), "Owner", "value", 1_000), Bill(id, "B-1", Ago(1), 300, due: Ago(1)), Bill(id, "B-2", Ago(1), 80, due: Today.AddDays(9)), Bill(id, "X-1", Ago(1), 50, party: "Another", due: Today.AddDays(200)),
            New(id, FinanceEventType.GoodsDelivered, "INV-1", Today, "Buyer", "sales", 400));
        var bills = await Bills(id);
        await Details(id, bills["B-1"].PartyId!.Value); await Details(id, bills["X-1"].PartyId!.Value, number: "444555666");
        var run = await Sent(id, Run(bank, (bills["B-1"].Id, 300), (bills["X-1"].Id, 20)));
        var cash = await Cash(id);
        var account = Assert.Single(cash.Accounts);
        Assert.Equal((1_000m, 320m, 680m, (decimal?)null), (account.LedgerBalance, account.PaymentsUnderWay, account.Available, account.StatementBalance));
        var dollars = Assert.Single(cash.Currencies);
        Assert.Equal((320m, 0m, 400m, 80m, 30m), (dollars.Weeks[0].OutInPayments, dollars.Weeks[0].OutDue, dollars.Weeks[0].In, dollars.Weeks[1].OutDue, dollars.LaterOut));
        Assert.Equal((FinanceCashPosition.Weeks, 1_000m), (dollars.Weeks.Count, dollars.Weeks[^1].Closing));

        // The bank books the whole file as one line.
        Good(await Statement(s => s.Import(id, bank, File(Csv + Line(Today, $"FILE PAY{run.Number:000000}", "", -320, 680)), Books.Maker)));
        var line = (await Free(id, bank)).Single(item => !item.Line.IsOpening);
        Assert.Equal((FinanceBankCandidateKind.PaymentRun, 2, true), (line.Candidates[0].Kind, line.Candidates[0].Ids.Count, line.IsCertain));
        Refused(await Pay(p => p.Confirm(id, new() { PaymentIds = [run.Lines[0].Id], StatementLineId = line.Line.Id }, Books.Maker)), "FinanceLedger.BankMatchAmount");
        Good(await Pay(p => p.Confirm(id, new() { PaymentIds = line.Candidates[0].Ids, StatementLineId = line.Line.Id }, Books.Maker)));
        Assert.True((await Free(id, bank)).Single().Line.IsOpening);
        Assert.Equal(680m, (await Cash(id)).Accounts[0].Available);
        var entry = (await Read(id, run.Id)).Lines[0].PaidEntryId!.Value;
        await using (var db = Books.Open()) Assert.Equal("FinanceLedger.PaymentEntry", (await FinanceBankBooks.ReversalRefused(db, entry)).Code);
        await Agrees(id, Ago(1), Today);
    }

    private async Task<FinanceCashPositionDto> Cash(Guid id) { await using var db = Books.Open(); return Good(await new FinanceCashPosition(db, new(db)).Get(id, Books.Maker)); }

    /// <summary>Every step, with the one key it needs. Holding all the other ledger keys is not enough, and neither is holding it without access to the company.</summary>
    protected async Task Each_bank_step_needs_its_own_key_and_membership()
    {
        var id = await Firm(); var none = Guid.NewGuid();
        FinanceReasonRequest why = new() { Reason = "X" }; FinanceDecisionRequest no = new() { Reason = "X" };
        var steps = new Dictionary<string, Func<Guid, Task<Result>>>
        {
            [PermissionKeys.CanCreateFinanceBankAccount] = async who => await Bank(b => b.Create(id, new(), who)),
            [PermissionKeys.CanEditFinanceBankAccountLimits] = async who => await Bank(b => b.AskLimits(id, none, new(), who)),
            [PermissionKeys.CanApproveFinanceBankAccount] = async who => await Bank(b => b.Decide(id, none, FinanceDecision.Approved, null, who)),
            [PermissionKeys.CanRejectFinanceBankAccount] = async who => await Bank(b => b.Decide(id, none, FinanceDecision.Rejected, no, who)),
            [PermissionKeys.CanCloseFinanceBankAccount] = async who => await Bank(b => b.Close(id, none, new(), who)),
            [PermissionKeys.CanCreateFinancePartyBankDetail] = async who => await Detail(d => d.Create(id, new(), who)),
            [PermissionKeys.CanApproveFinancePartyBankDetail] = async who => await Detail(d => d.Approve(id, none, new(), who)),
            [PermissionKeys.CanRejectFinancePartyBankDetail] = async who => await Detail(d => d.Reject(id, none, no, who)),
            [PermissionKeys.CanEndFinancePartyBankDetail] = async who => await Detail(d => d.End(id, none, why, who)),
            [PermissionKeys.CanCreateFinancePaymentRun] = async who => await Runs(r => r.Create(id, new(), who)),
            [PermissionKeys.CanApproveFinancePaymentRun] = async who => await Runs(r => r.Approve(id, none, new(), who)),
            [PermissionKeys.CanRejectFinancePaymentRun] = async who => await Runs(r => r.Reject(id, none, no, who)),
            [PermissionKeys.CanHoldFinancePayment] = async who => await Runs(r => r.Hold(id, new(), who)),
            [PermissionKeys.CanReleaseFinancePaymentHold] = async who => await Runs(r => r.Release(id, none, why, who)),
            [PermissionKeys.CanExportFinancePaymentFile] = async who => await Pay(p => p.MakeFile(id, none, new(), who)),
            [PermissionKeys.CanSendFinancePayment] = async who => await Pay(p => p.Send(id, none, new(), who)),
            [PermissionKeys.CanConfirmFinancePaymentPaid] = async who => await Pay(p => p.Confirm(id, new(), who)),
            [PermissionKeys.CanRecordFinancePaymentFailure] = async who => await Pay(p => p.Fail(id, none, why, who)),
            [PermissionKeys.CanRecordFinancePaymentReturn] = async who => await Pay(p => p.Return(id, none, new() { Reason = "X" }, who)),
            [PermissionKeys.CanRecordFinanceReceipt] = async who => await Receipt(r => r.Record(id, new(), who)),
            [PermissionKeys.CanRecordFinanceReceiptReturn] = async who => await Receipt(r => r.Return(id, none, new() { Reason = "X" }, who)),
            [PermissionKeys.CanRecordFinanceBankTransfer] = async who => await Receipt(r => r.Transfer(id, new(), who)),
            [PermissionKeys.CanImportFinanceBankStatement] = async who => await Statement(s => s.Import(id, none, new(), who)),
            [PermissionKeys.CanMatchFinanceBankLine] = async who => await Matching(m => m.Match(id, none, new(), who)),
            [PermissionKeys.CanUndoFinanceBankMatch] = async who => await Matching(m => m.Undo(id, none, why, who)),
            [PermissionKeys.CanPostFinanceBankCharge] = async who => await Matching(m => m.PostCost(id, none, new(), who)),
            [PermissionKeys.CanExplainFinanceBankLine] = async who => await Matching(m => m.Explain(id, none, why, who)),
            [PermissionKeys.CanPrepareFinanceBankReconciliation] = async who => await Signing(s => s.Prepare(id, none, new(), who)),
            [PermissionKeys.CanApproveFinanceBankReconciliation] = async who => await Signing(s => s.Approve(id, none, who)),
            [PermissionKeys.CanRejectFinanceBankReconciliation] = async who => await Signing(s => s.Reject(id, none, no, who)),
            [PermissionKeys.CanReopenFinanceBankReconciliation] = async who => await Signing(s => s.Reopen(id, none, why, who)),
        };
        Assert.Equal(BankKeys.Where(key => !key.StartsWith("CanView")).Order(), steps.Keys.Order());
        foreach (var (key, step) in steps)
        {
            var (without, outside) = (await Books.Person(Keys.Where(other => other != key).ToArray()), await Books.Person(key));
            Good(await Books.Setup(s => s.SetMembers(id, new() { UserIds = [Books.Maker, Books.Checker, without] }, Books.Maker)));
            Assert.Equal((key, "FinanceLedger.Permission"), (key, (await step(without)).Errors[0].Code));
            Assert.Equal((key, "FinanceLedger.Company"), (key, (await step(outside)).Errors[0].Code));
            // With the key and the access it gets as far as looking at the request.
            Assert.DoesNotContain((await step(Books.Maker)).Errors[0].Code, new[] { "FinanceLedger.Permission", "FinanceLedger.Company" });
        }
        var stranger = await Books.Person(Keys);
        Refused(await Bank(b => b.List(id, stranger)), "FinanceLedger.Company");
        Refused(await Bank(b => b.Number(id, none, stranger)), "FinanceLedger.Company");
        Refused(await Detail(d => d.Number(id, none, stranger)), "FinanceLedger.Company");
        Refused(await Runs(r => r.List(id, null, false, 1, 10, stranger)), "FinanceLedger.Company");
        Refused(await Receipt(r => r.List(id, null, null, 1, 10, stranger)), "FinanceLedger.Company");
        Refused(await Signing(s => s.Report(id, none, Today, stranger)), "FinanceLedger.Company");
    }

    public static readonly string[] BankKeys = Keys.Where(key => key.Contains("FinanceBank") || key.Contains("FinanceReceipt") || key.Contains("FinanceCash") || key.Contains("PartyBankDetail") || key.Contains("FinancePayment") && key != PermissionKeys.CanAllocateFinancePayment).ToArray();
}

public class FinanceBankTests : FinanceBankRules, IAsyncLifetime
{
    private readonly DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    public Task InitializeAsync() { Books = new(options); return Books.Start(); }
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact] public Task Two_people() => Two_people_decide_a_bank_account_its_limits_and_where_a_supplier_is_paid();
    [Fact] public Task Payment() => A_payment_goes_from_open_bill_to_ledger_and_back();
    [Fact] public Task Other_currency() => A_bill_in_another_currency_is_paid_with_what_really_left_the_bank();
    [Fact] public Task Cheques() => Cheques_need_their_number_and_a_run_can_leave_payments_out();
    [Fact] public Task Receipts() => Money_from_customers_and_between_accounts_is_posted_once_and_can_go_back();
    [Fact] public Task Any_day() => Statements_follow_each_other_and_agree_with_the_ledger_on_any_day();
    [Fact] public Task Bank_line() => A_line_of_the_bank_confirms_payments_and_the_cash_position_shows_what_is_left();
    [Fact] public Task Keys_and_membership() => Each_bank_step_needs_its_own_key_and_membership();
}

/// <summary>The same rules on real PostgreSQL, and those only a real database can show.</summary>
public class FinanceBankPostgresTests(FinanceLedgerDatabase database) : FinanceBankRules, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }

    [FinanceLedgerPostgresFact] public Task Two_people() => Run(Two_people_decide_a_bank_account_its_limits_and_where_a_supplier_is_paid);
    [FinanceLedgerPostgresFact] public Task Payment() => Run(A_payment_goes_from_open_bill_to_ledger_and_back);
    [FinanceLedgerPostgresFact] public Task Other_currency() => Run(A_bill_in_another_currency_is_paid_with_what_really_left_the_bank);
    [FinanceLedgerPostgresFact] public Task Cheques() => Run(Cheques_need_their_number_and_a_run_can_leave_payments_out);
    [FinanceLedgerPostgresFact] public Task Receipts() => Run(Money_from_customers_and_between_accounts_is_posted_once_and_can_go_back);
    [FinanceLedgerPostgresFact] public Task Any_day() => Run(Statements_follow_each_other_and_agree_with_the_ledger_on_any_day);
    [FinanceLedgerPostgresFact] public Task Bank_line() => Run(A_line_of_the_bank_confirms_payments_and_the_cash_position_shows_what_is_left);
    [FinanceLedgerPostgresFact] public Task Keys_and_membership() => Run(Each_bank_step_needs_its_own_key_and_membership);

    [FinanceLedgerPostgresFact]
    public Task Many_people_at_once_never_pay_a_bill_or_bring_a_file_twice() => Run(async () =>
    {
        var id = await Firm(); var bank = await Account(id);
        await Say(Bill(id, "B-1", Today, 100));
        var bill = (await Bills(id))["B-1"]; await Details(id, bill.PartyId!.Value);
        // Twelve runs of 30 want a bill of 100: three fit.
        var runs = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Runs(r => r.Create(id, Run(bank, (bill.Id, 30)), Books.Maker))));
        Assert.Equal(3, runs.Count(item => item.IsSuccess));
        var run = runs.First(item => item.IsSuccess).Value;
        Assert.Single(await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Runs(r => r.Approve(id, run, new(), Books.Checker)))), item => item.IsSuccess);
        var files = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Pay(p => p.MakeFile(id, run, new(), Books.Maker))));
        Assert.Single(files.Select(item => Good(item).Hash).Distinct());
        var payment = (await Read(id, run)).Lines[0].Id;
        var confirmed = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Confirm(id, payment)));
        Assert.Single(confirmed, item => item.IsSuccess);
        Assert.Equal(-30m, (await Books.Balances(id, Today))["Bank"]);
        Assert.Single(await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Pay(p => p.Return(id, payment, new() { Date = Today, Reason = "Back" }, Books.Maker)))), item => item.IsSuccess);
        Assert.False((await Books.Balances(id, Today)).ContainsKey("Bank"));

        var text = Csv + Line(Today, "Fee", "", -5, 95) + Line(Today, "Fee", "", -5, 90);
        Assert.Single(await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Statement(s => s.Import(id, bank, File(text), Books.Maker)))), item => item.IsSuccess);
        var fee = (await Free(id, bank)).First(item => !item.Line.IsOpening).Line.Id;
        Assert.Single(await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Matching(m => m.PostCost(id, fee, new(), Books.Maker)))), item => item.IsSuccess);
        Assert.Equal(5m, (await Books.Balances(id, Today))["Bank charges"]);
        var receipt = new CreateFinanceReceiptRequest { RequestId = Guid.NewGuid(), BankAccountId = bank, PartyId = bill.PartyId!.Value, Date = Today, Amount = 9, Reference = "R" };
        Assert.Single((await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Receipt(r => r.Record(id, receipt, Books.Maker))))).Select(item => Good(item)).Distinct());
        await Agrees(id, Today);
    });

    [FinanceLedgerPostgresFact]
    public Task A_refused_step_leaves_nothing_behind() => Run(async () =>
    {
        var id = await Firm(); var bank = await Account(id, "Cedi bank", currency: Books.Cedi);
        await Books.Rate(12m, Ago(1), id);
        await Say(Bill(id, "C-1", Today, 120, Books.Cedi));
        var bill = (await Bills(id))["C-1"]; await Details(id, bill.PartyId!.Value, Books.Cedi);
        var payment = (await Sent(id, Run(bank, (bill.Id, 120)))).Lines[0].Id;
        // Without its month the payment cannot be posted, and it stays with the bank until it can.
        async Task Month(int status) { await using var db = database.Open(); await db.Database.ExecuteSqlInterpolatedAsync($"""UPDATE "FinancePeriods" SET "Status" = {status} WHERE "CompanyId" = {id} AND "StartDate" <= {Today} AND "EndDate" >= {Today}"""); }
        await Month(1);
        Refused(await Confirm(id, payment), "FinanceLedger.PeriodClosed");
        await using (var db = database.Open()) Assert.False(await db.FinanceEvents.AnyAsync(item => item.CompanyId == id && item.Type == FinanceEventType.SupplierPaid));
        await Month(0);
        Good(await Confirm(id, payment));
    });

    [FinanceLedgerPostgresFact]
    public Task Direct_sql_cannot_get_around_the_rules() => Run(async () =>
    {
        var id = await Firm(); var bank = await Account(id);
        await Say(New(id, FinanceEventType.MoneyIntroduced, "OPEN", Today, "Owner", "value", 1_000), Bill(id, "B-1", Today, 100), Bill(id, "B-2", Today, 100));
        var bills = await Bills(id); var party = bills["B-1"].PartyId!.Value; await Details(id, party);
        var waiting = Good(await Runs(r => r.Create(id, Run(bank, (bills["B-2"].Id, 100)), Books.Maker)));
        var run = await Sent(id, Run(bank, (bills["B-1"].Id, 60)));
        var payment = run.Lines[0].Id;
        async Task Stopped(string sql)
        {
            await using var db = database.Open(); await using var transaction = await db.Database.BeginTransactionAsync();
            var error = await Record.ExceptionAsync(async () => { Assert.NotEqual(0, await db.Database.ExecuteSqlRawAsync(sql)); await transaction.CommitAsync(); });
            Assert.True(error is PostgresException { SqlState: "FL001" }, $"{sql}\n{error?.Message ?? "It was accepted."}");
        }
        await Stopped($"""UPDATE "FinanceBankAccounts" SET "AccountNumber" = '1' WHERE "Id" = '{bank}'""");
        await Stopped($"""UPDATE "FinanceBankAccounts" SET "PaymentLimit" = 999999 WHERE "Id" = '{bank}'""");
        await Stopped($"""UPDATE "FinancePartyBankDetails" SET "AccountNumber" = '1' WHERE "PartyId" = '{party}'""");
        await Stopped($"""UPDATE "FinancePaymentRuns" SET "Status" = 1, "DecidedAt" = now(), "DecidedById" = "CreatedById" WHERE "Id" = '{waiting}'""");
        await Stopped($"""UPDATE "FinancePayments" SET "Status" = 3 WHERE "RunId" = '{waiting}'""");
        await Stopped($"""UPDATE "FinancePayments" SET "Status" = 2 WHERE "RunId" = '{waiting}'""");
        await Stopped($"""UPDATE "FinancePayments" SET "Amount" = 1 WHERE "Id" = '{payment}'""");
        await Stopped($"""UPDATE "FinancePayments" SET "Status" = 4, "PaidOn" = now(), "BankAmount" = 60 WHERE "Id" = '{payment}'""");
        await Stopped($"""UPDATE "FinancePaymentItems" SET "Amount" = 1 WHERE "PaymentId" = '{payment}'""");
        await Stopped($"""DELETE FROM "FinancePaymentItems" WHERE "PaymentId" = '{payment}'""");
        await Stopped("""TRUNCATE "FinancePayments" CASCADE""");
        // Another 41 of a bill of 100 that already gives 60.
        var (newRun, newPayment) = (Guid.NewGuid(), Guid.NewGuid());
        string More(decimal amount) => FormattableString.Invariant($"""
            INSERT INTO "FinancePaymentRuns" ("Id", "CompanyId", "RequestId", "Number", "BankAccountId", "PayDate", "Method", "Status", "CreatedAt", "CreatedById") VALUES ('{newRun}', '{id}', gen_random_uuid(), 99, '{bank}', now(), 0, 0, now(), '{Books.Maker}');
            INSERT INTO "FinancePayments" ("Id", "CompanyId", "RunId", "Order", "Number", "PartyId", "AccountId", "CurrencyId", "Amount", "BankDetailId", "Status")
                SELECT '{newPayment}', '{id}', '{newRun}', 1, 'PAY-X', "PartyId", "AccountId", "CurrencyId", {amount}, "BankDetailId", 0 FROM "FinancePayments" WHERE "Id" = '{payment}';
            INSERT INTO "FinancePaymentItems" ("Id", "CompanyId", "PaymentId", "EntryLineId", "Amount") VALUES (gen_random_uuid(), '{id}', '{newPayment}', '{bills["B-1"].Id}', {amount});
            """);
        await Stopped(More(41));
        await using (var db = database.Open()) { await using var transaction = await db.Database.BeginTransactionAsync(); await db.Database.ExecuteSqlRawAsync(More(40)); await db.Database.ExecuteSqlRawAsync("SET CONSTRAINTS ALL IMMEDIATE"); }

        Good(await Confirm(id, payment));
        var entry = (await Read(id, run.Id)).Lines[0].PaidEntryId;
        await Stopped($"""
            INSERT INTO "FinanceEntries" ("Id", "CompanyId", "RequestId", "Date", "PeriodId", "Reason", "Status", "ReversesEntryId", "CreatedAt", "CreatedById")
                SELECT gen_random_uuid(), "CompanyId", gen_random_uuid(), "Date", "PeriodId", 'By hand', 0, "Id", now(), "CreatedById" FROM "FinanceEntries" WHERE "Id" = '{entry}'
            """);
        await Stopped($"""UPDATE "FinancePayments" SET "BankAmount" = 1 WHERE "Id" = '{payment}'""");
        await Stopped($"""UPDATE "FinancePayments" SET "Status" = 6, "ReturnedOn" = now() WHERE "Id" = '{payment}'""");
        await Stopped($"""UPDATE "FinanceEvents" SET "BankAccountId" = NULL WHERE "CompanyId" = '{id}' AND "BankAccountId" IS NOT NULL""");
        await Stopped($"""
            INSERT INTO "FinanceReceipts" ("Id", "CompanyId", "RequestId", "BankAccountId", "PartyId", "Date", "Method", "Amount", "Reference", "EventId", "CreatedAt", "CreatedById")
                SELECT gen_random_uuid(), '{id}', gen_random_uuid(), '{bank}', '{party}', now(), 0, 60, 'R', "PaidEventId", now(), '{Books.Maker}' FROM "FinancePayments" WHERE "Id" = '{payment}'
            """);

        var statement = Good(await Statement(s => s.Import(id, bank, File(Csv + Line(Today, "Paid out", run.Lines[0].Number, -60, 940) + Line(Today, "Fee", "", -5, 935)), Books.Maker)));
        await Stopped($"""UPDATE "FinanceBankStatementLines" SET "Amount" = 1 WHERE "StatementId" = '{statement}'""");
        await Stopped($"""UPDATE "FinanceBankStatements" SET "Closing" = 1 WHERE "Id" = '{statement}'""");
        await Stopped($"""
            INSERT INTO "FinanceBankStatements" ("Id", "CompanyId", "BankAccountId", "FileName", "Format", "Hash", "Content", "FromDate", "ToDate", "Opening", "Closing", "NewLines", "KnownLines", "CreatedAt", "CreatedById")
                SELECT gen_random_uuid(), "CompanyId", "BankAccountId", 'other', 0, 'other', 'other', "FromDate", "ToDate", "Opening", 1, 0, 0, now(), "CreatedById" FROM "FinanceBankStatements" WHERE "Id" = '{statement}'
            """);
        var free = await Free(id, bank);
        var (paid, fee) = (free.Single(item => item.Line.Amount == -60), free.Single(item => item.Line.Amount == -5));
        Assert.True(paid.IsCertain);
        var match = Guid.NewGuid();
        await Stopped($"""
            INSERT INTO "FinanceBankMatches" ("Id", "CompanyId", "BankAccountId", "RequestId", "Kind", "LineCount", "CreatedAt", "CreatedById") VALUES ('{match}', '{id}', '{bank}', gen_random_uuid(), 0, 2, now(), '{Books.Maker}');
            INSERT INTO "FinanceBankMatchLines" ("Id", "CompanyId", "MatchId", "StatementLineId", "EntryLineId", "Amount", "IsLive") VALUES (gen_random_uuid(), '{id}', '{match}', '{fee.Line.Id}', NULL, -5, true), (gen_random_uuid(), '{id}', '{match}', NULL, '{paid.Candidates[0].Ids[0]}', -60, true);
            """);
        Good(await Matching(m => m.Accept(id, bank, new() { StatementLineIds = [paid.Line.Id] }, Books.Maker)));
        await Stopped($"""UPDATE "FinanceBankMatchLines" SET "IsLive" = false WHERE "StatementLineId" = '{paid.Line.Id}'""");
        Good(await Matching(m => m.PostCost(id, fee.Line.Id, new(), Books.Maker)));
        Good(await Matching(m => m.Explain(id, free.Single(item => item.Line.IsOpening).Line.Id, new() { Reason = "Opening entry checked by hand" }, Books.Maker)));
        var sign = Good(await Signing(s => s.Prepare(id, bank, new() { AsOf = Today }, Books.Maker)));
        await Stopped($"""UPDATE "FinanceBankReconciliations" SET "Status" = 1, "DecidedAt" = now(), "DecidedById" = "CreatedById" WHERE "Id" = '{sign}'""");
        await Stopped($"""UPDATE "FinanceBankReconciliations" SET "LedgerBalance" = 1 WHERE "Id" = '{sign}'""");
        Good(await Signing(s => s.Approve(id, sign, Books.Checker)));
        await Stopped($"""UPDATE "FinanceBankReconciliations" SET "Status" = 2 WHERE "Id" = '{sign}'""");
        // Everything stopped above left the books as they were.
        await Agrees(id, Today);
    });

    [FinanceLedgerPostgresFact]
    public Task Resetting_a_practice_company_removes_its_payments_and_keeps_its_bank_accounts() => Run(async () =>
    {
        var id = await Firm(); var bank = await Account(id);
        await Say(Bill(id, "B-1", Today, 100));
        var bill = (await Bills(id))["B-1"]; await Details(id, bill.PartyId!.Value);
        var added = await Books.Party("Added by hand", company: id); await Details(id, added, number: "888777666");
        var payment = (await Sent(id, Run(bank, (bill.Id, 100)))).Lines[0].Id;
        Good(await Runs(r => r.Hold(id, new() { PartyId = bill.PartyId!.Value, Reason = "Stop" }, Books.Maker)));
        Good(await Statement(s => s.Import(id, bank, File(Csv + Line(Today, "Paid", "", -100, 0)), Books.Maker)));
        Good(await Pay(async p => await p.Confirm(id, new() { PaymentIds = [payment], StatementLineId = (await Free(id, bank)).Single(item => !item.Line.IsOpening).Line.Id }, Books.Maker)));
        Good(await Matching(async m => await m.Explain(id, (await Free(id, bank)).Single().Line.Id, new() { Reason = "Opening" }, Books.Maker)));
        Good(await Signing(s => s.Prepare(id, bank, new() { AsOf = Today }, Books.Maker)));
        Good(await Practice(p => p.Reset(id, Books.Maker)));
        await using var db = database.Open();
        Assert.Equal((0, 0, 0, 0), (await db.FinancePaymentRuns.CountAsync(item => item.CompanyId == id), await db.FinanceBankStatements.CountAsync(item => item.CompanyId == id), await db.FinanceBankReconciliations.CountAsync(item => item.CompanyId == id), await db.FinancePaymentHolds.CountAsync(item => item.CompanyId == id)));
        Assert.Equal((1, added), (await db.FinanceBankAccounts.CountAsync(item => item.CompanyId == id), Assert.Single(await db.FinancePartyBankDetails.Where(item => item.CompanyId == id).Select(item => item.PartyId).ToListAsync())));
    });
}
