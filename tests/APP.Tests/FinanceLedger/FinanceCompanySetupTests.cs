using System.Security.Cryptography;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;

namespace APP.Tests.FinanceLedger;

public class FinancePackTests
{
    /// <summary>A released pack never changes. Add a new file with the next version instead of editing one, then list it here.</summary>
    [Fact]
    public void Released_packs_are_unchanged()
    {
        var released = new Dictionary<string, string>
        {
            ["ghana-v1"] = "80FFED658880C04D",
            ["ghana-v2"] = "14B80A648C5F842F",
            ["ghana-v3"] = "B066B87BF806C171",
            ["pharmaceutical-v1"] = "52858F90193C7D07",
            ["pharmaceutical-v2"] = "088ECEAE08E48A8E",
            ["pharmaceutical-v3"] = "071208EE0D103F43",
            ["pharmaceutical-v4"] = "4E3BDBA9DA2C859A",
            ["pharmaceutical-v5"] = "0B82B6F72589EA6C",
            ["pharmaceutical-v6"] = "A7B7D52E5B05B7AD",
            ["pharmaceutical-v7"] = "9FA7DDA648F64CA7",
            ["pharmaceutical-v8"] = "68020D358B620A37",
            ["trading-v1"] = "22BFAD1E04A8953A",
            ["trading-v2"] = "D87AF10D0B488EF2",
            ["trading-v3"] = "E7ADD91B5DD116C5",
            ["trading-v4"] = "DBB2D5761A3654FF",
            ["trading-v5"] = "8B262C6AC2BF801F",
            ["trading-v6"] = "3F1ED78871B808C3",
            ["trading-v7"] = "28B007A22ECCA067",
            ["trading-v8"] = "BB8BAB93F40D2A35",
        };
        var assembly = typeof(FinancePacks).Assembly;
        var files = assembly.GetManifestResourceNames().Where(name => name.StartsWith("FinancePacks/")).ToDictionary(name => name["FinancePacks/".Length..], name =>
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
            return Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(reader.ReadToEnd().ReplaceLineEndings("\n"))))[..16];
        });
        Assert.Equal(released.OrderBy(item => item.Key), files.OrderBy(item => item.Key));
    }

    [Fact]
    public void Each_pack_is_complete_and_says_nobody_reviewed_it()
    {
        Assert.Equal(["ghana", "pharmaceutical", "trading"], FinancePacks.LatestOfEach.Select(pack => pack.Key).Order());
        Assert.Equal(FinancePacks.All.Count, FinancePacks.All.DistinctBy(pack => (pack.Key, pack.Version)).Count());
        Assert.All(FinancePacks.All, pack =>
        {
            Assert.True(pack.Version > 0 && pack.Name.Length > 0 && pack.Description.Length > 0 && pack.Sources.Count > 0 && pack.Accounts.Count > 0);
            Assert.Null(pack.ReviewedBy);
            Assert.All(pack.Accounts, item => Assert.True(item.Number.All(char.IsAsciiDigit) && item.Name.Length is > 0 and <= 200));
        });
    }

    [Fact]
    public void Any_country_pack_fits_any_industry_pack()
    {
        foreach (var country in FinancePacks.LatestOfEach.Where(pack => pack.Kind == FinancePackKind.Country))
            foreach (var industry in FinancePacks.LatestOfEach.Where(pack => pack.Kind == FinancePackKind.Industry))
            {
                var accounts = country.Accounts.Concat(industry.Accounts).ToList();
                Assert.Equal(accounts.Count, accounts.DistinctBy(item => item.Number).Count());
                var uses = accounts.Where(item => item.Role is not null).Select(item => item.Role).ToList();
                Assert.Equal(uses.Count, uses.Distinct().Count());
            }
        // A document names that account itself, so no account is used for it.
        Assert.Equal(Enum.GetValues<FinanceAccountRole>().Except([FinanceAccountRole.NamedAccount]), FinancePacks.Latest("pharmaceutical").Accounts.Concat(FinancePacks.Latest("ghana").Accounts).Select(item => item.Role).OfType<FinanceAccountRole>().Order());
    }
}

public abstract class FinanceCompanySetupRules
{
    private static readonly DateOnly Day = new(2026, 1, 15), Later = new(2026, 2, 15);
    private protected FinanceLedgerFixture Books;

    private static void Refused<T>(Result<T> result, string code) { Assert.True(result.IsFailure); Assert.Equal(code, result.Errors[0].Code); }

    private async Task<Guid> Company(string industry, Guid currency, string country = "ghana")
    {
        var id = Good(await Books.Setup(s => s.CreateCompany(new() { LegalName = "Practice " + Guid.NewGuid().ToString("N")[..8], LedgerCurrencyId = currency, YearStart = new(2026, 1, 1), CountryPack = country, IndustryPack = industry }, Books.Maker)));
        Good(await Books.Setup(s => s.SetMembers(id, new() { UserIds = [Books.Maker, Books.Checker] }, Books.Maker)));
        return id;
    }

    private async Task<FinanceCompanyDto> Read(Guid id) => (await Books.Setup(s => s.Companies(Books.Maker))).Single(item => item.Id == id);

    private async Task<Dictionary<FinanceCheckCode, FinanceCheckState>> Checks(Guid id, DateOnly today) =>
        Good(await Books.Begin(s => s.Readiness(id, today, Books.Maker))).Checks.ToDictionary(item => item.Code, item => item.State);

    private EditFinanceCompanySettingsRequest Wanted(int version) => new()
    {
        LegalName = "Practice " + Guid.NewGuid().ToString("N")[..8], Address = " 1 Example Road ", TaxNumber = "T-1", InvoiceCurrencyId = Books.Dollar, TaxCurrencyId = Books.Cedi, RateMaxAgeDays = 7, Version = version,
    };

    /// <summary>Example 2 of FIN-PLAN-03 section 10: a trading company in cedis, with no account made by hand.</summary>
    protected async Task Two_companies_start_from_packs_alone()
    {
        var pharma = await Company("pharmaceutical", Books.Dollar);
        Assert.Equal(FinancePacks.Latest("pharmaceutical").Accounts.Count + FinancePacks.Latest("ghana").Accounts.Count, Good(await Books.Setup(s => s.Accounts(pharma, Books.Maker))).Count);

        var trader = await Company("trading", Books.Cedi);
        var uses = Good(await Books.Setup(s => s.Accounts(trader, Books.Maker))).Where(item => item.Role is not null).ToDictionary(item => item.Role!.Value, item => item);
        Assert.DoesNotContain(FinanceAccountRole.WorkInProgress, uses.Keys);
        await Books.Rate(12m, Day, trader); await Books.Rate(12.5m, Later, trader);
        var someone = await Books.Party("Someone", company: trader);
        CreateFinanceEntryLineRequest Line(FinanceAccountRole use, FinanceSide side, decimal amount, Guid? currency = null) => new() { PartyId = uses[use].Control is null ? null : someone, AccountId = uses[use].Id, Side = side, Amount = amount, CurrencyId = currency ?? Books.Cedi };
        CreateFinanceEntryLineRequest Dr(FinanceAccountRole use, decimal amount, Guid? currency = null) => Line(use, FinanceSide.Debit, amount, currency);
        CreateFinanceEntryLineRequest Cr(FinanceAccountRole use, decimal amount, Guid? currency = null) => Line(use, FinanceSide.Credit, amount, currency);
        await Books.Post(trader, Day, Dr(FinanceAccountRole.Bank, 50_000), Cr(FinanceAccountRole.Equity, 50_000));
        await Books.Post(trader, Day, Dr(FinanceAccountRole.FinishedStock, 1_000, Books.Dollar), Cr(FinanceAccountRole.Suppliers, 1_000, Books.Dollar));
        await Books.Post(trader, Day, Dr(FinanceAccountRole.Customers, 12_000), Dr(FinanceAccountRole.CostOfSales, 7_200), Cr(FinanceAccountRole.Revenue, 12_000), Cr(FinanceAccountRole.FinishedStock, 7_200));
        await Books.Post(trader, Later, Dr(FinanceAccountRole.Suppliers, 12_000), Dr(FinanceAccountRole.ExchangeDifference, 500), Cr(FinanceAccountRole.Bank, 1_000, Books.Dollar));
        await Books.Post(trader, Later, Dr(FinanceAccountRole.Bank, 12_000), Cr(FinanceAccountRole.Customers, 12_000));
        Assert.Equal(new Dictionary<string, decimal>
        {
            ["Bank"] = 49_500, ["Goods for resale"] = 4_800, ["Owners' capital"] = -50_000, ["Sales"] = -12_000, ["Cost of sales"] = 7_200, ["Exchange gains and losses"] = 500,
        }.OrderBy(item => item.Key), (await Books.Balances(trader, Later)).OrderBy(item => item.Key));
    }

    protected async Task A_pack_adds_what_is_missing_and_changes_nothing_else()
    {
        var id = Good(await Books.Setup(s => s.CreateCompany(new() { LegalName = "Blank " + Guid.NewGuid().ToString("N")[..8], LedgerCurrencyId = Books.Dollar, YearStart = new(2026, 1, 1) }, Books.Maker)));
        Task<Guid> Own(string number, string name, FinanceAccountType type) => Books.Setup(async s => Good(await s.CreateAccount(id, new() { Number = number, Name = name, Type = type }, Books.Maker)));
        var bank = await Own("77", "Our own bank", FinanceAccountType.Asset); await Own("1210", "Our own number", FinanceAccountType.Expense);
        Good(await Books.Setup(s => s.SetAccountRole(id, bank, new() { Role = FinanceAccountRole.Bank }, Books.Maker)));

        var shown = Good(await Books.Begin(s => s.PackChange(id, "pharmaceutical", Books.Maker)));
        Assert.Equal(["1000", "1210"], shown.Skipped.Select(item => item.Number).Order());
        Assert.Equal(2, Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).Count);

        ApplyFinancePackRequest request = new() { Key = "pharmaceutical", PackVersion = FinancePacks.Latest("pharmaceutical").Version, Version = 0 };
        Good(await Books.Begin(s => s.ApplyPack(id, request, Books.Maker)));
        var accounts = Good(await Books.Setup(s => s.Accounts(id, Books.Maker)));
        Assert.Equal(2 + shown.Added.Count, accounts.Count);
        Assert.Equal(("Our own bank", FinanceAccountRole.Bank), (accounts.Single(item => item.Number == "77").Name, accounts.Single(item => item.Number == "77").Role));
        Assert.Equal(("Our own number", FinanceAccountType.Expense), (accounts.Single(item => item.Number == "1210").Name, accounts.Single(item => item.Number == "1210").Type));
        // The skipped number leaves a use without an account, and the check says so.
        Assert.Equal(FinanceCheckState.Missing, (await Checks(id, Day))[FinanceCheckCode.AccountUses]);

        Refused(await Books.Begin(s => s.ApplyPack(id, request, Books.Maker)), "FinanceLedger.Changed");
        Refused(await Books.Begin(s => s.ApplyPack(id, new() { Key = "pharmaceutical", PackVersion = 2, Version = 1 }, Books.Maker)), "FinanceLedger.Changed");
        Assert.Empty(Good(await Books.Begin(s => s.ApplyPack(id, new() { Key = "pharmaceutical", PackVersion = FinancePacks.Latest("pharmaceutical").Version, Version = 1 }, Books.Maker))).Added);
        Assert.Equal(accounts.Count, Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).Count);
        Refused(await Books.Begin(s => s.ApplyPack(id, new() { Key = "moon", PackVersion = 1, Version = 2 }, Books.Maker)), "FinanceLedger.Pack");
        Refused(await Books.Setup(s => s.CreateCompany(new() { LegalName = "Swapped", LedgerCurrencyId = Books.Dollar, YearStart = new(2026, 1, 1), CountryPack = "trading" }, Books.Maker)), "FinanceLedger.Pack");
    }

    protected async Task Settings_are_checked_and_one_person_never_overwrites_another()
    {
        var id = await Company("trading", Books.Dollar);
        var request = Wanted(0);
        Good(await Books.Begin(s => s.EditSettings(id, request, Books.Maker)));
        var saved = await Read(id);
        Assert.Equal((request.LegalName, "1 Example Road", "T-1", Books.Dollar, Books.Cedi, 1), (saved.LegalName, saved.Address, saved.TaxNumber, saved.InvoiceCurrency.Id, saved.TaxCurrency.Id, saved.Version));
        Refused(await Books.Begin(s => s.EditSettings(id, Wanted(0), Books.Checker)), "FinanceLedger.Changed");
        // Posting moves the entry counter on the same row and must not look like a change of settings.
        var accounts = Good(await Books.Setup(s => s.Accounts(id, Books.Maker)));
        CreateFinanceEntryLineRequest Line(string number, FinanceSide side) => new() { AccountId = accounts.Single(item => item.Number == number).Id, Side = side, Amount = 5, CurrencyId = Books.Dollar };
        await Books.Post(id, Day, Line("1000", FinanceSide.Debit), Line("3000", FinanceSide.Credit));
        Assert.Equal(1, (await Read(id)).Version);
        foreach (var (change, code) in new (Action<EditFinanceCompanySettingsRequest>, string)[]
        {
            (item => item.LegalName = " ", "FinanceLedger.CompanyName"), (item => item.RateMaxAgeDays = 0, "FinanceLedger.RateMaxAge"), (item => item.TaxCurrencyId = Guid.NewGuid(), "FinanceLedger.Currency"),
            (item => item.TaxNumber = new string('9', 51), "FinanceLedger.TaxNumber"), (item => item.Address = new string('a', 501), "FinanceLedger.Address"),
        })
        {
            var wrong = Wanted(1); change(wrong);
            Refused(await Books.Begin(s => s.EditSettings(id, wrong, Books.Maker)), code);
        }
        var other = await Company("trading", Books.Dollar); var taken = Wanted(0); taken.LegalName = request.LegalName;
        Refused(await Books.Begin(s => s.EditSettings(other, taken, Books.Maker)), "FinanceLedger.CompanyName");
    }

    protected async Task Readiness_lists_what_is_missing_until_nothing_is()
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        var before = await Checks(id, Day);
        // Without a bank account there is nothing to agree with a statement, and a company alone never hears of a group. Loans and guarantees are checked once there is one, in FinanceFundingTests, and rebates once there is an approved agreement.
        Assert.Equal(Enum.GetValues<FinanceCheckCode>().Where(code => code is not (FinanceCheckCode.BankReconciliation or FinanceCheckCode.GroupAccounts or FinanceCheckCode.GroupDealings or FinanceCheckCode.LoanInterest or FinanceCheckCode.FundingDue or FinanceCheckCode.SupplierRebates)), before.Keys.Order());
        Assert.Equal([FinanceCheckCode.Details, FinanceCheckCode.Currencies], before.Where(item => item.Value == FinanceCheckState.Missing).Select(item => item.Key).Order());
        Good(await Books.Begin(s => s.EditSettings(id, Wanted(0), Books.Maker)));
        Assert.Equal([FinanceCheckCode.Rates], (await Checks(id, Day)).Where(item => item.Value == FinanceCheckState.Missing).Select(item => item.Key));
        await Books.Rate(12m, Day, id);
        var after = Good(await Books.Begin(s => s.Readiness(id, Day.AddDays(7), Books.Maker)));
        Assert.True(after.Ready);
        // Both people hold every key, so the overlap is shown but stops nothing; nobody has reviewed the packs.
        Assert.Equal([FinanceCheckCode.CountryPack, FinanceCheckCode.IndustryPack, FinanceCheckCode.EntryPeople, FinanceCheckCode.RatePeople, FinanceCheckCode.FirstEntry, FinanceCheckCode.ProductionRates, FinanceCheckCode.TaxCodes,
                FinanceCheckCode.BankAccounts, FinanceCheckCode.Budget, FinanceCheckCode.ExpenseSetup, FinanceCheckCode.PayrollSetup, FinanceCheckCode.CreditRule, FinanceCheckCode.LossRates],
            after.Checks.Where(item => item.State == FinanceCheckState.Attention).Select(item => item.Code).Order());
        Assert.False(Good(await Books.Begin(s => s.Readiness(id, Day.AddDays(8), Books.Maker))).Ready);
        Assert.Equal(FinanceCheckState.Attention, (await Checks(id, new(2027, 1, 1)))[FinanceCheckCode.OpenMonth]);

        // Alone, or beside someone whose account is disabled, a person cannot get anything approved.
        await using (var db = Books.Open()) { (await db.Users.SingleAsync(user => user.Id == Books.Checker)).IsDisabled = true; await db.SaveChangesAsync(); }
        Assert.Equal((FinanceCheckState.Missing, FinanceCheckState.Missing), ((await Checks(id, Day))[FinanceCheckCode.EntryPeople], (await Checks(id, Day))[FinanceCheckCode.RatePeople]));
        var clerk = await Books.Person(PermissionKeys.CanCreateFinanceEntry); var head = await Books.Person(PermissionKeys.CanApproveFinanceEntry);
        await using (var db = Books.Open())
        {
            db.FinanceCompanyMembers.RemoveRange(db.FinanceCompanyMembers.Where(item => item.CompanyId == id));
            db.FinanceCompanyMembers.AddRange(new[] { clerk, head }.Select(user => new FinanceCompanyMember { Id = Guid.NewGuid(), CompanyId = id, UserId = user, CreatedById = clerk, CreatedAt = DateTime.UtcNow }));
            await db.SaveChangesAsync();
        }
        Assert.Equal(FinanceCheckState.Ready, Good(await Books.Begin(s => s.Readiness(id, Day, clerk))).Checks.Single(item => item.Code == FinanceCheckCode.EntryPeople).State);
    }

    protected async Task People_outside_the_company_see_and_change_nothing()
    {
        var id = await Company("trading", Books.Dollar); var outsider = await Books.Person(Keys);
        Refused(await Books.Begin(s => s.Readiness(id, Day, outsider)), "FinanceLedger.Company");
        Refused(await Books.Begin(s => s.PackChange(id, "ghana", outsider)), "FinanceLedger.Company");
        Refused(await Books.Begin(s => s.ApplyPack(id, new() { Key = "ghana", PackVersion = 3 }, outsider)), "FinanceLedger.Company");
        Refused(await Books.Begin(s => s.EditSettings(id, Wanted(0), outsider)), "FinanceLedger.Company");
        var noKey = await Books.Person(Keys.Where(key => key != PermissionKeys.CanEditFinanceCompanySettings).ToArray());
        Good(await Books.Setup(s => s.SetMembers(id, new() { UserIds = [Books.Maker, noKey] }, Books.Maker)));
        Refused(await Books.Begin(s => s.ApplyPack(id, new() { Key = "ghana", PackVersion = 3 }, noKey)), "FinanceLedger.Permission");
    }
}

public class FinanceCompanySetupTests : FinanceCompanySetupRules, IAsyncLifetime
{
    public Task InitializeAsync()
    {
        Books = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        return Books.Start();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact] public Task Packs_start_companies() => Two_companies_start_from_packs_alone();
    [Fact] public Task Packs_only_add() => A_pack_adds_what_is_missing_and_changes_nothing_else();
    [Fact] public Task Settings() => Settings_are_checked_and_one_person_never_overwrites_another();
    [Fact] public Task Readiness() => Readiness_lists_what_is_missing_until_nothing_is();
    [Fact] public Task Outsiders() => People_outside_the_company_see_and_change_nothing();
}

/// <summary>The same rules on real PostgreSQL, with the tables and triggers made by the migrations.</summary>
public class FinanceCompanySetupPostgresTests(FinanceLedgerDatabase database) : FinanceCompanySetupRules, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }

    [FinanceLedgerPostgresFact] public Task Packs_start_companies() => Run(Two_companies_start_from_packs_alone);
    [FinanceLedgerPostgresFact] public Task Packs_only_add() => Run(A_pack_adds_what_is_missing_and_changes_nothing_else);
    [FinanceLedgerPostgresFact] public Task Settings() => Run(Settings_are_checked_and_one_person_never_overwrites_another);
    [FinanceLedgerPostgresFact] public Task Readiness() => Run(Readiness_lists_what_is_missing_until_nothing_is);
    [FinanceLedgerPostgresFact] public Task Outsiders() => Run(People_outside_the_company_see_and_change_nothing);

    [FinanceLedgerPostgresFact]
    public Task A_pack_applied_by_many_at_once_adds_its_accounts_once() => Run(async () =>
    {
        var id = Good(await Books.Setup(s => s.CreateCompany(new() { LegalName = "Busy " + Guid.NewGuid().ToString("N")[..8], LedgerCurrencyId = Books.Dollar, YearStart = new(2026, 1, 1) }, Books.Maker)));
        var answers = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Books.Begin(s => s.ApplyPack(id, new() { Key = "trading", PackVersion = FinancePacks.Latest("trading").Version }, Books.Maker))));
        Assert.Single(answers, answer => answer.IsSuccess);
        Assert.Equal(FinancePacks.Latest("trading").Accounts.Count, Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).Count);
    });
}
