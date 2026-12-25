using APP.Tests.ApprovedVendorLists;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;

namespace APP.Tests.FinanceLedger;

public sealed class FinanceLedgerPostgresFactAttribute : FactAttribute
{
    public const string Variable = "ORYX_FINANCE_LEDGER_TEST_CONNECTION";
    public FinanceLedgerPostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable))) Skip = "Requires a local PostgreSQL role allowed to create disposable databases.";
    }
}

/// <summary>One disposable database: the whole model, with the ledger tables made by the real migration.</summary>
public sealed class FinanceLedgerDatabase : IAsyncLifetime
{
    /// <summary>Making the whole model locks thousands of objects. Several at once run a server with default settings out of locks.</summary>
    private static readonly SemaphoreSlim OneAtATime = new(1);
    private readonly string admin = Environment.GetEnvironmentVariable(FinanceLedgerPostgresFactAttribute.Variable);
    private readonly string name = "oryx_ledger_" + Guid.NewGuid().ToString("N");
    /// <summary>The newest migration of the ledger. Change it here only, when a migration touches the ledger tables again; its name must contain "_AddFinance".</summary>
    public const string Newest = "_AddFinanceGroupGoods";
    public string Connection { get; private set; }
    public DbContextOptions<ApplicationDbContext> Options { get; private set; }

    public ApplicationDbContext Open() => new(Options, new AvlActor());

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(admin)) return;
        await Admin($"CREATE DATABASE {name}");
        Connection = new NpgsqlConnectionStringBuilder(admin) { Database = name, MaxPoolSize = 40 }.ConnectionString;
        Options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(Connection).Options;
        await using var db = Open();
        await OneAtATime.WaitAsync();
        try { await db.Database.EnsureCreatedAsync(); } finally { OneAtATime.Release(); }
        await db.Database.ExecuteSqlRawAsync("""
            DROP TABLE "FinanceGroupGoodsLinks", "FinanceRebateCredits", "FinanceRebateChanges", "FinanceRebateClaims", "FinanceRebateAgreements", "FinanceCovenantTests", "FinanceCovenants", "FinanceFundingPayments", "FinanceFundingSettings", "FinanceFundingMoves", "FinanceFundingSteps", "FinanceFundingDocuments", "FinanceFundingOrders", "FinanceFundingTerms", "FinanceFundings", "FinanceFacilityLimits", "FinanceFacilities", "FinanceGroups", "FinanceGroupMembers", "FinanceGroupCompanies", "FinanceOwnershipChanges", "FinanceGroupRates", "FinanceGroupInflations", "FinanceGroupAccounts", "FinanceGroupAccountMatches", "FinanceDealings", "FinanceDealingParts", "FinanceDealingPostings", "FinanceGroupEntries", "FinanceGroupReports", "FinanceCommitments", "FinanceBudgetRules", "FinanceBudgetLines", "FinanceBudgets", "FinancePayrolls", "FinancePayItems", "FinancePayDepartments", "FinancePayrollGroupChanges", "FinanceStaffProvisions", "FinanceAssetRules", "FinanceAssetClasses", "FinanceAssets", "FinanceAssetTerms", "FinanceAssetChanges", "FinanceAssetMoves", "FinanceAssetRuns", "FinanceAssetTaxItems", "FinanceAssetTaxYears", "FinanceAssetCounts", "FinanceAssetCountLines", "FinanceLeases", "FinanceLeaseTerms", "FinanceLeaseChanges", "FinanceLeaseMoves", "FinanceExpenseMoves", "FinancePrepaidCosts", "FinanceExpenseLines", "FinanceExpenseDocuments", "FinanceExpenseReceipts", "FinancePettyCashBoxes", "FinanceProjects", "FinanceTravelAllowances", "FinanceExpenseSettings", "FinanceExpenseCategories", "FinanceMoneyRequests", "FinancePaymentFileSetups", "FinancePaymentSettings", "FinanceBankReconciliations", "FinanceBankMatchLines", "FinanceBankMatches", "FinanceBankStatementLines", "FinanceBankStatements", "FinanceReceipts", "FinancePaymentItems", "FinancePayments", "FinancePaymentRuns", "FinancePaymentHolds", "FinancePartyBankDetails", "FinanceBankAccounts", "FinanceTaxReturnLines", "FinanceTaxPayments", "FinanceTaxReturns", "FinanceIncomeTaxPapers", "FinanceTaxLines", "FinanceTaxCodes", "FinanceTaxParties", "FinanceTaxAccountLabels", "FinanceSettingChanges", "FinanceCloseSignatures", "FinancePeriodClosings", "FinancePeriodReopenings", "FinanceStockMoves", "FinanceLots", "FinanceProductionRates", "FinanceMatchLines", "FinanceMatches", "FinanceEntryLines", "FinanceCostCentres", "FinanceEntries", "FinanceEvents", "FinancePostingRules", "FinanceRates", "FinanceAccounts", "FinancePeriods", "FinanceCompanyMembers", "FinanceParties", "FinanceCompanies", "FinanceDailyChecks", "FinanceDailyFacts", "FinanceDailyLinks", "FinanceBatchHours", "FinanceWriteOffRecoveries", "FinanceWriteOffs", "FinanceLossRuns", "FinanceLossRates", "FinanceDisputes", "FinanceReminders", "FinanceReminderLevels", "FinanceCollectionNotes", "FinanceCreditChecks", "FinanceCreditReleases", "FinanceCreditLimits", "FinanceCreditRules";
            CREATE TABLE "__EFMigrationsHistory" ("MigrationId" varchar(150) PRIMARY KEY, "ProductVersion" varchar(32) NOT NULL);
            """);
        await Migrate(db, up: true);
    }

    public static async Task Migrate(ApplicationDbContext db, bool up)
    {
        var migrations = db.Database.GetMigrations().ToList();
        // From the first ledger migration to the newest one.
        // Migrations of other modules between them are left out: the model this database was made from already has them.
        var first = migrations.FindIndex(id => id.EndsWith("_AddFinanceLedger"));
        var last = migrations.FindIndex(id => id.EndsWith(Newest));
        var steps = Enumerable.Range(first, last - first + 1).Where(index => migrations[index].Contains("_AddFinance"));
        var migrator = db.GetService<IMigrator>();
        foreach (var index in up ? steps : steps.Reverse())
            await db.Database.ExecuteSqlRawAsync(up ? migrator.GenerateScript(migrations[index - 1], migrations[index]) : migrator.GenerateScript(migrations[index], migrations[index - 1]));
    }

    /// <summary>Closes the month straight in the database, with the record the database asks for and without the checks of the close page.</summary>
    public static async Task Close(DbContextOptions<ApplicationDbContext> options, Guid company, int month, Guid person)
    {
        await using var db = new ApplicationDbContext(options, new AvlActor()); await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "FinancePeriodClosings" ("Id", "CompanyId", "PeriodId", "Round", "LastEntryNumber", "Tasks", "CreatedAt", "CreatedById")
            SELECT gen_random_uuid(), company."Id", period."Id", 0, company."LastEntryNumber", '[]', now(), {person}
            FROM "FinancePeriods" period JOIN "FinanceCompanies" company ON company."Id" = period."CompanyId" WHERE company."Id" = {company} AND period."Number" = {month}
            """);
        await db.Database.ExecuteSqlInterpolatedAsync($"""UPDATE "FinancePeriods" SET "Status" = 2 WHERE "CompanyId" = {company} AND "Number" = {month}""");
        await transaction.CommitAsync();
    }

    public async Task DisposeAsync()
    {
        if (string.IsNullOrWhiteSpace(admin)) return;
        NpgsqlConnection.ClearAllPools();
        await Admin($"DROP DATABASE IF EXISTS {name} WITH (FORCE)");
    }

    private async Task Admin(string sql)
    {
        await using var connection = new NpgsqlConnection(admin); await connection.OpenAsync();
        await new NpgsqlCommand(sql, connection).ExecuteNonQueryAsync();
    }
}

public class FinanceLedgerPostgresTests(FinanceLedgerDatabase database) : IClassFixture<FinanceLedgerDatabase>
{
    private static readonly DateOnly Day = new(2026, 1, 15);

    private async Task<FinanceLedgerFixture> Books()
    {
        var books = new FinanceLedgerFixture(database.Options);
        await books.Start(); await books.Account("Bank", FinanceAccountType.Asset); await books.Account("Equity", FinanceAccountType.Equity);
        return books;
    }

    private async Task Sql(FormattableString sql) { await using var db = database.Open(); await db.Database.ExecuteSqlInterpolatedAsync(sql); }

    private async Task Refused(FormattableString sql) =>
        Assert.Equal("FL001", (await Assert.ThrowsAsync<PostgresException>(() => Sql(sql))).SqlState);

    [FinanceLedgerPostgresFact]
    public async Task Pharmaceutical_example_gives_the_exact_closing_balances()
    {
        var books = new FinanceLedgerFixture(database.Options); await books.Start();
        Assert.Equal(PharmaceuticalClosing.OrderBy(pair => pair.Key), (await books.PharmaceuticalExample()).OrderBy(pair => pair.Key));
    }

    [FinanceLedgerPostgresFact]
    public async Task Direct_sql_cannot_change_remove_or_add_to_a_posted_entry()
    {
        var books = await Books();
        var posted = await books.Post(Day, books.Dr("Bank", 100), books.Cr("Equity", 100));
        await Refused($"""UPDATE "FinanceEntries" SET "Reason" = 'Changed' WHERE "Id" = {posted}""");
        await Refused($"""UPDATE "FinanceEntries" SET "Status" = 0 WHERE "Id" = {posted}""");
        await Refused($"""UPDATE "FinanceEntryLines" SET "Debit" = 1 WHERE "EntryId" = {posted}""");
        await Refused($"""DELETE FROM "FinanceEntryLines" WHERE "EntryId" = {posted}""");
        await Refused($"""DELETE FROM "FinanceEntries" WHERE "Id" = {posted}""");
        await Refused($"""TRUNCATE "FinanceEntries" CASCADE""");
        await Refused($"""
            INSERT INTO "FinanceEntryLines" ("Id", "EntryId", "Order", "AccountId", "Debit", "Credit", "CurrencyId", "CurrencyAmount")
            VALUES (gen_random_uuid(), {posted}, 3, {books.Accounts["Bank"]}, 5, 0, {books.Dollar}, 5)
            """);
        await Refused($"""UPDATE "FinanceCompanies" SET "LedgerCurrencyId" = {books.Cedi} WHERE "Id" = {books.Company}""");
        await Refused($"""UPDATE "FinanceAccounts" SET "Type" = 4 WHERE "Id" = {books.Accounts["Bank"]}""");
        await Refused($"""UPDATE "FinancePeriods" SET "EndDate" = '2027-01-01' WHERE "CompanyId" = {books.Company} AND "Number" = 12""");
        Assert.Equal(100, (await books.Balances(books.Company, Day))["Bank"]);
    }

    [FinanceLedgerPostgresFact]
    public async Task Direct_sql_cannot_post_an_unbalanced_own_misdated_or_foreign_entry()
    {
        var books = await Books();
        async Task<Guid> Waiting() => Good(await books.Ledger(l => l.Create(books.Company, Request(Day, books.Dr("Bank", 100), books.Cr("Equity", 100)), books.Maker)));
        Task Line(Guid entry, Guid account, decimal debit, decimal credit) => Sql($"""
            INSERT INTO "FinanceEntryLines" ("Id", "EntryId", "Order", "AccountId", "Debit", "Credit", "CurrencyId", "CurrencyAmount")
            VALUES (gen_random_uuid(), {entry}, {Random.Shared.Next(10, int.MaxValue)}, {account}, {debit}, {credit}, {books.Dollar}, {debit + credit})
            """);
        FormattableString Approve(Guid entry, Guid person) => $"""
            UPDATE "FinanceEntries" SET "Status" = 1, "Number" = 999, "DecidedAt" = now(), "DecidedById" = {person} WHERE "Id" = {entry}
            """;

        var unbalanced = await Waiting(); await Line(unbalanced, books.Accounts["Bank"], 0.01m, 0);
        await Refused(Approve(unbalanced, books.Checker));
        // The service passes the database's refusal on as an ordinary answer.
        var answer = await books.Ledger(l => l.Approve(books.Company, unbalanced, books.Checker));
        Assert.Equal("FinanceLedger.Rule", answer.Errors[0].Code);
        Assert.Contains("does not balance", answer.Errors[0].Description);

        await Refused(Approve(await Waiting(), books.Maker));
        await Refused($"""UPDATE "FinanceEntries" SET "Date" = '2026-05-01' WHERE "Id" = {await Waiting()}""");

        var other = await books.NewCompany("Other " + Guid.NewGuid(), books.Dollar);
        var foreign = await books.Account("Other bank", FinanceAccountType.Asset, other);
        var mixed = await Waiting(); await Line(mixed, foreign, 5, 0); await Line(mixed, books.Accounts["Equity"], 0, 5);
        await Refused(Approve(mixed, books.Checker));

        var posted = await books.Post(Day, books.Dr("Bank", 7), books.Cr("Equity", 7));
        var reversal = Good(await books.Ledger(l => l.Reverse(books.Company, posted, new() { RequestId = Guid.NewGuid(), Date = Day, Reason = "Wrong" }, books.Maker)));
        await Line(reversal, books.Accounts["Bank"], 1, 0); await Line(reversal, books.Accounts["Equity"], 0, 1);
        await Refused(Approve(reversal, books.Checker));

        await Refused($"""
            INSERT INTO "FinanceEntries" ("Id", "CompanyId", "RequestId", "Date", "PeriodId", "Reason", "Status", "Number", "CreatedAt", "CreatedById")
            SELECT gen_random_uuid(), "CompanyId", gen_random_uuid(), "Date", "PeriodId", 'Straight in', 1, 5, now(), "CreatedById" FROM "FinanceEntries" WHERE "Id" = {posted}
            """);
        Assert.Equal(7, (await books.Balances(books.Company, Day))["Bank"]);
    }

    [FinanceLedgerPostgresFact]
    public async Task The_same_form_sent_twenty_times_at_once_makes_one_entry()
    {
        var books = await Books();
        var request = Request(Day, books.Dr("Bank", 10), books.Cr("Equity", 10));
        var ids = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => books.Ledger(l => l.Create(books.Company, request, books.Maker))));
        Assert.Single(ids.Select(Good).Distinct());
        await using var db = database.Open();
        Assert.Equal(1, await db.FinanceEntries.CountAsync(item => item.CompanyId == books.Company));
    }

    [FinanceLedgerPostgresFact]
    public async Task Approvals_at_the_same_time_post_once_each_with_numbers_that_follow()
    {
        var books = await Books();
        var ids = new List<Guid>();
        for (var i = 0; i < 12; i++) ids.Add(Good(await books.Ledger(l => l.Create(books.Company, Request(Day, books.Dr("Bank", 10), books.Cr("Equity", 10)), books.Maker))));
        var answers = await Task.WhenAll(ids.Concat(ids).Select(id => books.Ledger(l => l.Approve(books.Company, id, books.Checker))));
        Assert.Equal(12, answers.Count(answer => answer.IsSuccess));
        await using var db = database.Open();
        Assert.Equal(Enumerable.Range(1, 12), await db.FinanceEntries.Where(item => item.CompanyId == books.Company).OrderBy(item => item.Number).Select(item => item.Number!.Value).ToListAsync());
        Assert.Equal(120, (await books.Balances(books.Company, Day))["Bank"]);
    }

    [FinanceLedgerPostgresFact]
    public async Task The_migration_can_be_undone_and_applied_again()
    {
        var other = new FinanceLedgerDatabase(); await other.InitializeAsync();
        try
        {
            await using var db = other.Open();
            await FinanceLedgerDatabase.Migrate(db, up: false);
            Assert.Equal(0, await db.Database.SqlQueryRaw<int>("""
                SELECT ((SELECT count(*) FROM pg_proc WHERE proname LIKE 'finance\_%') + (SELECT count(*) FROM pg_tables WHERE tablename LIKE 'Finance%'
                    AND tablename IN ('FinanceGroupGoodsLinks', 'FinanceGroups', 'FinanceGroupMembers', 'FinanceGroupCompanies', 'FinanceOwnershipChanges', 'FinanceGroupRates', 'FinanceGroupInflations', 'FinanceGroupAccounts', 'FinanceGroupAccountMatches', 'FinanceDealings', 'FinanceDealingParts', 'FinanceDealingPostings', 'FinanceGroupEntries', 'FinanceGroupReports', 'FinancePayrolls', 'FinancePayItems', 'FinancePayDepartments', 'FinancePayrollGroupChanges', 'FinanceStaffProvisions', 'FinanceExpenseDocuments', 'FinanceExpenseMoves', 'FinancePettyCashBoxes', 'FinancePrepaidCosts', 'FinanceMoneyRequests', 'FinancePaymentFileSetups', 'FinancePaymentSettings', 'FinanceBankReconciliations', 'FinanceBankMatchLines', 'FinanceBankMatches', 'FinanceBankStatementLines', 'FinanceBankStatements', 'FinanceReceipts', 'FinancePaymentItems', 'FinancePayments', 'FinancePaymentRuns', 'FinancePaymentHolds', 'FinancePartyBankDetails', 'FinanceBankAccounts', 'FinanceCloseSignatures', 'FinancePeriodClosings', 'FinancePeriodReopenings', 'FinanceMatches', 'FinanceMatchLines', 'FinanceParties', 'FinanceEvents', 'FinancePostingRules', 'FinanceEntries', 'FinanceEntryLines', 'FinanceRates', 'FinanceAccounts', 'FinancePeriods', 'FinanceCompanies', 'FinanceCompanyMembers')))::int AS "Value"
                """).SingleAsync());
            await FinanceLedgerDatabase.Migrate(db, up: true);
            Assert.Equal(0, await db.RoleClaims.CountAsync());
        }
        finally { await other.DisposeAsync(); }
    }
}
