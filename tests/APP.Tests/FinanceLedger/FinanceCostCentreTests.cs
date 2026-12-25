using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;

namespace APP.Tests.FinanceLedger;

public abstract class FinanceCostCentreRules : FinanceEventRules
{
    private protected static readonly DateOnly Day = new(2026, 3, 5);
    private protected async Task<T> Centres<T>(Func<FinanceCostCentres, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private protected async Task<Guid> Centre(string code, Guid? company = null, Guid? manager = null, Guid? department = null) =>
        Good(await Centres(c => c.Create(company ?? Books.Company, new() { Code = code, Name = code + " team", ManagerId = manager, DepartmentId = department }, Books.Maker)));
    private protected CreateFinanceEntryLineRequest On(Guid? centre, CreateFinanceEntryLineRequest line) { line.CostCentreId = centre; return line; }

    protected async Task An_entry_line_can_name_a_cost_centre_and_a_reversal_keeps_it()
    {
        await Books.Account("Bank", FinanceAccountType.Asset); var travel = await Books.Account("Travel", FinanceAccountType.Expense);
        var quality = await Centre("qc");
        var posted = await Books.Post(Day, On(quality, Books.Dr("Travel", 60)), Books.Dr("Travel", 40), Books.Cr("Bank", 100));
        var entry = Good(await Books.Ledger(l => l.Entry(Books.Company, posted, Books.Maker)));
        Assert.Equal(["QC qc team", null, null], entry.Lines.Select(line => line.CostCentre));
        async Task<(decimal, int)> Lines(Guid? centre, bool without = false)
        {
            await using var db = Books.Open();
            var found = Good(await new FinanceStatements(db).Movements(Books.Company, travel, null, End, 1, 20, Books.Maker, centre, without));
            return (found.Closing, found.TotalRecordCount);
        }
        Assert.Equal([(100m, 2), (60m, 1), (40m, 1)], [await Lines(null), await Lines(quality), await Lines(null, true)]);
        var back = Good(await Books.Ledger(l => l.Reverse(Books.Company, posted, new() { RequestId = Guid.NewGuid(), Date = Day, Reason = "Mistake" }, Books.Maker)));
        Good(await Books.Ledger(l => l.Approve(Books.Company, back, Books.Checker)));
        Assert.Equal([(0m, 4), (0m, 2), (0m, 2)], [await Lines(null), await Lines(quality), await Lines(null, true)]);
    }

    protected async Task A_line_refuses_a_closed_foreign_or_misplaced_cost_centre_and_one_that_is_missing_where_needed()
    {
        await Books.Account("Bank", FinanceAccountType.Asset); var travel = await Books.Account("Travel", FinanceAccountType.Expense); var owed = await Books.Account("Suppliers", FinanceAccountType.Liability);
        var other = await Books.NewCompany("Other " + Guid.NewGuid().ToString("N")[..6], Books.Dollar);
        var own = await Centre("A1"); var foreign = await Centre("A1", other);
        async Task<SHARED.Result<Guid>> Enter(Guid? centre) => await Books.Ledger(l => l.Create(Books.Company, Request(Day, On(centre, Books.Dr("Travel", 5)), Books.Cr("Bank", 5)), Books.Maker));
        Good(await Enter(null)); Refused(await Enter(foreign), "FinanceLedger.CostCentre");
        Good(await Books.Setup(s => s.RenameAccount(Books.Company, travel, new() { Name = "Travel", NeedsCostCentre = true, Version = 0 }, Books.Maker)));
        Refused(await Enter(null), "FinanceLedger.CostCentre");
        var waiting = Good(await Enter(own));
        EditFinanceCostCentreRequest Close(int version, bool closed = true) => new() { Name = "Quality", IsClosed = closed, Version = version };
        Refused(await Centres(c => c.Edit(Books.Company, own, Close(0), Books.Maker)), "FinanceLedger.CostCentreWaiting");
        Good(await Books.Ledger(l => l.Approve(Books.Company, waiting, Books.Checker)));
        Good(await Centres(c => c.Edit(Books.Company, own, Close(0), Books.Maker)));
        Refused(await Enter(own), "FinanceLedger.CostCentreClosed"); Refused(await Centres(c => c.Edit(Books.Company, own, Close(0), Books.Maker)), "FinanceLedger.Changed");
        Good(await Centres(c => c.Edit(Books.Company, own, Close(1, false), Books.Maker))); Good(await Enter(own));
        // A balance of a supplier belongs to the whole company.
        Good(await Books.Setup(s => s.SetAccountRole(Books.Company, owed, new() { Role = FinanceAccountRole.Suppliers, Version = 0 }, Books.Maker)));
        var supplier = await Books.Party("Vendor");
        var line = On(own, Books.Cr("Suppliers", 5)); line.PartyId = supplier;
        Refused(await Books.Ledger(l => l.Create(Books.Company, Request(Day, On(own, Books.Dr("Travel", 5)), line), Books.Maker)), "FinanceLedger.CostCentre");
    }

    protected async Task An_amount_of_a_fact_brings_its_cost_centre_to_the_entry()
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        var plant = await Centre("PLANT", id); var lab = await Centre("LAB", id);
        FinanceEvent Cost(string key, params (decimal Amount, Guid? Centre)[] amounts) => new()
        {
            CompanyId = id, Type = FinanceEventType.OverheadCostIncurred, SourceKey = key, EffectKey = key, Reference = key, Date = Day, Description = key, CreatedById = Books.Maker,
            Amounts = [.. amounts.Select(item => new FinanceEventAmount { Name = FinanceEventTypes.Amounts[FinanceEventType.OverheadCostIncurred][0], Amount = item.Amount, CurrencyId = Books.Dollar, CostCentreId = item.Centre })],
        };
        Assert.True(await Fact(f => f.Record(Cost("OH-1", (70, plant), (30, lab), (5, null)))));
        await PostAll();
        var fact = await Read(id, "OH-1"); Assert.Null(fact.WaitReason);
        var lines = Good(await Books.Ledger(l => l.Entry(id, fact.Entry.Id, Books.Maker))).Lines;
        Assert.Equal([("PLANT PLANT team", 70m), ("LAB LAB team", 30m), (null, 5m)], lines.Where(line => line.Debit > 0).Select(line => (line.CostCentre, line.Debit)));
        Assert.All(lines.Where(line => line.Credit > 0), line => Assert.Null(line.CostCentre));
        // A closed cost centre makes the fact wait, and it goes through once it is open again.
        Good(await Centres(c => c.Edit(id, lab, new() { Name = "Laboratory", IsClosed = true, Version = 0 }, Books.Maker)));
        await Fact(f => f.Record(Cost("OH-2", (9, lab)))); await PostAll();
        Assert.Contains("LAB Laboratory is closed", (await Read(id, "OH-2")).WaitReason);
        Good(await Centres(c => c.Edit(id, lab, new() { Name = "Laboratory", Version = 1 }, Books.Maker))); await PostAll();
        Assert.Equal(FinanceEventStatus.Posted, (await Read(id, "OH-2")).Status);
    }

    protected async Task Cost_centres_need_their_own_key_membership_and_one_department_each()
    {
        var department = Guid.NewGuid();
        await using (var db = Books.Open()) { db.Departments.Add(new Department { Id = department, Name = "Quality control", Code = "QC" + department, CreatedAt = DateTime.UtcNow }); await db.SaveChangesAsync(); }
        var own = await Centre("QC", department: department, manager: Books.Checker);
        var row = Assert.Single(Good(await Centres(c => c.List(Books.Company, Books.Maker))));
        Assert.Equal(("QC", "Quality control", "Ledger Person", false), (row.Code, row.Department, row.Manager, row.IsClosed));
        await using (var db = Books.Open()) Assert.Equal((own, (Guid?)null), (await FinanceCostCentres.OfDepartment(db, Books.Company, department), await FinanceCostCentres.OfDepartment(db, Books.Company, Guid.NewGuid())));
        Assert.Contains(Good(await Centres(c => c.Choices(Books.Company, Books.Maker))).Departments, item => item.Id == department);
        CreateFinanceCostCentreRequest New(string code, Guid? of = null, Guid? by = null) => new() { Code = code, Name = "Name", DepartmentId = of, ManagerId = by };
        var outsider = await Books.Person(Keys); var viewer = await Books.Person(PermissionKeys.CanViewFinanceCostCentres);
        Good(await Books.Setup(s => s.SetMembers(Books.Company, new() { UserIds = [Books.Maker, Books.Checker, viewer] }, Books.Maker)));
        Refused(await Centres(c => c.Create(Books.Company, New("qc"), Books.Maker)), "FinanceLedger.CostCentreCode"); Refused(await Centres(c => c.Create(Books.Company, New("a b"), Books.Maker)), "FinanceLedger.CostCentreCode");
        Refused(await Centres(c => c.Create(Books.Company, New("QC2", department), Books.Maker)), "FinanceLedger.Department"); Refused(await Centres(c => c.Create(Books.Company, New("QC2", by: outsider), Books.Maker)), "FinanceLedger.Manager");
        Refused(await Centres(c => c.Create(Books.Company, New("QC2"), viewer)), "FinanceLedger.Permission"); Refused(await Centres(c => c.Create(Books.Company, New("QC2"), outsider)), "FinanceLedger.Company");
        Refused(await Centres(c => c.Edit(Books.Company, own, new() { Name = "X" }, viewer)), "FinanceLedger.Permission"); Refused(await Centres(c => c.List(Books.Company, outsider)), "FinanceLedger.Company");
        Refused(await Centres(c => c.Choices(Books.Company, outsider)), "FinanceLedger.Company");
        var other = await Books.NewCompany("Second " + Guid.NewGuid().ToString("N")[..6], Books.Dollar);
        Refused(await Centres(c => c.Edit(other, own, new() { Name = "X" }, Books.Maker)), "FinanceLedger.CostCentre");
    }
}

public class FinanceCostCentreTests : FinanceCostCentreRules, IAsyncLifetime
{
    private readonly DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    public Task InitializeAsync() { Books = new(options); return Books.Start(); }
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact] public Task On_entries() => An_entry_line_can_name_a_cost_centre_and_a_reversal_keeps_it();
    [Fact] public Task Refusals() => A_line_refuses_a_closed_foreign_or_misplaced_cost_centre_and_one_that_is_missing_where_needed();
    [Fact] public Task On_facts() => An_amount_of_a_fact_brings_its_cost_centre_to_the_entry();
    [Fact] public Task Keys_and_membership() => Cost_centres_need_their_own_key_membership_and_one_department_each();
}

public class FinanceCostCentrePostgresTests(FinanceLedgerDatabase database) : FinanceCostCentreRules, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }

    [FinanceLedgerPostgresFact] public Task On_entries() => Run(An_entry_line_can_name_a_cost_centre_and_a_reversal_keeps_it);
    [FinanceLedgerPostgresFact] public Task Refusals() => Run(A_line_refuses_a_closed_foreign_or_misplaced_cost_centre_and_one_that_is_missing_where_needed);
    [FinanceLedgerPostgresFact] public Task On_facts() => Run(An_amount_of_a_fact_brings_its_cost_centre_to_the_entry);
    [FinanceLedgerPostgresFact] public Task Keys_and_membership() => Run(Cost_centres_need_their_own_key_membership_and_one_department_each);

    [FinanceLedgerPostgresFact]
    public Task Direct_sql_cannot_misuse_a_cost_centre() => Run(async () =>
    {
        async Task Stopped(string sql)
        {
            await using var db = database.Open();
            Assert.Equal("FL001", (await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql))).SqlState);
        }
        await Books.Account("Bank", FinanceAccountType.Asset); var travel = await Books.Account("Travel", FinanceAccountType.Expense);
        var own = await Centre("A1"); var other = await Books.NewCompany("Other " + Guid.NewGuid().ToString("N")[..6], Books.Dollar); var foreign = await Centre("A1", other);
        await Stopped($"""UPDATE "FinanceCostCentres" SET "Code" = 'B1' WHERE "Id" = '{own}'"""); await Stopped($"""DELETE FROM "FinanceCostCentres" WHERE "Id" = '{own}'""");
        var posted = await Books.Post(Day, On(own, Books.Dr("Travel", 5)), Books.Cr("Bank", 5));
        await Stopped($"""UPDATE "FinanceEntryLines" SET "CostCentreId" = NULL WHERE "EntryId" = '{posted}'""");
        var waiting = Good(await Books.Ledger(l => l.Create(Books.Company, Request(Day, Books.Dr("Travel", 5), Books.Cr("Bank", 5)), Books.Maker)));
        await Stopped($"""
            INSERT INTO "FinanceEntryLines" ("Id", "EntryId", "Order", "AccountId", "Debit", "Credit", "CurrencyId", "CurrencyAmount", "CostCentreId")
            VALUES (gen_random_uuid(), '{waiting}', 9, '{travel}', 5, 0, '{Books.Dollar}', 5, '{foreign}')
            """);
        // A reversal that would take the amount from another part of the company.
        var reversal = Guid.NewGuid();
        await using (var db = database.Open()) await db.Database.ExecuteSqlRawAsync($"""
            INSERT INTO "FinanceEntries" ("Id", "CompanyId", "RequestId", "Date", "PeriodId", "Reason", "Status", "ReversesEntryId", "CreatedAt", "CreatedById")
            SELECT '{reversal}', "CompanyId", gen_random_uuid(), "Date", "PeriodId", 'Back', 0, "Id", now(), "CreatedById" FROM "FinanceEntries" WHERE "Id" = '{posted}';
            INSERT INTO "FinanceEntryLines" ("Id", "EntryId", "Order", "AccountId", "Debit", "Credit", "CurrencyId", "CurrencyAmount")
            SELECT gen_random_uuid(), '{reversal}', "Order", "AccountId", "Credit", "Debit", "CurrencyId", "CurrencyAmount" FROM "FinanceEntryLines" WHERE "EntryId" = '{posted}';
            """);
        await Stopped($"""UPDATE "FinanceEntries" SET "Status" = 1, "Number" = 99, "DecidedAt" = now(), "DecidedById" = '{Books.Checker}' WHERE "Id" = '{reversal}'""");
    });
}
