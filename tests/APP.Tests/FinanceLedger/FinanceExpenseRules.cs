using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;
using Kind = DOMAIN.Entities.FinanceLedger.FinanceExpenseKind;
using Status = DOMAIN.Entities.FinanceLedger.FinanceExpenseStatus;
using Use = DOMAIN.Entities.FinanceLedger.FinanceAccountRole;
using Warning = DOMAIN.Entities.FinanceLedger.FinanceExpenseWarningCode;

namespace APP.Tests.FinanceLedger;

/// <summary>Expense claims, advances, petty cash, service bills, prepaid costs and projects, on whichever database is given. All names and amounts are invented.</summary>
public abstract partial class FinanceExpenseRules : FinanceOpenItemRules
{
    /// <summary>The day the services are told it is, after every date used here.</summary>
    private protected static readonly DateOnly Now = new(2026, 12, 20);
    private protected static readonly Kind[] Every = Enum.GetValues<Kind>();

    /// <summary>One company that is ready for expenses. The maker has an employee record.</summary>
    private protected sealed record Site(Guid Id, Dictionary<string, Guid> Accounts, Dictionary<string, Guid> Types, Guid Me);

    private protected async Task<T> Do<T>(Func<FinanceExpenses, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, new FinanceLedgerService(db), Facts(db))); }
    private protected async Task<T> Rules<T>(Func<FinanceExpenseSetup, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private protected async Task<T> Views<T>(Func<FinanceExpenseViews, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, new FinanceLedgerService(db))); }
    private protected async Task<T> Boxes<T>(Func<FinancePettyCash, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private protected async Task<T> Projects<T>(Func<FinanceProjects, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private protected async Task<T> Prepaid<T>(Func<FinancePrepaidCosts, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, Facts(db))); }

    private protected async Task<Guid> Worker(string name, Guid? account = null)
    {
        await using var db = Books.Open();
        var employee = new Employee { Id = Guid.NewGuid(), FirstName = name, LastName = "Tester", UserId = account, StaffNumber = name };
        db.Employees.Add(employee); await db.SaveChangesAsync();
        return employee.Id;
    }

    private Guid counted;

    /// <summary>Months of prepaid costs saved so far in the company made last. Other tests may have costs in the same database.</summary>
    private protected async Task<int> Released() { await using var db = Books.Open(); return await db.FinanceEvents.CountAsync(item => item.CompanyId == counted && item.SourceKey.StartsWith("prepaid:")); }

    private protected async Task<Site> Ready(Guid? currency = null)
    {
        var id = await Company("pharmaceutical", currency ?? Books.Dollar);
        Assert.Equal(17, Good(await Rules(s => s.AddUsual(id, Books.Maker))));
        var accounts = Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).ToDictionary(item => item.Name, item => item.Id);
        Good(await Decide(id, s => { s.OldestDays = 730; s.CashDifferenceAccountId = accounts["Administration"]; }));
        var types = Good(await Rules(s => s.Categories(id, Now, Books.Maker))).ToDictionary(item => item.Name, item => item.Id);
        counted = id;
        return new(id, accounts, types, await Worker("Maker", Books.Maker));
    }

    private protected static SaveFinanceExpenseLineRequest Cost(Site site, string type, decimal amount, DateOnly date, Guid currency, Guid? project = null) =>
        new() { CategoryId = site.Types[type], Amount = amount, Date = date, CurrencyId = currency, ProjectId = project, Description = $"{type} {amount}", NoReceiptReason = "The machine was broken" };

    private protected static SaveFinanceExpenseRequest Ask(DateOnly? date = null, params SaveFinanceExpenseLineRequest[] lines) => new() { RequestId = Guid.NewGuid(), Title = "Invented", Date = date, Lines = [.. lines] };
    private protected Task<Result<Guid>> Send(Site site, Kind kind, SaveFinanceExpenseRequest request, Guid? who = null) => Do(e => e.Create(site.Id, kind, request, Now, who ?? Books.Maker));

    private protected async Task<Guid> Claim(Site site, SaveFinanceExpenseRequest request, Guid? who = null)
    {
        var id = Good(await Send(site, Kind.Claim, request, who));
        return Good(await Do(e => e.Submit(site.Id, id, who ?? Books.Maker)));
    }

    private protected async Task<FinanceExpenseDetailDto> See(Site site, Guid document, Guid? who = null) => Good(await Views(v => v.Document(site.Id, document, Every, null, Now, who ?? Books.Checker)));

    /// <summary>Approves with every warning that is shown.</summary>
    private protected async Task<Result<Guid>> Approve(Site site, Guid document, DateOnly? date = null, Guid? who = null)
    {
        var seen = (await See(site, document)).Warnings.Select(item => item.Key).ToList();
        return await Do(e => e.Approve(site.Id, document, Every, new() { Date = date, Reason = "Looked at", AcceptedWarnings = seen }, Now, who ?? Books.Checker));
    }

    private protected async Task<Guid> Book(Site site, Kind kind, SaveFinanceExpenseRequest request, DateOnly? date = null)
    {
        var id = kind == Kind.Claim ? await Claim(site, request) : Good(await Send(site, kind, request));
        Good(await Approve(site, id, date)); await PostAll();
        return id;
    }

    private protected async Task<Guid> Advance(Site site, decimal amount, Guid currency, DateOnly date, Guid? box = null, Guid? person = null)
    {
        var id = Good(await Send(site, Kind.Advance, new() { RequestId = Guid.NewGuid(), Title = "Trip", Date = date, Amount = amount, CurrencyId = currency, EmployeeId = person }));
        Good(await Approve(site, id));
        Good(await Do(e => e.Pay(site.Id, id, new() { Date = date, BoxId = box }, Now, Books.Checker))); await PostAll();
        return id;
    }

    private protected async Task<Guid> Box(Site site, decimal fixedAmount, Guid currency, string name = "Front desk", Guid? keeper = null) =>
        Good(await Boxes(b => b.Save(site.Id, null, new() { Name = name, CurrencyId = currency, FixedAmount = fixedAmount, KeeperId = keeper ?? Books.Maker }, Books.Maker)));
    private protected async Task<FinancePettyCashBoxDto> Look(Site site, Guid box) => Good(await Boxes(b => b.Box(site.Id, box, Now, Books.Maker)));
    private protected static SaveFinanceExpenseRequest Money(DateOnly date, decimal amount, Guid? box = null, Guid? advance = null) => new() { RequestId = Guid.NewGuid(), Date = date, Amount = amount, BoxId = box, AdvanceId = advance };
    private protected static SaveFinanceExpenseRequest In(SaveFinanceExpenseRequest request, Guid box) { request.BoxId = box; return request; }

    private protected async Task<SaveFinanceExpenseRequest> Bill(Site site, string number, DateOnly date, Guid currency, params SaveFinanceExpenseLineRequest[] lines)
    {
        await using var db = Books.Open();
        var party = await db.FinanceParties.Where(item => item.CompanyId == site.Id && item.Name == "Service Seller").Select(item => (Guid?)item.Id).FirstOrDefaultAsync() ?? await Books.Party("Service Seller", 14, site.Id);
        return new() { RequestId = Guid.NewGuid(), Title = "Services", Date = date, Document = number, PartyId = party, CurrencyId = currency, Lines = [.. lines] };
    }

    private protected async Task<List<FinancePrepaidCostDto>> Ahead(Site site, DateOnly? asOf = null) => Good(await Prepaid(p => p.List(site.Id, asOf ?? End, true, 1, 100, Books.Maker))).Data;

    private protected async Task<Guid> TakeBack(Site site, Guid entry, DateOnly date)
    {
        var reversal = Good(await Books.Ledger(l => l.Reverse(site.Id, entry, new() { RequestId = Guid.NewGuid(), Date = date, Reason = "Wrong" }, Books.Maker)));
        Good(await Books.Ledger(l => l.Approve(site.Id, reversal, Books.Checker)));
        return reversal;
    }

    /// <summary>The proof: on each day claims, advances, boxes and prepaid costs equal their accounts, and no box holds less than nothing.</summary>
    private protected async Task Proof(Site site, params DateOnly[] days)
    {
        await Agrees(site.Id, days);
        foreach (var day in days)
        {
            var shown = Good(await Views(v => v.Balances(site.Id, day, Books.Maker)));
            Assert.True(shown.Agrees, $"{day}: " + string.Join("; ", shown.Rows.Select(row => $"{row.Use} {row.Records}+{row.ByHand} {row.Ledger}")));
            var ledger = await Books.Balances(site.Id, day);
            foreach (var (use, name, side) in new[] { (Use.StaffClaims, "Owed to staff for expenses", -1), (Use.StaffAdvances, "Advances to staff for expenses", 1), (Use.PettyCash, "Petty cash", 1), (Use.PrepaidCosts, "Costs paid ahead", 1) })
                Assert.Equal((day, name, side * ledger.GetValueOrDefault(name)), (day, name, shown.Rows.Single(row => row.Use == use).Ledger));
            Assert.Equal(shown.Rows.Single(row => row.Use == Use.PrepaidCosts).Records, (await Ahead(site, day)).Sum(item => item.Left));
        }
    }

    /// <summary>A line keeps the cost centre a person chose; without one it takes that of the department of the person. A month of a prepaid cost takes it from its bill.</summary>
    protected async Task Each_cost_brings_its_cost_centre_to_the_ledger()
    {
        var site = await Ready(); var department = Guid.NewGuid();
        await using (var db = Books.Open())
        {
            db.Departments.Add(new DOMAIN.Entities.Departments.Department { Id = department, Name = "Laboratory " + department, Code = "D" + department, CreatedAt = DateTime.UtcNow });
            (await db.Employees.SingleAsync(item => item.Id == site.Me)).DepartmentId = department; await db.SaveChangesAsync();
        }
        async Task<Result<Guid>> Centre(string code, Guid? company = null, Guid? of = null) { await using var db = Books.Open(); return await new FinanceCostCentres(db).Create(company ?? site.Id, new() { Code = code, Name = code, DepartmentId = of }, Books.Maker); }
        var home = Good(await Centre("LAB", of: department)); var plant = Good(await Centre("PLANT")); var foreign = Good(await Centre("OTHER", Books.Company));
        SaveFinanceExpenseLineRequest On(Guid? centre, string type, decimal amount, DateOnly date) { var line = Cost(site, type, amount, date, Books.Dollar); line.CostCentreId = centre; return line; }
        async Task<List<(string, decimal)>> Costs(Guid document)
        {
            var seen = await See(site, document); Assert.Null(seen.WaitReason);
            return Good(await Books.Ledger(l => l.Entry(site.Id, seen.Entry.Id, Books.Maker))).Lines.Select(line => (line.CostCentre, line.Debit - line.Credit)).ToList();
        }
        Refused(await Send(site, Kind.Claim, Ask(null, On(foreign, "Travel and transport", 5, Day(1, 20)))), "FinanceLedger.Expense");
        var claim = await Book(site, Kind.Claim, Ask(null, On(null, "Travel and transport", 30, Day(1, 20)), On(plant, "Travel and transport", 12, Day(1, 20))), Day(1, 25));
        Assert.Equal([(null, -42m), ("LAB LAB", 30m), ("PLANT PLANT", 12m)], (await Costs(claim)).OrderBy(item => item.Item1, StringComparer.Ordinal));
        Assert.Equal([null, "PLANT PLANT"], (await See(site, claim)).Lines.Select(line => line.CostCentre));
        var spread = On(plant, "Travel and transport", 60, Day(1, 26)); (spread.SpreadMonths, spread.SpreadFrom) = (2, Day(1, 1));
        var bill = await Book(site, Kind.ServiceBill, await Bill(site, "S-1", Day(1, 26), Books.Dollar, spread));
        Assert.All(await Costs(bill), line => Assert.Null(line.Item1));
        await using (var db = Books.Open()) await new FinancePrepaidCosts(db, Facts(db)).Release(Day(1, 31)); await PostAll();
        await using (var db = Books.Open())
            Assert.Equal([(plant, 30m)], (await db.FinanceEntryLines.Where(line => line.Entry.CompanyId == site.Id && line.Entry.Event.SourceKey.StartsWith("prepaid:") && line.Debit > 0).Select(line => new { line.CostCentreId, line.Debit }).ToListAsync()).Select(line => (line.CostCentreId.Value, line.Debit)));
        Assert.NotEqual(home, plant);
    }

    // ---- The examples of the plan ----

    /// <summary>An advance is paid at one rate, spent, and the rest comes back at another rate.</summary>
    protected async Task An_advance_that_is_spent_and_given_back_leaves_only_the_exchange_loss()
    {
        var site = await Ready(); await Books.Rate(12m, Day(1, 5), site.Id); await Books.Rate(12.5m, Day(2, 2), site.Id);
        var advance = await Advance(site, 6_000, Books.Cedi, Day(1, 6));
        Assert.Equal((500m, -500m), (await Balance(site, "Advances to staff for expenses"), await Balance(site, "Bank")));
        Assert.Equal((6_000m, Day(2, 5)), ((await See(site, advance)).Open, (await See(site, advance)).DueDate));

        var spent = Ask(null, Cost(site, "Travel and transport", 5_000, Day(1, 20), Books.Cedi), Cost(site, "Meals and hosting", 400, Day(1, 21), Books.Cedi)); spent.AdvanceId = advance;
        // Dated on a day without a rate: what comes from an advance keeps the rate of the advance.
        var claim = await Book(site, Kind.Claim, spent, Day(1, 25));
        Assert.Equal((600m, true), ((await See(site, advance)).Open, (await See(site, claim)).Settled));
        Assert.Equal((450m, 50m, 0m), (await Balance(site, "Administration"), await Balance(site, "Advances to staff for expenses"), await Balance(site, "Owed to staff for expenses")));

        Refused(await Send(site, Kind.AdvanceReturn, Money(Day(2, 4), 600.01m, advance: advance)), "FinanceLedger.Expense");
        await Book(site, Kind.AdvanceReturn, Money(Day(2, 4), 600, advance: advance));
        Assert.Equal(new Dictionary<string, decimal> { ["Bank"] = -452, ["Administration"] = 450, ["Exchange gains and losses"] = 2 }.OrderBy(item => item.Key), (await Books.Balances(site.Id, End)).OrderBy(item => item.Key));
        Assert.Equal(0m, (await See(site, advance)).Open);
        Refused(await Send(site, Kind.AdvanceReturn, Money(Day(2, 5), 1, advance: advance)), "FinanceLedger.Expense");
        await Proof(site, Day(1, 5), Day(1, 6), Day(1, 24), Day(1, 25), Day(2, 3), Day(2, 4), End);
    }

    /// <summary>A new line costs 80,000 with freight, installation and tests of 15,000. Training is an expense, whatever the project.</summary>
    protected async Task A_project_becomes_an_asset_without_its_training()
    {
        var site = await Ready();
        SaveFinanceProjectRequest wanted = new() { Code = "NL-1", Name = "New line", Budget = 90_000 };
        var project = Good(await Projects(p => p.Save(site.Id, null, wanted, Books.Maker)));
        await Book(site, Kind.ServiceBill, await Bill(site, "E-1", Day(1, 10), Books.Dollar, Cost(site, "Professional fees", 300, Day(1, 10), Books.Dollar, project)));
        SaveFinanceExpenseRequest Decide(string account, DateOnly date) => new() { RequestId = Guid.NewGuid(), Title = "Approved by the board", Date = date, ProjectId = project, AccountId = account is null ? null : site.Accounts[account] };
        Refused(await Send(site, Kind.ProjectCapitalise, Decide("Administration", Day(2, 1))), "FinanceLedger.Expense");
        Refused(await Send(site, Kind.ProjectCapitalise, Decide("Raw and packaging materials", Day(2, 1))), "FinanceLedger.Expense");
        await Book(site, Kind.ProjectCapitalise, Decide("Assets being built", Day(2, 1)));
        Refused(await Send(site, Kind.ProjectCapitalise, Decide("Assets being built", Day(2, 1))), "FinanceLedger.Project");

        var bill = Good(await Send(site, Kind.ServiceBill, await Bill(site, "E-2", Day(2, 10), Books.Dollar, Cost(site, "Professional fees", 80_000, Day(2, 10), Books.Dollar, project), Cost(site, "Postage and courier", 5_000, Day(2, 11), Books.Dollar, project),
            Cost(site, "Repairs and maintenance", 6_000, Day(2, 12), Books.Dollar, project), Cost(site, "Research materials and tests", 4_000, Day(2, 13), Books.Dollar, project), Cost(site, "Training", 2_000, Day(2, 14), Books.Dollar, project))));
        Assert.Contains(Warning.AboveProjectBudget, (await See(site, bill)).Warnings.Select(item => item.Code));
        Refused(await Send(site, Kind.ProjectFinish, Decide("Property, plant and equipment at cost", Day(3, 1))), "FinanceLedger.Project");
        Good(await Approve(site, bill)); await PostAll();
        var before = Good(await Projects(p => p.Project(site.Id, project, Books.Maker)));
        Assert.Equal((97_300m, 2_300m, 95_000m), (before.Cost, before.Expensed, before.Capital));

        Refused(await Send(site, Kind.ProjectFinish, Decide("Assets being built", Day(3, 1))), "FinanceLedger.Expense");
        Refused(await Send(site, Kind.ProjectFinish, Decide(null, Day(3, 1))), "FinanceLedger.Expense");
        var end = await Book(site, Kind.ProjectFinish, Decide("Property, plant and equipment at cost", Day(3, 1)));
        Assert.Equal(new Dictionary<string, decimal>
        {
            ["Suppliers"] = -97_300, ["Property, plant and equipment at cost"] = 95_000, ["Salaries and staff costs"] = 2_000, ["Administration"] = 300,
        }.OrderBy(item => item.Key), (await Books.Balances(site.Id, End)).OrderBy(item => item.Key));
        var after = Good(await Projects(p => p.Project(site.Id, project, Books.Maker)));
        Assert.Equal((97_300m, 2_300m, 0m, true), (after.Cost, after.Expensed, after.Capital, after.IsClosed));
        Refused(await Send(site, Kind.ServiceBill, await Bill(site, "E-3", Day(3, 2), Books.Dollar, Cost(site, "Training", 1, Day(3, 2), Books.Dollar, project))), "FinanceLedger.Expense");
        Refused(await Projects(p => p.Save(site.Id, project, wanted, Books.Maker)), "FinanceLedger.Changed");

        // The bill stands under the asset, so the end must go first. Then the project is open again.
        Refused(await Books.Ledger(async l => await l.Reverse(site.Id, (await See(site, bill)).Entry.Id, new() { RequestId = Guid.NewGuid(), Date = Day(3, 5), Reason = "X" }, Books.Maker)), "FinanceLedger.ExpenseUsed");
        await TakeBack(site, (await See(site, end)).Entry.Id, Day(3, 5));
        var again = Good(await Projects(p => p.Project(site.Id, project, Books.Maker)));
        Assert.Equal((95_000m, false, Status.Reversed), (again.Capital, again.IsClosed, (await See(site, end)).Status));
        await Proof(site, Day(1, 10), Day(2, 10), Day(3, 1), Day(3, 5));
    }

    private protected async Task<decimal> Balance(Site site, string account, DateOnly? asOf = null) => (await Books.Balances(site.Id, asOf ?? End)).GetValueOrDefault(account);
}
