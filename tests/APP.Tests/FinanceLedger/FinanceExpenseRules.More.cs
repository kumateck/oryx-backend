using DOMAIN.Entities.Employees;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.Notifications;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;
using Kind = DOMAIN.Entities.FinanceLedger.FinanceExpenseKind;
using Status = DOMAIN.Entities.FinanceLedger.FinanceExpenseStatus;
using Warning = DOMAIN.Entities.FinanceLedger.FinanceExpenseWarningCode;

namespace APP.Tests.FinanceLedger;

public abstract partial class FinanceExpenseRules
{
    // ---- Claims ----

    protected async Task A_claim_is_a_draft_that_only_its_maker_changes_and_sends()
    {
        var site = await Ready();
        var request = Ask(null, Cost(site, "Hotel", 80, Day(3, 2), Books.Dollar), Cost(site, "Hotel", 20, Day(3, 3), Books.Dollar)); request.Lines[1].NoReceiptReason = null;
        var claim = Good(await Send(site, Kind.Claim, request));
        // The same form sent twice is one claim.
        Assert.Equal(claim, Good(await Send(site, Kind.Claim, request)));
        Refused(await Views(v => v.Document(site.Id, claim, Every, null, Now, Books.Checker)), "FinanceLedger.Expense");
        Assert.Empty(Good(await Views(v => v.List(site.Id, Every, null, null, null, null, 1, 20, Books.Checker))).Data);
        Refused(await Do(e => e.Submit(site.Id, claim, Books.Maker)), "FinanceLedger.Receipt");
        Refused(await Do(e => e.Submit(site.Id, claim, Books.Checker)), "FinanceLedger.Expense");
        request.Lines = [Cost(site, "Hotel", 70, Day(3, 2), Books.Dollar)]; request.Title = "Corrected";
        Refused(await Do(e => e.Edit(site.Id, claim, request, Now, Books.Checker)), "FinanceLedger.Expense");
        Good(await Do(e => e.Edit(site.Id, claim, request, Now, Books.Maker)));
        Refused(await Do(e => e.Edit(site.Id, claim, request, Now, Books.Maker)), "FinanceLedger.Changed");
        Refused(await Do(e => e.Approve(site.Id, claim, Every, new(), Now, Books.Checker)), "FinanceLedger.Decided");
        Good(await Do(e => e.Submit(site.Id, claim, Books.Maker)));
        var sent = await See(site, claim, Books.Maker);
        Assert.Equal(("EXP-0001", "Corrected", Status.Submitted, 70m, Day(3, 2), true, true), (sent.Number, sent.Title, sent.Status, Assert.Single(sent.Lines).Amount, sent.Date, sent.IsMine, sent.IsOwnWork));
        request.Version = sent.Version;
        Refused(await Do(e => e.Edit(site.Id, claim, request, Now, Books.Maker)), "FinanceLedger.Expense");
        Refused(await Do(e => e.Reject(site.Id, claim, Every, new(), Books.Checker)), "FinanceLedger.Reason");
        // Another address does not find it.
        Refused(await Do(e => e.Reject(site.Id, claim, [Kind.ServiceBill], new() { Reason = "X" }, Books.Checker)), "FinanceLedger.Expense");
        Good(await Do(e => e.Reject(site.Id, claim, Every, new() { Reason = "Not for work" }, Books.Checker)));
        Refused(await Do(e => e.Withdraw(site.Id, claim, Books.Maker)), "FinanceLedger.Decided");

        var other = await Claim(site, Ask(null, Cost(site, "Hotel", 5, Day(3, 4), Books.Dollar)));
        Refused(await Do(e => e.Withdraw(site.Id, other, Books.Checker)), "FinanceLedger.Expense");
        Good(await Do(e => e.Withdraw(site.Id, other, Books.Maker)));
        Refused(await Do(e => e.Approve(site.Id, other, Every, new(), Now, Books.Checker)), "FinanceLedger.Decided");
        await PostAll(); Assert.Empty(await Books.Balances(site.Id, End));
        foreach (var wrong in new[]
        {
            Ask(null), Ask(null, Cost(site, "Hotel", 0, Day(3, 2), Books.Dollar)), Ask(null, Cost(site, "Hotel", 1.005m, Day(3, 2), Books.Dollar)), Ask(null, Cost(site, "Hotel", 1, Now.AddDays(1), Books.Dollar)), Ask(null, Cost(site, "Hotel", 1, Day(3, 2), Guid.NewGuid())),
        }) Refused(await Send(site, Kind.Claim, wrong), "FinanceLedger.Expense");
    }

    protected async Task Nobody_approves_their_own_money_work_or_box()
    {
        var site = await Ready(); var checker = await Worker("Checker", Books.Checker); var third = await Books.Person(Keys);
        Good(await Books.Setup(s => s.SetMembers(site.Id, new() { UserIds = [Books.Maker, Books.Checker, third] }, Books.Maker)));
        var claim = await Claim(site, Ask(null, Cost(site, "Hotel", 80, Day(3, 2), Books.Dollar)));
        Refused(await Approve(site, claim, null, Books.Maker), "FinanceLedger.OwnWork");
        // The maker entered it, but the money goes to the checker.
        var request = Ask(null, Cost(site, "Hotel", 80, Day(3, 2), Books.Dollar)); request.EmployeeId = checker;
        var theirs = await Claim(site, request);
        Refused(await Approve(site, theirs), "FinanceLedger.OwnWork"); Good(await Approve(site, theirs, null, third));
        // Without the extra key a person enters only their own.
        var plain = await Books.Person([.. Keys.Where(key => key != PermissionKeys.CanEnterFinanceExpensesForOthers)]);
        Good(await Books.Setup(s => s.SetMembers(site.Id, new() { UserIds = [Books.Maker, Books.Checker, third, plain] }, Books.Maker)));
        request.RequestId = Guid.NewGuid(); Refused(await Send(site, Kind.Claim, request, plain), "FinanceLedger.Permission");
        request.EmployeeId = null; Refused(await Send(site, Kind.Claim, request, plain), "FinanceLedger.Expense");

        var box = await Box(site, 100, Books.Dollar, keeper: Books.Checker);
        var filled = Good(await Send(site, Kind.PettyCashTopUp, Money(Day(3, 1), 100, box)));
        Refused(await Approve(site, filled), "FinanceLedger.OwnWork"); Good(await Approve(site, filled, null, third));
        // Nobody hands an advance to themselves.
        var advance = Good(await Send(site, Kind.Advance, new() { RequestId = Guid.NewGuid(), Title = "Trip", Date = Day(3, 1), Amount = 10, CurrencyId = Books.Dollar, EmployeeId = checker }));
        Good(await Approve(site, advance, null, third));
        Refused(await Do(e => e.Pay(site.Id, advance, new() { Date = Day(3, 1) }, Now, Books.Checker)), "FinanceLedger.OwnWork");
        Refused(await Do(e => e.Pay(site.Id, advance, new() { Date = Day(2, 28) }, Now, third)), "FinanceLedger.Date");
        Refused(await Do(e => e.Pay(site.Id, claim, new() { Date = Day(3, 1) }, Now, third)), "FinanceLedger.Expense");
        Good(await Do(e => e.Pay(site.Id, advance, new() { Date = Day(3, 1) }, Now, third)));
        Refused(await Do(e => e.Pay(site.Id, advance, new() { Date = Day(3, 1) }, Now, third)), "FinanceLedger.Expense");
        Refused(await Do(e => e.Withdraw(site.Id, advance, Books.Maker)), "FinanceLedger.Decided");
        var unpaid = Good(await Send(site, Kind.Advance, new() { RequestId = Guid.NewGuid(), Title = "Trip", Date = Day(3, 1), Amount = 10, CurrencyId = Books.Dollar }));
        Good(await Approve(site, unpaid)); Good(await Do(e => e.Withdraw(site.Id, unpaid, Books.Maker)));
        Refused(await Do(e => e.Pay(site.Id, unpaid, new() { Date = Day(3, 1) }, Now, third)), "FinanceLedger.Expense");
    }

    /// <summary>Two people hand in one receipt. The approver sees it, needs an extra right and must say why.</summary>
    protected async Task A_receipt_claimed_twice_by_two_people_is_found()
    {
        var site = await Ready(); var other = await Worker("Second");
        async Task<Guid> Receipt(string print) { await using var db = Books.Open(); var file = new FinanceExpenseReceipt { Id = Guid.NewGuid(), CompanyId = site.Id, Name = "r.pdf", ContentType = "application/pdf", Size = 1, Fingerprint = print, CreatedAt = DateTime.UtcNow, CreatedById = Books.Maker }; db.Add(file); await db.SaveChangesAsync(); return file.Id; }
        SaveFinanceExpenseRequest With(Guid? receipt, decimal amount, DateOnly date, string shop = null, string number = null, Guid? person = null)
        {
            var request = Ask(null, Cost(site, "Hotel", amount, date, Books.Dollar)); request.EmployeeId = person;
            (request.Lines[0].ReceiptId, request.Lines[0].Merchant, request.Lines[0].ReceiptNumber, request.Lines[0].NoReceiptReason) = (receipt, shop, number, receipt is null ? "Lost" : null);
            return request;
        }
        await Claim(site, With(await Receipt("AA"), 40, Day(3, 2), "Inn", "77"));
        var copy = await Claim(site, With(await Receipt("AA"), 41, Day(3, 9), person: other));
        var found = (await See(site, copy)).Warnings.Single(item => item.Code == Warning.PossibleDuplicate);
        Assert.Equal((1, "It has the same receipt file as EXP-0001, line 1."), (found.Line, found.Detail));
        var number = (await See(site, await Claim(site, With(null, 9, Day(3, 10), "INN", "77", other)))).Warnings; Assert.Contains(number, item => item.Detail == "It has the same receipt number as EXP-0001, line 1.");
        var amount = (await See(site, await Claim(site, With(null, 40, Day(3, 2), person: other)))).Warnings; Assert.Contains(amount, item => item.Detail == "It has the same day and amount as EXP-0001, line 1.");
        Assert.Contains(amount, item => item.Code == Warning.NoReceipt);

        var plain = await Books.Person([.. Keys.Where(key => key != PermissionKeys.CanApproveFinanceExpenseException)]);
        Good(await Books.Setup(s => s.SetMembers(site.Id, new() { UserIds = [Books.Maker, Books.Checker, plain] }, Books.Maker)));
        Refused(await Approve(site, copy, null, plain), "FinanceLedger.Permission");
        var keys = (await See(site, copy)).Warnings.Select(item => item.Key).ToList();
        Refused(await Do(e => e.Approve(site.Id, copy, Every, new() { Reason = "Fine" }, Now, Books.Checker)), "FinanceLedger.Warnings");
        Refused(await Do(e => e.Approve(site.Id, copy, Every, new() { AcceptedWarnings = keys }, Now, Books.Checker)), "FinanceLedger.Reason");
        // A copy that came up after the approver looked stops the approval too.
        await Claim(site, With(await Receipt("AA"), 12, Day(3, 12)));
        Refused(await Do(e => e.Approve(site.Id, copy, Every, new() { Reason = "Fine", AcceptedWarnings = keys }, Now, Books.Checker)), "FinanceLedger.Warnings");
        Good(await Approve(site, copy));
        Assert.Contains("Line 1: It has the same receipt file as EXP-0001, line 1.", (await See(site, copy)).AcceptedWarnings);
        // Nobody can put the file of somebody else on a claim.
        Refused(await Send(site, Kind.Claim, With(await Receipt("BB"), 1, Day(3, 2)), Books.Checker), "FinanceLedger.Expense");
        await Worker("Checker", Books.Checker);
        Refused(await Send(site, Kind.Claim, With(await Receipt("BB"), 1, Day(3, 2)), Books.Checker), "FinanceLedger.Receipt");
    }

    protected async Task Limits_old_costs_and_advances_warn_the_approver()
    {
        var site = await Ready(); await Books.Rate(10m, Day(3, 1), site.Id);
        var hotel = Good(await Rules(s => s.Categories(site.Id, Now, Books.Maker))).Single(item => item.Name == "Hotel");
        SaveFinanceExpenseCategoryRequest limits = new() { Name = "Hotel", AccountId = hotel.AccountId, Version = hotel.Version };
        Good(await Rules(s => s.SaveCategory(site.Id, hotel.Id, limits, Books.Maker)));
        Refused(await Rules(s => s.SaveCategory(site.Id, hotel.Id, limits, Books.Maker)), "FinanceLedger.Changed");
        Refused(await Rules(s => s.SaveCategory(site.Id, null, limits, Books.Maker)), "FinanceLedger.ExpenseType");
        Good(await Decide(site.Id, s => s.Limits = [new() { Of = hotel.Id, One = 50, Month = 100 }]));
        foreach (var account in new[] { "Petty cash", "Suppliers", "Raw and packaging materials", "Cost of sales", "Property, plant and equipment at cost" })
            Refused(await Rules(s => s.SaveCategory(site.Id, null, new() { Name = account, AccountId = site.Accounts[account] }, Books.Maker)), "FinanceLedger.Account");
        async Task<List<(Warning, int?)>> Warns(Guid document) => (await See(site, document)).Warnings.Select(item => (item.Code, item.Line)).Where(item => item.Code is not (Warning.NoReceipt or Warning.OldCost)).ToList();
        // 501 cedis are 50.10 dollars; 1,000 cedis on a day without a rate cannot be compared.
        Assert.Equal([(Warning.AboveItemLimit, 1)], await Warns(await Claim(site, Ask(null, Cost(site, "Hotel", 501, Day(3, 2), Books.Cedi), Cost(site, "Hotel", 49, Day(3, 3), Books.Dollar)))));
        Assert.Equal([(Warning.AboveMonthLimit, null)], await Warns(await Claim(site, Ask(null, Cost(site, "Hotel", 1, Day(3, 31), Books.Dollar)))));
        Assert.Equal([(Warning.LimitNotChecked, 1)], await Warns(await Claim(site, Ask(null, Cost(site, "Hotel", 1_000, Day(5, 1), Books.Cedi)))));
        Assert.Empty(await Warns(await Claim(site, Ask(null, Cost(site, "Hotel", 50, Day(4, 1), Books.Dollar)))));

        Good(await Decide(site.Id, s => (s.ReceiptFrom, s.OldestDays, s.AdvanceDays, s.AdvanceLimit) = (20, 1, 10, 200)));
        var old = (await See(site, await Claim(site, Ask(null, Cost(site, "Training", 19.99m, Day(3, 2), Books.Dollar), Cost(site, "Training", 20, Day(3, 4), Books.Dollar))))).Warnings;
        Assert.Equal([Warning.NoReceipt, Warning.OldCost, Warning.OldCost], old.Select(item => item.Code)); Assert.Equal(2, old[0].Line);
        var first = Good(await Send(site, Kind.Advance, new() { RequestId = Guid.NewGuid(), Title = "Trip", Date = Day(3, 1), Amount = 2_000.10m, CurrencyId = Books.Cedi }));
        Assert.Equal([(Warning.AboveAdvanceLimit, null)], await Warns(first)); Assert.Equal(Day(3, 11), (await See(site, first)).DueDate);
        var second = Good(await Send(site, Kind.Advance, new() { RequestId = Guid.NewGuid(), Title = "Trip", Date = Day(3, 1), Amount = 5, CurrencyId = Books.Dollar }));
        Assert.Equal([(Warning.AdvanceStillOpen, null)], await Warns(second));
        Good(await Approve(site, first)); Good(await Do(e => e.Pay(site.Id, first, new() { Date = Day(3, 1) }, Now, Books.Checker))); await PostAll();
        Assert.Equal([(Warning.AdvanceLate, null)], await Warns(second));
    }

    protected async Task A_travel_allowance_counts_the_days_at_the_amount_of_that_time()
    {
        var site = await Ready();
        async Task<Guid> Rate(string place, decimal amount, DateOnly from, bool approve = true)
        {
            var id = Good(await Rules(s => s.CreateAllowance(site.Id, new() { Place = place, CurrencyId = Books.Dollar, DailyAmount = amount, FromDate = from }, Books.Maker)));
            if (approve) Good(await Rules(s => s.DecideAllowance(site.Id, id, FinanceDecision.Approved, null, Books.Checker)));
            return id;
        }
        var old = await Rate("Harbour Town", 30, Day(1, 1)); await Rate("harbour town", 41, Day(4, 1));
        var waiting = await Rate("Harbour Town", 99, Day(5, 1), approve: false);
        Refused(await Rules(s => s.DecideAllowance(site.Id, waiting, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        Refused(await Rules(s => s.CreateAllowance(site.Id, new() { Place = " HARBOUR TOWN ", CurrencyId = Books.Dollar, DailyAmount = 1, FromDate = Day(5, 1) }, Books.Maker)), "FinanceLedger.Place");
        SaveFinanceExpenseRequest Trip(DateOnly from, DateOnly to, decimal? days = null, Guid? rate = null) => Ask(null, new SaveFinanceExpenseLineRequest { CategoryId = site.Types["Travel allowance"], Description = "Trip", Date = from, ToDate = to, Days = days, AllowanceId = rate ?? old, Amount = 7_777 });
        var trip = await See(site, await Claim(site, Trip(Day(3, 10), Day(3, 12))));
        Assert.Equal((90m, 3m, "Harbour Town"), (trip.Lines[0].Amount, trip.Lines[0].Days!.Value, trip.Lines[0].Allowance));
        Assert.DoesNotContain(trip.Warnings, item => item.Code == Warning.NoReceipt);
        // The old rate was chosen, but the one of that time counts.
        Assert.Equal(61.5m, (await See(site, await Claim(site, Trip(Day(6, 1), Day(6, 2), 1.5m)))).Lines[0].Amount);
        Assert.Contains((await See(site, await Claim(site, Trip(Day(3, 12), Day(3, 13))))).Warnings, item => item.Code == Warning.AllowanceOverlaps);
        foreach (var wrong in new[] { Trip(Day(3, 10), Day(3, 9)), Trip(Day(3, 10), Day(3, 12), 3.5m), Trip(Day(3, 10), Day(3, 12), 0.3m), Trip(new(2025, 12, 1), new(2025, 12, 2)), Trip(Now, Now.AddDays(1)) })
            Refused(await Send(site, Kind.Claim, wrong), "FinanceLedger.Expense");
    }

    /// <summary>More is spent than was advanced, in two currencies. Bank payments pays the rest with fact 103, as the payments area will.</summary>
    protected async Task What_an_advance_did_not_cover_is_owed_and_paid_like_a_bill()
    {
        var site = await Ready(); foreach (var (day, rate) in new[] { (Day(1, 5), 10m), (Day(1, 20), 10m), (Day(2, 2), 8m) }) await Books.Rate(rate, day, site.Id);
        var advance = await Advance(site, 100, Books.Dollar, Day(1, 6));
        var request = Ask(null, Cost(site, "Hotel", 130, Day(1, 18), Books.Dollar), Cost(site, "Training", 400, Day(1, 19), Books.Cedi)); request.AdvanceId = advance;
        var claim = await Book(site, Kind.Claim, request, Day(1, 20));
        Assert.Equal((130m, 40m, 0m, -70m), (await Balance(site, "Administration"), await Balance(site, "Salaries and staff costs"), await Balance(site, "Advances to staff for expenses"), await Balance(site, "Owed to staff for expenses")));
        Assert.Equal((0m, false), ((await See(site, advance)).Open, (await See(site, claim)).Settled));
        FinanceEvent Pays(string key, decimal amount, Guid currency) => new()
        {
            CompanyId = site.Id, Type = FinanceEventType.StaffClaimPaid, SourceKey = key, EffectKey = key, Reference = key, Date = Day(2, 3), Description = "Paid", CreatedById = Books.Maker, PartyKey = $"employee:{site.Me}", PartyName = "Maker Tester",
            Amounts = [new() { Name = "paid", Amount = amount, CurrencyId = currency }], Settles = [For(FinanceExpenseDocument.Source(claim))],
        };
        await Say(Pays("PAY-1", 30, Books.Dollar)); Assert.False((await See(site, claim)).Settled);
        await Say(Pays("PAY-2", 400, Books.Cedi)); Assert.Null(await Why(site.Id, "PAY-2"));
        // 40 owed is paid with 50 dollars' worth of cedis.
        Assert.Equal((10m, 0m, true), (await Balance(site, "Exchange gains and losses"), await Balance(site, "Owed to staff for expenses"), (await See(site, claim)).Settled));
        await Proof(site, Day(1, 6), Day(1, 20), Day(2, 2), Day(2, 3));

        // It was paid, so the claim cannot be taken back on its own.
        Refused(await Books.Ledger(async l => await l.Reverse(site.Id, (await See(site, claim)).Entry.Id, new() { RequestId = Guid.NewGuid(), Date = Day(2, 4), Reason = "X" }, Books.Maker)), "FinanceLedger.Matched");
        var wrong = await Book(site, Kind.Claim, Ask(null, Cost(site, "Hotel", 11, Day(2, 3), Books.Dollar)), Day(2, 3));
        await TakeBack(site, (await See(site, wrong)).Entry.Id, Day(2, 5));
        Assert.Equal((Status.Reversed, 130m), ((await See(site, wrong)).Status, await Balance(site, "Administration")));
        await Proof(site, Day(2, 3), Day(2, 4), Day(2, 5));
    }

    // ---- Petty cash ----

    protected async Task A_petty_cash_box_never_holds_less_than_nothing_and_every_difference_is_explained()
    {
        var site = await Ready(); await Books.Rate(10m, Day(1, 5), site.Id); await Books.Rate(12.5m, Now.AddDays(-1), site.Id);
        var box = await Box(site, 1_000, Books.Cedi);
        Refused(await Send(site, Kind.PettyCashVoucher, In(Ask(Day(1, 6), Cost(site, "Hotel", 1, Day(1, 6), Books.Dollar)), box)), "FinanceLedger.PettyCash");
        Refused(await Send(site, Kind.PettyCashTopUp, Money(Day(1, 6), 1_000.01m, box)), "FinanceLedger.PettyCash");
        var top = Good(await Send(site, Kind.PettyCashTopUp, Money(Day(1, 6), 1_000, box)));
        Refused(await Send(site, Kind.PettyCashTopUp, Money(Day(1, 6), 1, box)), "FinanceLedger.PettyCash");
        Good(await Approve(site, top));
        Assert.Equal((0m, 1_000m, 1_000m), ((await Look(site, box)).InBooks, (await Look(site, box)).NotInBooks, (await Look(site, box)).InBox));
        await PostAll();
        Assert.Equal((1_000m, 100m, 0m), ((await Look(site, box)).InBooks, (await Look(site, box)).Ledger, (await Look(site, box)).NotInBooks));

        // The currency of the box counts, whatever the form says, and cash leaves at the rate it came in at.
        var spent = Good(await Send(site, Kind.PettyCashVoucher, In(Ask(Day(1, 15), Cost(site, "Office supplies", 30.55m, Day(1, 14), Books.Dollar), Cost(site, "Fuel and vehicles", 269.45m, Day(1, 14), Books.Dollar)), box)));
        Assert.Equal(700m, (await Look(site, box)).InBox); Refused(await Send(site, Kind.PettyCashVoucher, In(Ask(Day(1, 15), Cost(site, "Hotel", 700.01m, Day(1, 14), Books.Cedi)), box)), "FinanceLedger.PettyCash");
        Good(await Approve(site, spent)); await PostAll();
        Assert.Equal((3.06m, 26.94m, 70m), (await Balance(site, "Administration"), await Balance(site, "Selling and distribution"), (await Look(site, box)).Ledger));

        // Counted as expected: nobody needs to decide.
        var right = Good(await Send(site, Kind.PettyCashCount, Money(Now, 700, box))); Assert.Equal((Status.Approved, 700m, (string)null), ((await See(site, right)).Status, (await See(site, right)).Expected!.Value, (await See(site, right)).DecidedBy));
        var few = Good(await Send(site, Kind.PettyCashCount, Money(Now, 680, box)));
        Refused(await Send(site, Kind.PettyCashCount, Money(Now, 690, box)), "FinanceLedger.PettyCash");
        Refused(await Do(e => e.Approve(site.Id, few, Every, new(), Now, Books.Checker)), "FinanceLedger.Reason");
        Good(await Approve(site, few)); await PostAll();
        Assert.Equal((680m, 68m, 5.06m), ((await Look(site, box)).InBooks, (await Look(site, box)).Ledger, await Balance(site, "Administration")));
        await Book(site, Kind.PettyCashCount, Money(Now, 690, box));
        Assert.Equal((69m, 4.06m), ((await Look(site, box)).Ledger, await Balance(site, "Administration")));

        SaveFinancePettyCashBoxRequest closed = new() { Name = "Front desk", CurrencyId = Books.Cedi, FixedAmount = 1_000, KeeperId = Books.Maker, IsClosed = true };
        Refused(await Boxes(b => b.Save(site.Id, box, closed, Books.Maker)), "FinanceLedger.PettyCash");
        // To the bank at the rate of the day: 690 cedis are 55.20 there and 69.00 here.
        await Book(site, Kind.PettyCashBanking, Money(Now, 690, box));
        Assert.Equal((0m, 0m, -44.80m, 13.80m), ((await Look(site, box)).InBooks, (await Look(site, box)).Ledger, await Balance(site, "Bank"), await Balance(site, "Exchange gains and losses")));
        Good(await Boxes(b => b.Save(site.Id, box, closed, Books.Maker)));
        Refused(await Send(site, Kind.PettyCashTopUp, Money(Now, 1, box)), "FinanceLedger.Expense");
        await Proof(site, Day(1, 5), Day(1, 6), Day(1, 15), Now.AddDays(-1), Now);

        // A top-up cannot be taken back when the cash was spent since.
        Refused(await Books.Ledger(async l =>
        {
            var asked = await l.Reverse(site.Id, (await See(site, top)).Entry.Id, new() { RequestId = Guid.NewGuid(), Date = Now, Reason = "X" }, Books.Maker);
            return asked.IsFailure ? asked : await Books.Ledger(other => other.Approve(site.Id, asked.Value, Books.Checker));
        }), "FinanceLedger.PettyCash");
    }

    protected async Task Cash_must_be_in_the_box_on_the_day_it_is_spent()
    {
        var site = await Ready(); var box = await Box(site, 100, Books.Dollar);
        await Book(site, Kind.PettyCashTopUp, Money(Day(2, 10), 100, box));
        var early = await Book(site, Kind.PettyCashVoucher, In(Ask(Day(2, 9), Cost(site, "Hotel", 10, Day(2, 9), Books.Dollar)), box));
        Assert.Contains("On 9 February 2026 the petty cash box would hold less than nothing", (await See(site, early)).WaitReason);
        Assert.Equal((100m, -10m), ((await Look(site, box)).InBooks, (await Look(site, box)).NotInBooks));
        // An advance and a return through the box.
        var advance = await Advance(site, 40, Books.Dollar, Day(2, 11), box);
        Assert.Equal((60m, 40m), (await Balance(site, "Petty cash"), await Balance(site, "Advances to staff for expenses")));
        await Book(site, Kind.AdvanceReturn, Money(Day(2, 12), 15, box, advance));
        Assert.Equal((75m, 25m, -100m), (await Balance(site, "Petty cash"), await Balance(site, "Advances to staff for expenses"), await Balance(site, "Bank")));
        await Proof(site, Day(2, 9), Day(2, 10), Day(2, 11), Day(2, 12));
    }

    // ---- Bills and prepaid costs ----

    protected async Task A_bill_is_entered_once_and_owed_to_its_supplier()
    {
        var site = await Ready();
        var bill = await Bill(site, " S-7 ", Day(4, 1), Books.Dollar, Cost(site, "Rent", 60, Day(4, 1), Books.Dollar), Cost(site, "Training", 40, Day(4, 1), Books.Dollar)); bill.Lines[0].NoReceiptReason = null;
        var made = Good(await Send(site, Kind.ServiceBill, bill));
        Assert.Equal((Status.Submitted, Day(4, 15), "S-7", "Service Seller"), ((await See(site, made)).Status, (await See(site, made)).DueDate!.Value, (await See(site, made)).Document, (await See(site, made)).Who));
        Refused(await Send(site, Kind.ServiceBill, await Bill(site, "s-7", Day(4, 2), Books.Dollar, Cost(site, "Rent", 1, Day(4, 1), Books.Dollar))), "FinanceLedger.Expense");
        Good(await Approve(site, made)); await PostAll();
        var owed = Assert.Single(await Items(site.Id, FinanceItemArea.Suppliers)); Assert.Equal(("S-7", 100m, Day(4, 15), "Service Seller"), (owed.Document, owed.Open, owed.DueDate!.Value, owed.Party));
        await TakeBack(site, (await See(site, made)).Entry.Id, Day(4, 3));
        Good(await Send(site, Kind.ServiceBill, await Bill(site, "S-7", Day(4, 4), Books.Dollar, Cost(site, "Rent", 61, Day(4, 1), Books.Dollar))));
        await Proof(site, Day(4, 1), Day(4, 2), Day(4, 3));
    }

    private protected async Task<(Site Site, Guid Bill, Guid Item)> Insured(decimal amount = 1_000, int months = 3)
    {
        var site = await Ready();
        var request = await Bill(site, "I-1", Day(1, 10), Books.Dollar, Cost(site, "Insurance", amount, Day(1, 10), Books.Dollar), Cost(site, "Rent", 50, Day(1, 10), Books.Dollar));
        (request.Lines[0].SpreadMonths, request.Lines[0].SpreadFrom) = (months, Day(1, 25));
        var bill = await Book(site, Kind.ServiceBill, request);
        return (site, bill, Assert.Single(await Ahead(site)).Id);
    }

    private protected async Task<int> Months(DateOnly today) { var before = await Released(); await Prepaid(p => p.Release(today)); await PostAll(); return await Released() - before; }
    private protected SaveFinanceExpenseRequest Stop(Guid item, DateOnly date) => new() { RequestId = Guid.NewGuid(), Title = "The contract ended", Date = date, PrepaidId = item };

    protected async Task A_cost_paid_ahead_becomes_an_expense_month_by_month_to_the_last_cent()
    {
        var (site, bill, item) = await Insured();
        Assert.Equal((1_000m, 50m), (await Balance(site, "Costs paid ahead"), await Balance(site, "Administration")));
        Assert.Equal(0, await Months(Day(1, 30))); Assert.Equal(1, await Months(Day(1, 31))); Assert.Equal(0, await Months(Day(1, 31)));
        Assert.Equal(666.67m, await Balance(site, "Costs paid ahead", Day(1, 31)));
        Assert.Equal(2, await Months(Day(6, 1))); Assert.Equal(0, await Months(Day(7, 1)));
        Assert.Equal((333.33m, 0m, 1_050m), (await Balance(site, "Costs paid ahead", Day(3, 30)), await Balance(site, "Costs paid ahead"), await Balance(site, "Administration")));
        Assert.Empty(Good(await Prepaid(p => p.List(site.Id, End, false, 1, 20, Books.Maker))).Data);
        Assert.Equal((1_000m, 333.33m, 666.67m), ((await Ahead(site, Day(2, 27)))[0].Total, (await Ahead(site, Day(2, 27)))[0].Used, (await Ahead(site, Day(2, 27)))[0].Left));
        Refused(await Send(site, Kind.PrepaidEnd, Stop(item, Day(4, 2))), "FinanceLedger.Expense");
        Refused(await Books.Ledger(async l => await l.Reverse(site.Id, (await See(site, bill)).Entry.Id, new() { RequestId = Guid.NewGuid(), Date = Day(4, 5), Reason = "X" }, Books.Maker)), "FinanceLedger.ExpenseUsed");
        await Proof(site, Day(1, 9), Day(1, 10), Day(1, 31), Day(2, 28), Day(3, 31), End);
        // A bill that came after its first months: they are dated on the bill, not before it.
        var late = await Bill(site, "I-2", Day(6, 15), Books.Dollar, Cost(site, "Insurance", 120, Day(6, 15), Books.Dollar)); (late.Lines[0].SpreadMonths, late.Lines[0].SpreadFrom) = (12, Day(4, 1));
        await Book(site, Kind.ServiceBill, late); Assert.Equal(3, await Months(Day(6, 30)));
        Assert.Equal((100m, 90m), (await Balance(site, "Costs paid ahead", Day(6, 15)), await Balance(site, "Costs paid ahead", Day(6, 30)))); await Proof(site, Day(6, 15), Day(6, 30));
    }

    protected async Task Undoing_the_end_of_a_prepaid_cost_starts_its_months_again()
    {
        var (site, _, item) = await Insured(); await Months(Day(1, 31));
        Refused(await Send(site, Kind.PrepaidEnd, Stop(item, Day(1, 30))), "FinanceLedger.Expense");
        var end = await Book(site, Kind.PrepaidEnd, Stop(item, Day(2, 10)));
        Assert.Equal((0m, 1_050m, true), (await Balance(site, "Costs paid ahead"), await Balance(site, "Administration"), (await Ahead(site))[0].IsStopped));
        Assert.Equal(0, await Months(Day(3, 1)));
        await TakeBack(site, (await See(site, end)).Entry.Id, Day(2, 12));
        Assert.Equal((666.67m, false), ((await Ahead(site))[0].Left, (await Ahead(site))[0].IsStopped));
        Assert.Equal(2, await Months(Day(3, 31))); Assert.Equal(0m, await Balance(site, "Costs paid ahead"));
        await Proof(site, Day(1, 31), Day(2, 10), Day(2, 11), Day(2, 12), Day(2, 28), Day(3, 31));
    }

    /// <summary>A month that was taken back stops the plan, and nothing is left behind for ever: the rest can still be ended.</summary>
    protected async Task A_month_that_is_taken_back_stops_the_plan_and_the_rest_can_be_ended()
    {
        var (site, bill, item) = await Insured(); await Months(Day(2, 28));
        async Task<Guid> Entry(int month) { await using var db = Books.Open(); var key = FinancePrepaidCost.Source(item, month); return await db.FinanceEntries.Where(entry => entry.Event.SourceKey == key).Select(entry => entry.Id).SingleAsync(); }
        Refused(await Books.Ledger(async l => await l.Reverse(site.Id, await Entry(1), new() { RequestId = Guid.NewGuid(), Date = Day(3, 1), Reason = "X" }, Books.Maker)), "FinanceLedger.ExpenseUsed");
        await TakeBack(site, await Entry(2), Day(3, 1));
        Assert.Equal((666.67m, true), ((await Ahead(site))[0].Left, (await Ahead(site))[0].IsStopped)); Assert.Equal(0, await Months(Day(4, 1)));
        var end = await Book(site, Kind.PrepaidEnd, Stop(item, Day(3, 2))); Assert.Equal(0m, await Balance(site, "Costs paid ahead"));
        // A month was taken back before, so taking back the end does not start them again.
        await TakeBack(site, (await See(site, end)).Entry.Id, Day(3, 3));
        Assert.True((await Ahead(site))[0].IsStopped); Assert.Equal(0, await Months(Day(4, 1)));
        await TakeBack(site, await Entry(1), Day(3, 4)); await TakeBack(site, (await See(site, bill)).Entry.Id, Day(3, 5));
        Assert.Empty(await Books.Balances(site.Id, End)); await Proof(site, Day(2, 28), Day(3, 1), Day(3, 2), Day(3, 3), Day(3, 4), Day(3, 5));
    }

    // ---- What a company decides itself ----

    /// <summary>Changes the rules that count from a day on, or from the start of the year, and has the other person approve them.</summary>
    private protected async Task<Result<Guid>> Decide(Guid company, Action<FinanceExpenseSettingsDto> change, DateOnly? from = null)
    {
        var asked = await Wish(company, change, from ?? Day(1, 1));
        return asked.IsFailure ? asked : await Rules(s => s.DecideSettings(company, asked.Value, FinanceDecision.Approved, null, from ?? Day(1, 1), Books.Checker));
    }

    private Task<Result<Guid>> Wish(Guid company, Action<FinanceExpenseSettingsDto> change, DateOnly from, DateOnly? today = null) => Rules(async s =>
    {
        var rules = Good(await s.Settings(company, EndOfTime, Books.Maker)); var kept = rules.InUse;
        (kept.BasedOn, kept.FromDate) = (kept.Id == Guid.Empty ? null : kept.Id, from); change(kept);
        return await s.AskForSettings(company, kept, today ?? from, Books.Maker);
    });

    private static readonly DateOnly EndOfTime = new(2100, 12, 31);

    protected async Task Rules_change_with_a_second_person_and_count_from_their_day()
    {
        var site = await Ready(); var hotel = site.Types["Hotel"]; var box = await Box(site, 100, Books.Dollar);
        async Task<FinanceExpenseRulesDto> Seen(DateOnly day) => Good(await Rules(s => s.Settings(site.Id, day, Books.Checker)));
        Task<Result<Guid>> Say(Guid id, FinanceDecision decision, Guid who, DateOnly? today = null) => Rules(s => s.DecideSettings(site.Id, id, decision, new() { Reason = "Decided" }, today ?? Day(3, 1), who));
        // Asked for from March: until another person approves it, and before March, nothing changes.
        var asked = Good(await Wish(site.Id, s => { s.Limits = [new() { Of = hotel, One = 50 }, new() { Of = box, One = 20 }]; s.Reason = "New policy"; }, Day(3, 1), Day(2, 1)));
        Assert.Equal((asked, "New policy", FinanceDecision.AwaitingApproval), ((await Seen(Day(3, 5))).Waiting.Id, (await Seen(Day(3, 5))).Waiting.Reason, (await Seen(Day(3, 5))).Waiting.Status));
        Assert.Empty((await Seen(Day(3, 5))).InUse.Limits);
        Refused(await Wish(site.Id, _ => { }, Day(3, 1)), "FinanceLedger.Rules");
        Refused(await Say(asked, FinanceDecision.Approved, Books.Maker), "FinanceLedger.OwnWork");
        Good(await Say(asked, FinanceDecision.Approved, Books.Checker, Day(2, 1)));
        Refused(await Say(asked, FinanceDecision.Rejected, Books.Checker), "FinanceLedger.Decided");
        Assert.Empty((await Seen(Day(2, 28))).InUse.Limits); Assert.Equal(asked, (await Seen(Day(2, 28))).Next.Id);
        Assert.Equal(2, (await Seen(Day(3, 1))).InUse.Limits.Count); Assert.Null((await Seen(Day(3, 1))).Next);
        decimal? LimitOf(List<FinanceExpenseCategoryDto> rows) => rows.Single(item => item.Id == hotel).ItemLimit;
        Assert.Null(LimitOf(Good(await Rules(s => s.Categories(site.Id, Day(2, 28), Books.Maker))))); Assert.Equal(50m, LimitOf(Good(await Rules(s => s.Categories(site.Id, Day(3, 1), Books.Maker)))));
        Assert.Null(Good(await Boxes(b => b.Box(site.Id, box, Day(2, 28), Books.Maker))).PaymentLimit); Assert.Equal(20m, Good(await Boxes(b => b.Box(site.Id, box, Day(3, 1), Books.Maker))).PaymentLimit);

        // Later rules never start in the past, and nobody can undo a change they have not seen.
        Refused(await Wish(site.Id, s => s.OldestDays = 10, Day(3, 4), Day(3, 5)), "FinanceLedger.Date");
        Refused(await Wish(site.Id, s => s.BasedOn = null, Day(3, 5)), "FinanceLedger.Changed");
        // One that waited past its day counts from the day it is approved.
        var late = Good(await Wish(site.Id, s => s.OldestDays = 10, Day(3, 5))); Good(await Say(late, FinanceDecision.Approved, Books.Checker, Day(3, 9)));
        Assert.NotEqual(10, (await Seen(Day(3, 8))).InUse.OldestDays); Assert.Equal(10, (await Seen(Day(3, 9))).InUse.OldestDays);
        var no = Good(await Wish(site.Id, s => s.OldestDays = 1, Day(3, 9))); Good(await Say(no, FinanceDecision.Rejected, Books.Checker)); Assert.Equal(10, (await Seen(Day(3, 10))).InUse.OldestDays);
        // Every change stays on the list.
        var history = Good(await Rules(s => s.SettingsHistory(site.Id, 1, 20, Books.Checker)));
        Assert.Equal(4, history.TotalRecordCount); Assert.Equal([(no, FinanceDecision.Rejected), (late, FinanceDecision.Approved), (asked, FinanceDecision.Approved)], history.Data.Take(3).Select(item => (item.Id, item.Status)));

        Assert.Equal((10, 730), (history.Data[1].OldestDays, history.Data[1].Before.OldestDays)); Assert.Equal(90, history.Data[3].Before.OldestDays);

        foreach (var (change, code) in new (Action<FinanceExpenseSettingsDto>, string)[]
        {
            (s => s.Limits = [new() { Of = Guid.NewGuid(), One = 1 }], "FinanceLedger.Limit"), (s => s.Limits = [new() { Of = hotel, One = 1 }, new() { Of = hotel, Month = 1 }], "FinanceLedger.Limit"), (s => s.Limits = [new() { Of = box, Month = 1 }], "FinanceLedger.Limit"),
            (s => s.Limits = [new() { Of = hotel, One = 0 }], "FinanceLedger.Limit"), (s => s.LongestAdvanceDays = 29, "FinanceLedger.Days"), (s => s.LongestTripDays = 0, "FinanceLedger.Days"), (s => s.LongestBillDays = 3_661, "FinanceLedger.Days"), (s => s.MostSpreadMonths = 1, "FinanceLedger.Days"),
        }) Refused(await Wish(site.Id, change, Day(3, 10)), code);
    }

    protected async Task A_company_sets_its_longest_times()
    {
        var site = await Ready(); var usual = Good(await Rules(s => s.Settings(site.Id, Day(1, 1), Books.Maker))).InUse;
        Assert.Equal((366, 366, 730, 120), (usual.LongestAdvanceDays, usual.LongestTripDays, usual.LongestBillDays, usual.MostSpreadMonths));
        Good(await Decide(site.Id, s => (s.AdvanceDays, s.LongestAdvanceDays, s.LongestTripDays, s.LongestBillDays, s.MostSpreadMonths) = (5, 10, 3, 40, 6)));
        SaveFinanceExpenseRequest Trip(int days) => new() { RequestId = Guid.NewGuid(), Title = "Trip", Date = Day(3, 1), DueDate = Day(3, 1).AddDays(days), Amount = 5, CurrencyId = Books.Dollar };
        Good(await Send(site, Kind.Advance, Trip(10))); Refused(await Send(site, Kind.Advance, Trip(11)), "FinanceLedger.Expense");
        async Task<SaveFinanceExpenseRequest> Bill40(string number, int days, int months)
        {
            var bill = await Bill(site, number, Day(3, 1), Books.Dollar, Cost(site, "Insurance", 30, Day(3, 1), Books.Dollar)); (bill.DueDate, bill.Lines[0].SpreadMonths) = (Day(3, 1).AddDays(days), months);
            return bill;
        }
        Good(await Send(site, Kind.ServiceBill, await Bill40("L-1", 40, 6))); Refused(await Send(site, Kind.ServiceBill, await Bill40("L-2", 41, 6)), "FinanceLedger.Expense"); Refused(await Send(site, Kind.ServiceBill, await Bill40("L-3", 40, 7)), "FinanceLedger.Expense");
        var place = Good(await Rules(s => s.CreateAllowance(site.Id, new() { Place = "Hill Town", CurrencyId = Books.Dollar, DailyAmount = 10, FromDate = Day(1, 1) }, Books.Maker)));
        Good(await Rules(s => s.DecideAllowance(site.Id, place, FinanceDecision.Approved, null, Books.Checker)));
        SaveFinanceExpenseRequest Away(int days) { var line = Cost(site, "Travel allowance", 0, Day(3, 1), Books.Dollar); (line.AllowanceId, line.ToDate) = (place, Day(3, days)); return Ask(null, line); }
        await Claim(site, Away(3)); Refused(await Send(site, Kind.Claim, Away(4)), "FinanceLedger.Expense");
    }

    /// <summary>The amount of the level of the person counts before the one for everybody, also when that one is newer.</summary>
    protected async Task An_allowance_can_differ_by_staff_level()
    {
        var site = await Ready(); var ids = new List<Guid>();
        foreach (var (level, amount, from) in new (EmployeeLevel?, decimal, DateOnly)[] { (null, 10, Day(1, 1)), (EmployeeLevel.SeniorStaff, 25, Day(1, 1)), (null, 12, Day(3, 1)) })
        {
            CreateFinanceTravelAllowanceRequest asked = new() { Place = "Harbour Town", Level = level, CurrencyId = Books.Dollar, DailyAmount = amount, FromDate = from };
            ids.Add(Good(await Rules(s => s.CreateAllowance(site.Id, asked, Books.Maker)))); Refused(await Rules(s => s.CreateAllowance(site.Id, asked, Books.Maker)), "FinanceLedger.Place");
            Good(await Rules(s => s.DecideAllowance(site.Id, ids[^1], FinanceDecision.Approved, null, Books.Checker)));
        }
        Refused(await Rules(s => s.CreateAllowance(site.Id, new() { Place = "B", Level = (EmployeeLevel)9, CurrencyId = Books.Dollar, DailyAmount = 1, FromDate = Day(1, 1) }, Books.Maker)), "FinanceLedger.Place");
        async Task<decimal> Paid(EmployeeLevel? level, Guid named)
        {
            await using (var db = Books.Open()) { (await db.Employees.SingleAsync(item => item.Id == site.Me)).Level = level; await db.SaveChangesAsync(); }
            var line = Cost(site, "Travel allowance", 0, Day(3, 2), Books.Dollar); line.AllowanceId = named;
            return (await See(site, await Claim(site, Ask(null, line)))).Lines[0].Amount;
        }
        // Whatever the form named, the server takes the amount for this person.
        Assert.Equal(12m, await Paid(null, ids[1])); Assert.Equal(12m, await Paid(EmployeeLevel.JuniorStaff, ids[0])); Assert.Equal(25m, await Paid(EmployeeLevel.SeniorStaff, ids[0]));
        var offered = Good(await Rules(s => s.Choices(site.Id, Now, Books.Maker))); Assert.Equal(EmployeeLevel.SeniorStaff, offered.MyLevel);
        Assert.Equal([(null, 12m), (EmployeeLevel.SeniorStaff, 25m)], offered.Allowances.Select(item => (item.Level, item.DailyAmount)).OrderBy(item => item.DailyAmount));
    }

    /// <summary>The same advance and claim with each rate: 5,400 cedis are 450 dollars when they were given and 432 when they are claimed.</summary>
    protected async Task A_company_chooses_the_rate_for_costs_from_an_advance()
    {
        foreach (var (choice, cost, exchange) in new[] { (FinanceAdvanceRate.OfAdvance, 450m, 0m), (FinanceAdvanceRate.OfClaim, 432m, 18m) })
        {
            var site = await Ready(); await Books.Rate(12m, Day(1, 5), site.Id); await Books.Rate(12.5m, Day(1, 20), site.Id);
            Good(await Decide(site.Id, s => s.AdvanceRate = choice));
            var advance = await Advance(site, 5_400, Books.Cedi, Day(1, 6));
            var request = Ask(null, Cost(site, "Hotel", 5_400, Day(1, 19), Books.Cedi)); request.AdvanceId = advance;
            var claim = await Book(site, Kind.Claim, request, Day(1, 20));
            var books = await Books.Balances(site.Id, End);
            Assert.Equal((choice, cost, exchange, 0m), (choice, books["Administration"], books.GetValueOrDefault("Exchange gains and losses"), books.GetValueOrDefault("Advances to staff for expenses")));
            await Proof(site, Day(1, 6), Day(1, 20));
            // The claim is matched with the advance, so the matching goes first. Then the whole advance is open again, at its own rate.
            Guid match;
            await using (var db = Books.Open()) match = await db.FinanceMatches.Where(item => item.CompanyId == site.Id).Select(item => item.Id).SingleAsync();
            Good(await Open(o => o.Undo(site.Id, match, new() { RequestId = Guid.NewGuid(), Date = Day(1, 21), Reason = "Wrong claim" }, Books.Maker)));
            await TakeBack(site, (await See(site, claim)).Entry.Id, Day(1, 21));
            Assert.Equal(450m, await Balance(site, "Advances to staff for expenses")); await Proof(site, Day(1, 21));
        }
        var other = await Ready();
        Refused(await Decide(other.Id, s => s.AdvanceRate = (FinanceAdvanceRate)9), "FinanceLedger.AdvanceRate"); Refused(await Decide(other.Id, s => s.AssetFrom = -1), "FinanceLedger.Limit");
    }

    protected async Task A_company_chooses_from_what_amount_it_keeps_an_asset()
    {
        var site = await Ready(); Good(await Decide(site.Id, s => s.AssetFrom = 500));
        Assert.Equal(500m, Good(await Rules(s => s.Settings(site.Id, Now, Books.Maker))).InUse.AssetFrom);
        async Task<List<Warning>> End(string code, decimal cost, string account)
        {
            var project = Good(await Projects(p => p.Save(site.Id, null, new() { Code = code, Name = code }, Books.Maker)));
            SaveFinanceExpenseRequest Step(string to, DateOnly date) => new() { RequestId = Guid.NewGuid(), Title = "Decided", Date = date, ProjectId = project, AccountId = site.Accounts[to] };
            await Book(site, Kind.ProjectCapitalise, Step("Assets being built", Day(2, 1)));
            await Book(site, Kind.ServiceBill, await Bill(site, code, Day(2, 2), Books.Dollar, Cost(site, "Validation and qualification", cost, Day(2, 2), Books.Dollar, project)));
            var end = Good(await Send(site, Kind.ProjectFinish, Step(account, Day(2, 3))));
            var found = (await See(site, end)).Warnings.Select(item => item.Code).ToList();
            Good(await Approve(site, end)); await PostAll();
            return found;
        }
        const string asset = "Property, plant and equipment at cost";
        Assert.Equal([Warning.BelowAssetAmount], await End("SMALL", 499.99m, asset)); Assert.Empty(await End("LARGE", 500, asset)); Assert.Empty(await End("GIVEN-UP", 100, "Administration"));
        await Proof(site, Day(2, 3));
    }

    /// <summary>Validation is part of the asset or an expense, as the company says for that type of cost.</summary>
    protected async Task A_company_chooses_which_costs_are_never_part_of_an_asset()
    {
        foreach (var never in new[] { false, true })
        {
            var site = await Ready(); var type = Good(await Rules(s => s.Categories(site.Id, Now, Books.Maker))).Single(item => item.Name == "Validation and qualification");
            Assert.False(type.NeverCapitalise);
            Good(await Rules(s => s.SaveCategory(site.Id, type.Id, new() { Name = type.Name, AccountId = type.AccountId, NeverCapitalise = never, Version = type.Version }, Books.Maker)));
            var project = Good(await Projects(p => p.Save(site.Id, null, new() { Code = "V", Name = "V" }, Books.Maker)));
            await Book(site, Kind.ProjectCapitalise, new() { RequestId = Guid.NewGuid(), Title = "Decided", Date = Day(2, 1), ProjectId = project, AccountId = site.Accounts["Assets being built"] });
            await Book(site, Kind.ServiceBill, await Bill(site, "V", Day(2, 2), Books.Dollar, Cost(site, type.Name, 70, Day(2, 2), Books.Dollar, project)));
            var seen = Good(await Projects(p => p.Project(site.Id, project, Books.Maker)));
            Assert.Equal(never ? (70m, 0m) : (0m, 70m), (seen.Expensed, seen.Capital));
        }
    }

    protected async Task A_project_that_was_already_open_brings_what_it_cost_before()
    {
        var site = await Ready();
        Refused(await Projects(p => p.Save(site.Id, null, new() { Code = "OLD", Name = "Old", SpentBefore = -5 }, Books.Maker)), "FinanceLedger.Project");
        var project = Good(await Projects(p => p.Save(site.Id, null, new() { Code = "OLD", Name = "Old", Budget = 1_000, SpentBefore = 900 }, Books.Maker)));
        async Task<List<Warning>> Costs(decimal amount) => (await See(site, Good(await Send(site, Kind.ServiceBill, await Bill(site, $"B-{amount}", Day(2, 2), Books.Dollar, Cost(site, "Rent", amount, Day(2, 2), Books.Dollar, project)))))).Warnings.Select(item => item.Code).ToList();
        Assert.DoesNotContain(Warning.AboveProjectBudget, await Costs(100)); Assert.Contains(Warning.AboveProjectBudget, await Costs(1));
        var seen = Good(await Projects(p => p.Project(site.Id, project, Books.Maker))); Assert.Equal((900m, 0m), (seen.SpentBefore, seen.Cost));
        Assert.Empty(await Books.Balances(site.Id, End));
    }

    protected async Task An_allowance_says_whether_it_is_taxed_from_its_day()
    {
        var site = await Ready();
        foreach (var (from, taxed) in new[] { (Day(1, 1), false), (Day(3, 1), true) })
        {
            var made = Good(await Rules(s => s.CreateAllowance(site.Id, new() { Place = "Harbour Town", CurrencyId = Books.Dollar, DailyAmount = 50, IsTaxed = taxed, FromDate = from }, Books.Maker)));
            Good(await Rules(s => s.DecideAllowance(site.Id, made, FinanceDecision.Approved, null, Books.Checker)));
        }
        var newest = Good(await Rules(s => s.Choices(site.Id, Now, Books.Maker))).Allowances.Single(); Assert.True(newest.IsTaxed);
        foreach (var (date, taxed) in new[] { (Day(2, 10), false), (Day(3, 10), true) })
        {
            var trip = Cost(site, "Travel allowance", 0, date, Books.Dollar); (trip.AllowanceId, trip.ToDate, trip.Days) = (newest.Id, date.AddDays(1), 2);
            var line = Assert.Single((await See(site, await Claim(site, Ask(null, trip)))).Lines); Assert.Equal((taxed, 100m), (line.AllowanceIsTaxed, line.Amount));
        }
    }

    // ---- Around it ----

    protected async Task A_late_advance_reminds_once_in_each_period()
    {
        var site = await Ready(); var advance = await Advance(site, 50, Books.Dollar, Day(3, 1));
        async Task<int> Told() { await using var db = Books.Open(); return await db.Set<AlertDispatchRequest>().CountAsync(item => item.SourceKey.StartsWith("staff-advance:" + advance.ToString())); }
        async Task<int> After(DateOnly day) { await Prepaid(p => p.Remind(day)); await Prepaid(p => p.Remind(day)); return await Told(); }
        var told = new List<int>(); foreach (var day in new[] { Day(3, 31), Day(4, 1), Day(4, 7), Day(4, 8) }) told.Add(await After(day));
        Assert.Equal(new[] { 0, 1, 1, 2 }, told);
        var checks = Good(await Books.Begin(s => s.Readiness(site.Id, Day(4, 1), Books.Maker))).Checks;
        Assert.Equal((FinanceCheckState.Ready, FinanceCheckState.Attention), (checks.Single(item => item.Code == FinanceCheckCode.ExpenseSetup).State, checks.Single(item => item.Code == FinanceCheckCode.StaffAdvances).State));
        await Book(site, Kind.AdvanceReturn, Money(Day(4, 9), 50, advance: advance));
        Assert.Equal(2, await After(Day(5, 1)));
        Assert.Equal(FinanceCheckState.Ready, Good(await Books.Begin(s => s.Readiness(site.Id, Day(4, 1), Books.Maker))).Checks.Single(item => item.Code == FinanceCheckCode.StaffAdvances).State);
        var bare = await Company("trading", Books.Dollar);
        Assert.Equal(FinanceCheckState.Attention, Good(await Books.Begin(s => s.Readiness(bare, Day(4, 1), Books.Maker))).Checks.Single(item => item.Code == FinanceCheckCode.ExpenseSetup).State);
    }

    protected async Task An_entry_by_hand_shows_beside_the_records()
    {
        var site = await Ready(); CreateFinanceEntryLineRequest Line(string name, FinanceSide side) => new() { AccountId = site.Accounts[name], Side = side, Amount = 12, CurrencyId = Books.Dollar };
        await Books.Post(site.Id, Day(1, 5), Line("Petty cash", FinanceSide.Debit), Line("Owners' capital", FinanceSide.Credit));
        var row = Good(await Views(v => v.Balances(site.Id, Day(1, 5), Books.Maker))).Rows.Single(item => item.Use == FinanceAccountRole.PettyCash);
        Assert.Equal((0m, 12m, 12m, true), (row.Records, row.ByHand, row.Ledger, row.Agrees));
    }

    protected async Task Each_action_needs_its_own_key_and_membership()
    {
        var site = await Ready(); var none = Guid.NewGuid(); var box = await Box(site, 100, Books.Dollar);
        await using (var db = Books.Open()) Assert.Equal(1, await db.FinancePettyCashBoxes.CountAsync(item => item.CompanyId == site.Id));
        var made = new Dictionary<Kind, Guid>();
        await Book(site, Kind.PettyCashTopUp, Money(Day(3, 1), 90, box)); var paid = await Advance(site, 10, Books.Dollar, Day(3, 1));
        var project = Good(await Projects(p => p.Save(site.Id, null, new() { Code = "P", Name = "P" }, Books.Maker)));
        var spread = await Bill(site, "I-1", Day(3, 1), Books.Dollar, Cost(site, "Insurance", 30, Day(3, 1), Books.Dollar)); spread.Lines[0].SpreadMonths = 3; await Book(site, Kind.ServiceBill, spread); var item = (await Ahead(site))[0].Id;
        var allowance = Good(await Rules(s => s.CreateAllowance(site.Id, new() { Place = "A", CurrencyId = Books.Dollar, DailyAmount = 1, FromDate = Day(1, 1) }, Books.Maker)));
        async Task<SaveFinanceExpenseRequest> Form(Kind kind) => kind switch
        {
            Kind.Claim => Ask(null, Cost(site, "Hotel", 1, Day(3, 2), Books.Dollar)), Kind.PettyCashVoucher => In(Ask(Day(3, 2), Cost(site, "Hotel", 1, Day(3, 2), Books.Dollar)), box),
            Kind.Advance => new() { RequestId = Guid.NewGuid(), Title = "A", Date = Day(3, 2), Amount = 1, CurrencyId = Books.Dollar }, Kind.AdvanceReturn => Money(Day(3, 2), 1, advance: paid), Kind.PettyCashTopUp => Money(Day(3, 2), 1, box), Kind.PettyCashCount => Money(Now, 3, box),
            Kind.ServiceBill => await Bill(site, "B-1", Day(3, 2), Books.Dollar, Cost(site, "Hotel", 1, Day(3, 2), Books.Dollar)), Kind.PrepaidEnd => Stop(item, Day(3, 2)), _ => new() { RequestId = Guid.NewGuid(), Title = "A", Date = Day(3, 2), ProjectId = project, AccountId = site.Accounts["Assets being built"] },
        };
        Kind[] kinds = [Kind.Claim, Kind.Advance, Kind.AdvanceReturn, Kind.PettyCashVoucher, Kind.PettyCashTopUp, Kind.PettyCashCount, Kind.ServiceBill, Kind.PrepaidEnd, Kind.ProjectCapitalise];
        string Words(Kind kind) => kind switch { Kind.Claim => "FinanceExpenseClaim", Kind.Advance => "FinanceStaffAdvance", Kind.AdvanceReturn => "FinanceAdvanceReturn", Kind.PettyCashTopUp => "FinancePettyCashTransfer", Kind.ProjectCapitalise => "FinanceProjectTreatment", _ => "Finance" + kind };
        var steps = new Dictionary<string, Func<Guid, Task<Result>>>
        {
            [PermissionKeys.CanEditFinanceExpenseClaim] = async who => await Do(e => e.Edit(site.Id, none, new(), Now, who)), [PermissionKeys.CanSubmitFinanceExpenseClaim] = async who => await Do(e => e.Submit(site.Id, none, who)),
            [PermissionKeys.CanWithdrawFinanceExpenseDocument] = async who => await Do(e => e.Withdraw(site.Id, none, who)), [PermissionKeys.CanPayFinanceStaffAdvance] = async who => await Do(e => e.Pay(site.Id, paid, new() { Date = Day(3, 2) }, Now, who)),
            [PermissionKeys.CanCreateFinancePettyCashBox] = async who => await Boxes(b => b.Save(site.Id, null, new(), who)), [PermissionKeys.CanEditFinancePettyCashBox] = async who => await Boxes(b => b.Save(site.Id, box, new(), who)),
            [PermissionKeys.CanCreateFinanceProject] = async who => await Projects(p => p.Save(site.Id, null, new(), who)), [PermissionKeys.CanEditFinanceProject] = async who => await Projects(p => p.Save(site.Id, project, new(), who)),
            [PermissionKeys.CanCreateFinanceExpenseCategory] = async who => await Rules(s => s.AddUsual(site.Id, who)), [PermissionKeys.CanEditFinanceExpenseCategory] = async who => await Rules(s => s.SaveCategory(site.Id, site.Types["Hotel"], new(), who)),
            [PermissionKeys.CanEditFinanceExpenseSettings] = async who => await Rules(s => s.AskForSettings(site.Id, new(), Now, who)),
            [PermissionKeys.CanApproveFinanceExpenseSettings] = async who => await Rules(s => s.DecideSettings(site.Id, none, FinanceDecision.Approved, null, Now, who)), [PermissionKeys.CanRejectFinanceExpenseSettings] = async who => await Rules(s => s.DecideSettings(site.Id, none, FinanceDecision.Rejected, new() { Reason = "X" }, Now, who)), [PermissionKeys.CanCreateFinanceTravelAllowance] = async who => await Rules(s => s.CreateAllowance(site.Id, new(), who)),
            [PermissionKeys.CanApproveFinanceTravelAllowance] = async who => await Rules(s => s.DecideAllowance(site.Id, allowance, FinanceDecision.Approved, null, who)), [PermissionKeys.CanRejectFinanceTravelAllowance] = async who => await Rules(s => s.DecideAllowance(site.Id, allowance, FinanceDecision.Rejected, new() { Reason = "X" }, who)),
            [PermissionKeys.CanUploadFinanceExpenseReceipt] = async who => { await using var db = Books.Open(); return await new FinanceExpenseReceipts(db, null!).Add(site.Id, FinanceExpenseReceiptTests.File("%PDF-1"), who); },
        };
        foreach (var kind in kinds)
        {
            var form = await Form(kind); made[kind] = kind == Kind.Claim ? await Claim(site, form) : Good(await Send(site, kind, form)); form.RequestId = Guid.NewGuid();
            steps["CanCreate" + Words(kind)] = async who => await Send(site, kind, form, who);
            steps["CanApprove" + Words(kind)] = async who => await Do(e => e.Approve(site.Id, made[kind], [kind], new(), Now, who));
            steps["CanReject" + Words(kind)] = async who => await Do(e => e.Reject(site.Id, made[kind], [kind], new() { Reason = "X" }, who));
        }
        // The two left are asked for on top of another key, and have tests of their own.
        Assert.Equal(Mine.Where(key => !key.StartsWith("CanView")).Except([PermissionKeys.CanEnterFinanceExpensesForOthers, PermissionKeys.CanApproveFinanceExpenseException]).Order(), steps.Keys.Order());
        var outsider = await Books.Person(Keys);
        foreach (var (key, step) in steps)
        {
            var person = await Books.Person([.. Keys.Where(other => other != key)]);
            Good(await Books.Setup(s => s.SetMembers(site.Id, new() { UserIds = [Books.Maker, Books.Checker, person] }, Books.Maker)));
            foreach (var (who, code) in new[] { (person, "FinanceLedger.Permission"), (outsider, "FinanceLedger.Company") })
            {
                var answer = await step(who); Assert.True(answer.IsFailure, key); Assert.Equal((key, code), (key, answer.Errors[0].Code));
            }
        }
        foreach (var kind in kinds) Assert.Equal((kind, Status.Submitted), (kind, (await See(site, made[kind])).Status));
        foreach (var look in new Func<Guid, Task<Result>>[]
        {
            async who => await Views(v => v.List(site.Id, Every, null, null, null, null, 1, 20, who)), async who => await Views(v => v.Document(site.Id, paid, Every, null, Now, who)), async who => await Views(v => v.Balances(site.Id, End, who)), async who => await Views(v => v.Memos(site.Id, null, who)),
            async who => await Views(v => v.History(site.Id, FinanceExpenseRegister.PettyCash, box, 1, 20, who)), async who => await Boxes(b => b.List(site.Id, Now, who)), async who => await Boxes(b => b.Box(site.Id, box, Now, who)), async who => await Boxes(b => b.Keepers(site.Id, who)),
            async who => await Projects(p => p.List(site.Id, null, null, 1, 20, who)), async who => await Projects(p => p.Project(site.Id, project, who)), async who => await Projects(p => p.Research(site.Id, who)), async who => await Prepaid(p => p.List(site.Id, End, true, 1, 20, who)),
            async who => await Rules(s => s.Accounts(site.Id, who)), async who => await Rules(s => s.Categories(site.Id, Now, who)), async who => await Rules(s => s.Settings(site.Id, Now, who)), async who => await Rules(s => s.SettingsHistory(site.Id, 1, 20, who)), async who => await Rules(s => s.Allowances(site.Id, null, 1, 20, who)), async who => await Rules(s => s.Choices(site.Id, Now, who)), async who => await Rules(s => s.Employees(site.Id, null, who)),
        })
        {
            Assert.True((await look(Books.Maker)).IsSuccess); var refused = await look(outsider); Assert.True(refused.IsFailure); Assert.Equal("FinanceLedger.Company", refused.Errors[0].Code);
        }
    }

    /// <summary>The keys of this part.</summary>
    internal static readonly string[] Mine = [.. Keys.Where(key => new[] { "FinanceExpense", "FinanceStaffAdvance", "FinanceAdvanceReturn", "FinancePettyCash", "FinanceServiceBill", "FinancePrepaid", "FinanceProject", "FinanceTravel" }.Any(key.Contains))];

    /// <summary>A long run of invented work, some of it waiting or taken back, must equal the ledger on every day.</summary>
    protected async Task Any_order_of_work_equals_the_ledger_every_day(int seed)
    {
        var random = new Random(seed); var site = await Ready();
        for (var day = Day(1, 1); day <= Day(4, 30); day = day.AddDays(5)) await Books.Rate(10 + random.Next(0, 60) / 10m, day, site.Id);
        var boxes = new[] { (Id: await Box(site, 500, Books.Dollar, "A"), Currency: Books.Dollar), (Id: await Box(site, 5_000, Books.Cedi, "B"), Currency: Books.Cedi) };
        var types = new[] { "Hotel", "Training", "Insurance" }; var advances = new List<Guid>(); var done = new List<Guid>(); var date = Day(1, 3); var bills = 0;
        decimal Amount() => random.Next(1, 40_000) / 100m;
        for (var step = 0; step < 45; step++)
        {
            date = date.AddDays(random.Next(0, 4)); var currency = random.Next(2) == 0 ? Books.Dollar : Books.Cedi; var box = boxes[random.Next(2)];
            SaveFinanceExpenseLineRequest Line(Guid money) => Cost(site, types[random.Next(3)], Amount(), date, money);
            (Kind Kind, SaveFinanceExpenseRequest Request) work;
            switch (random.Next(9))
            {
                case 0: work = (Kind.Claim, Ask(null, Line(currency), Line(Books.Cedi))); if (advances.Count > 0) work.Request.AdvanceId = advances[random.Next(advances.Count)]; break;
                case 1: advances.Add(await Advance(site, Amount(), currency, date)); continue;
                case 2 when advances.Count > 0: work = (Kind.AdvanceReturn, Money(date, Math.Round(Amount() / 4, 2) + 0.01m, advance: advances[random.Next(advances.Count)])); break;
                case 3: work = (Kind.PettyCashTopUp, Money(date, Amount(), box.Id)); break;
                case 4: work = (Kind.PettyCashVoucher, In(Ask(date, Line(currency)), box.Id)); break;
                case 5: work = (Kind.PettyCashBanking, Money(date, Amount(), box.Id)); break;
                case 6: work = (Kind.ServiceBill, await Bill(site, $"N-{++bills}", date, currency, Line(currency), Line(currency))); if (random.Next(2) == 0) work.Request.Lines[1].SpreadMonths = random.Next(2, 5); break;
                case 7: await Months(date); continue;
                default:
                    if (done.Count == 0) continue;
                    if ((await See(site, done[random.Next(done.Count)])).Entry is not { } entry) continue;
                    if (await Books.Ledger(l => l.Reverse(site.Id, entry.Id, new() { RequestId = Guid.NewGuid(), Date = date, Reason = "Wrong" }, Books.Maker)) is { IsSuccess: true } asked) await Books.Ledger(l => l.Approve(site.Id, asked.Value, Books.Checker));
                    continue;
            }
            var sent = await Send(site, work.Kind, work.Request); if (sent.IsFailure) continue;
            if (work.Kind == Kind.Claim) Good(await Do(e => e.Submit(site.Id, sent.Value, Books.Maker)));
            if ((await Approve(site, sent.Value, work.Kind == Kind.Claim ? date : null)).IsSuccess) done.Add(sent.Value);
            await PostAll();
        }
        await Months(Day(6, 30)); Assert.True(done.Count > 10);
        await Proof(site, [.. Enumerable.Range(0, 20).Select(week => Day(1, 2).AddDays(week * 9)), End]);
    }
}
