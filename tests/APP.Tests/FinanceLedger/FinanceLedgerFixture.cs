using APP.Services.FinanceLedger;
using APP.Tests.ApprovedVendorLists;
using APP.Utils;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace APP.Tests.FinanceLedger;

/// <summary>Two people who can do everything in the ledger, a dollar and a cedi, on whichever database is given.</summary>
internal sealed class FinanceLedgerFixture(DbContextOptions<ApplicationDbContext> options)
{
    private static int claim = 700_000;
    public static readonly string[] Keys = typeof(PermissionKeys).GetFields().Select(field => field.GetRawConstantValue() as string)
        .Where(key => key is not null && key.StartsWith("Can") && key.Contains("Finance") &&
            new[] { "FinanceCompan", "FinanceAccount", "FinanceRate", "FinanceEntr", "FinanceStatements", "FinanceWaiting", "FinancePosting", "FinanceSample", "FinancePractice", "FinancePayable", "FinanceReceivable", "FinancePayment", "FinanceAllocation", "FinanceParty", "FinanceParties", "FinanceStock", "FinanceProduction", "FinanceClose", "FinancePeriod", "FinanceRevaluation", "FinanceYear", "FinanceSettings", "FinanceTax", "FinanceIncomeTax", "FinanceBank", "FinanceReceipt", "FinanceCash", "FinanceExpense", "FinanceStaffAdvance", "FinanceAdvanceReturn", "FinancePettyCash", "FinanceServiceBill", "FinancePrepaid", "FinanceProject", "FinanceTravel", "FinanceAsset", "FinanceLease", "FinanceDepreciation", "FinancePayroll", "FinanceStaffProvision", "FinanceLabourCost", "FinanceTrace", "FinanceRecall", "FinanceBatch", "FinanceCostCentre", "FinanceBudget", "FinanceOwnBudget", "FinanceForecast", "FinanceOverBudget", "FinanceGroup", "FinanceFacilit", "FinanceLoan", "FinanceTradeCredit", "FinanceTradeDocument", "FinanceGuarantee", "FinanceBankFee", "FinanceMargin", "FinanceFunding", "FinanceCovenant", "FinanceRebate", "FinanceDaily", "MissingFinanceFact", "FinanceCredit", "FinanceDeliveryCredit", "FinanceCollection", "FinancePromise", "FinanceReminder", "FinanceCustomerStatement", "FinanceDispute", "FinanceExpectedLoss", "FinanceLossRates", "FinanceWriteOff" }.Any(key.Contains)).ToArray();

    public readonly Guid Dollar = Guid.NewGuid(), Cedi = Guid.NewGuid();
    public Guid Maker, Checker, Company;
    public readonly Dictionary<string, Guid> Accounts = [];

    public ApplicationDbContext Open() => new(options, new AvlActor());

    public async Task<T> Setup<T>(Func<FinanceLedgerSetupService, Task<T>> work) { await using var db = Open(); return await work(new(db)); }

    public async Task<T> Begin<T>(Func<FinanceCompanySetupService, Task<T>> work) { await using var db = Open(); return await work(new(db)); }

    public async Task<T> Ledger<T>(Func<FinanceLedgerService, Task<T>> work) { await using var db = Open(); return await work(new(db)); }

    public async Task<Guid> Person(params string[] keys)
    {
        await using var db = Open();
        var id = Guid.NewGuid(); var role = Guid.NewGuid();
        db.Users.Add(new User { Id = id, UserName = id.ToString(), FirstName = "Ledger", LastName = "Person" });
        db.Roles.Add(new Role { Id = role, Name = role.ToString() });
        await db.SaveChangesAsync();
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = id, RoleId = role });
        foreach (var key in keys)
        {
            var number = Interlocked.Increment(ref claim);
            db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = number, RoleId = role, ClaimType = AppConstants.Permission, ClaimValue = key });
            db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = number, Key = key, Type = "View" });
        }
        await db.SaveChangesAsync();
        return id;
    }

    public async Task Start()
    {
        await using (var db = Open())
        {
            db.Currencies.AddRange(new Currency { Id = Dollar, Name = "US Dollar", Symbol = "$" }, new Currency { Id = Cedi, Name = "Ghanaian Cedi", Symbol = "GH₵" });
            await db.SaveChangesAsync();
        }
        Maker = await Person(Keys); Checker = await Person(Keys);
        Company = await NewCompany("Practice Pharma " + Guid.NewGuid().ToString("N")[..6], Dollar);
    }

    public async Task<Guid> NewCompany(string name, Guid currency)
    {
        var made = Good(await Setup(setup => setup.CreateCompany(new() { LegalName = name, LedgerCurrencyId = currency, YearStart = new(2026, 1, 1) }, Maker)));
        Good(await Setup(setup => setup.SetMembers(made, new() { UserIds = [Maker, Checker] }, Maker)));
        return made;
    }

    public static T Good<T>(SHARED.Result<T> result) { Assert.True(result.IsSuccess, result.IsFailure ? result.Errors[0].Description : null); return result.Value; }

    public async Task<Guid> Account(string name, FinanceAccountType type, Guid? company = null)
    {
        var id = Good(await Setup(setup => setup.CreateAccount(company ?? Company, new() { Number = (1000 + Accounts.Count).ToString(), Name = name, Type = type }, Maker)));
        return Accounts[name] = id;
    }

    public async Task<Guid> Party(string name, int days = 0, Guid? company = null)
    {
        await using var db = Open();
        return Good(await new FinanceParties(db).Create(company ?? Company, new() { Name = name, PaymentDays = days }, Maker));
    }

    public async Task Rate(decimal cedisForOneDollar, DateOnly date, Guid? company = null)
    {
        var id = Good(await Setup(setup => setup.CreateRate(company ?? Company,
            new() { BaseCurrencyId = Dollar, QuoteCurrencyId = Cedi, Rate = cedisForOneDollar, Date = date, Source = "Invented" }, Maker)));
        Good(await Setup(setup => setup.DecideRate(company ?? Company, id, FinanceDecision.Approved, null, Checker)));
    }

    public CreateFinanceEntryLineRequest Line(string account, FinanceSide side, decimal amount, Guid? currency = null) =>
        new() { AccountId = Accounts[account], Side = side, Amount = amount, CurrencyId = currency ?? Dollar };

    public CreateFinanceEntryLineRequest Dr(string account, decimal amount, Guid? currency = null) => Line(account, FinanceSide.Debit, amount, currency);
    public CreateFinanceEntryLineRequest Cr(string account, decimal amount, Guid? currency = null) => Line(account, FinanceSide.Credit, amount, currency);

    public static CreateFinanceEntryRequest Request(DateOnly date, params CreateFinanceEntryLineRequest[] lines) =>
        new() { RequestId = Guid.NewGuid(), Date = date, Reason = "Test entry", Lines = [.. lines] };

    public async Task<Guid> Post(DateOnly date, params CreateFinanceEntryLineRequest[] lines) => await Post(Company, date, lines);

    public async Task<Guid> Post(Guid company, DateOnly date, params CreateFinanceEntryLineRequest[] lines)
    {
        var id = Good(await Ledger(ledger => ledger.Create(company, Request(date, lines), Maker)));
        return Good(await Ledger(ledger => ledger.Approve(company, id, Checker)));
    }

    /// <summary>The worked example of FIN-PLAN-01 section 5.2, entered by hand. Debits are above zero, credits below.</summary>
    public async Task<Dictionary<string, decimal>> PharmaceuticalExample()
    {
        foreach (var name in new[] { "Bank", "Customer", "Quarantine", "Raw stock", "WIP", "Finished stock", "Claim", "Labour pool", "Overhead pool" })
            await Account(name, FinanceAccountType.Asset);
        foreach (var name in new[] { "Goods received not invoiced", "Supplier", "Clearing agent", "Other creditors" }) await Account(name, FinanceAccountType.Liability);
        await Account("Equity", FinanceAccountType.Equity);
        foreach (var name in new[] { "Revenue", "Exchange gain" }) await Account(name, FinanceAccountType.Income);
        foreach (var name in new[] { "Cost of sales", "Quality loss", "Unabsorbed overhead" }) await Account(name, FinanceAccountType.Expense);
        DateOnly first = new(2026, 1, 15), later = new(2026, 2, 15);
        await Rate(12m, first); await Rate(12.5m, later);
        await Post(first, Dr("Bank", 20_000), Cr("Equity", 20_000));
        await Post(first, Dr("Quarantine", 10_000), Cr("Goods received not invoiced", 10_000));
        await Post(first, Dr("Goods received not invoiced", 10_000), Cr("Supplier", 10_000));
        await Post(first, Dr("Raw stock", 9_000), Dr("Claim", 1_000), Cr("Quarantine", 10_000));
        await Post(first, Dr("Raw stock", 10_800, Cedi), Cr("Clearing agent", 10_800, Cedi));
        await Post(first, Dr("Labour pool", 9_600, Cedi), Dr("Overhead pool", 600), Cr("Bank", 9_600, Cedi), Cr("Other creditors", 600));
        await Post(first, Dr("WIP", 6_300), Cr("Raw stock", 4_950), Cr("Labour pool", 800), Cr("Overhead pool", 550));
        await Post(first, Dr("Finished stock", 6_300), Cr("WIP", 6_300));
        await Post(first, Dr("Quality loss", 350), Cr("Finished stock", 350));
        await Post(first, Dr("Customer", 9_000), Dr("Cost of sales", 4_200), Cr("Revenue", 9_000), Cr("Finished stock", 4_200));
        await Post(first, Dr("Unabsorbed overhead", 50), Cr("Overhead pool", 50));
        await Post(later, Dr("Raw stock", 90), Dr("Finished stock", 25), Dr("Cost of sales", 60), Dr("Quality loss", 5), Cr("Other creditors", 180));
        await Post(later, Dr("Supplier", 9_000), Cr("Bank", 9_000));
        await Post(later, Dr("Supplier", 1_000), Cr("Claim", 1_000));
        await Post(later, Dr("Clearing agent", 900), Cr("Bank", 10_800, Cedi), Cr("Exchange gain", 36));
        await Post(later, Dr("Bank", 5_000), Cr("Customer", 5_000));
        return await Balances(Company, later);
    }

    public async Task<Dictionary<string, decimal>> Balances(Guid company, DateOnly asOf)
    {
        var balance = Good(await Ledger(ledger => ledger.TrialBalance(company, asOf, Maker)));
        Assert.Equal(balance.TotalDebit, balance.TotalCredit);
        return balance.Lines.Where(line => line.Debit != line.Credit).ToDictionary(line => line.Name, line => line.Debit - line.Credit);
    }

    public static readonly Dictionary<string, decimal> PharmaceuticalClosing = new()
    {
        ["Bank"] = 14_336, ["Customer"] = 4_000, ["Raw stock"] = 5_040, ["Finished stock"] = 1_775, ["Other creditors"] = -780, ["Equity"] = -20_000,
        ["Revenue"] = -9_000, ["Exchange gain"] = -36, ["Cost of sales"] = 4_260, ["Quality loss"] = 355, ["Unabsorbed overhead"] = 50,
    };
}
