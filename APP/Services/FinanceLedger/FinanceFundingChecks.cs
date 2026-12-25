using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace APP.Services.FinanceLedger;

/// <summary>What loans and trade credit add to the ledger: their services, their accounts for the revaluation, and their part of the month close.</summary>
public static class FinanceFundingChecks
{
    public static void Add(IServiceCollection services)
    {
        services.AddScoped<FinanceFacilities>().AddScoped<FinanceFundings>().AddScoped<FinanceFundingBooks>().AddScoped<FinanceFundingViews>().AddScoped<FinanceCovenants>().AddScoped<FinanceFundingSettingsService>();
        services.AddScoped<IFinanceMoneyAccounts, FundingAccounts>();
        services.AddScoped<IFinanceCloseCheck, FundingPaymentsDecided>().AddScoped<IFinanceCloseCheck, LoanInterestPosted>().AddScoped<IFinanceCloseCheck, FundingAgrees>();
        services.AddScoped<IFinanceSettingSource, FinanceFundingSecondPerson>();
    }

    /// <summary>For the setup page, once a company has loans or trade credit.</summary>
    internal static async Task<List<FinanceCheckDto>> Readiness(ApplicationDbContext db, FinanceCompany company, DateOnly today)
    {
        if (!await db.FinanceFundings.AnyAsync(item => item.CompanyId == company.Id) && !await db.FinanceFacilities.AnyAsync(item => item.CompanyId == company.Id)) return [];
        var last = new DateOnly(today.Year, today.Month, 1).AddDays(-1);
        var behind = await FinanceFundingBooks.Behind(db, company, last);
        var late = (await FinanceFundingViews.Due(db, company.Id, today, 0)).Count(item => item.Late);
        return
        [
            new() { Code = FinanceCheckCode.LoanInterest, State = behind.Count == 0 ? FinanceCheckState.Ready : FinanceCheckState.Attention, Detail = behind.Count == 0 ? $"Interest of loans is in the books through {last:d MMMM yyyy}." : $"Interest is not in the books through {last:d MMMM yyyy} for: {Some(behind)}." },
            new() { Code = FinanceCheckCode.FundingDue, State = late == 0 ? FinanceCheckState.Ready : FinanceCheckState.Attention, Detail = late == 0 ? "Nothing about loans or trade credit is late." : $"{FinanceCloseChecks.Count(late, "date is", "dates are")} late for loans or trade credit. The list of due dates shows which." },
        ];
    }

    internal static string Some(List<string> names) => string.Join(", ", names.Take(5)) + (names.Count > 5 ? $" and {names.Count - 5} more" : "");
}

/// <summary>What is owed goes with payables, a deposit at the bank with money. Month close brings both to the closing rate.</summary>
internal sealed class FundingAccounts(ApplicationDbContext db) : IFinanceMoneyAccounts
{
    public Task<List<FinanceMoneyAccount>> Of(Guid companyId) => db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId && item.Funding != null)
        .Select(item => new FinanceMoneyAccount(item.Id, item.Funding == FinanceAccountRole.MarginDeposits ? FinanceAccountRole.MoneyRevaluation : FinanceAccountRole.PayablesRevaluation)).ToListAsync();
}

internal sealed class FundingPaymentsDecided(ApplicationDbContext db) : IFinanceCloseCheck
{
    public string Key => "funding-payments"; public string Name => "Loan and trade payments decided"; public int Order => 62; public string Page => "funding-payments";

    public async Task<FinanceCloseFinding> Look(FinanceCloseMonth month)
    {
        var waiting = await db.FinanceFundingPayments.CountAsync(item => item.CompanyId == month.Company.Id && item.Status == FinanceDecision.AwaitingApproval && item.Date <= month.Period.EndDate);
        return waiting == 0 ? FinanceCloseFinding.Ready("Nothing a bank took for loans or trade credit waits for approval.")
            : FinanceCloseFinding.Blocked($"{FinanceCloseChecks.Count(waiting, "payment to a bank waits", "payments to banks wait")} for approval. Approve or reject {(waiting == 1 ? "it" : "them")} first.");
    }
}

internal sealed class LoanInterestPosted(ApplicationDbContext db) : IFinanceCloseCheck
{
    public string Key => "loan-interest"; public string Name => "Interest of loans"; public int Order => 64; public string Page => "loans";

    public async Task<FinanceCloseFinding> Look(FinanceCloseMonth month)
    {
        var behind = await FinanceFundingBooks.Behind(db, month.Company, month.Period.EndDate);
        return behind.Count == 0 ? FinanceCloseFinding.Ready("Interest and the split by due date are in the books for every loan.")
            : FinanceCloseFinding.Blocked($"Interest or the split by due date is missing for: {FinanceFundingChecks.Some(behind)}. Post the month end of loans.");
    }
}

internal sealed class FundingAgrees(ApplicationDbContext db) : IFinanceCloseCheck
{
    public string Key => "funding-agrees"; public string Name => "Loans and trade credit equal the ledger"; public int Order => 105; public string Page => "funding-proof";

    public async Task<FinanceCloseFinding> Look(FinanceCloseMonth month)
    {
        var apart = (await FinanceFundingViews.Compare(db, month.Company.Id, month.Period.EndDate)).Where(row => !FinanceFundingViews.Same(row)).ToList();
        return apart.Count == 0 ? FinanceCloseFinding.Ready("Every loan and credit equals its accounts.")
            : FinanceCloseFinding.Blocked($"The register differs from the ledger for: {string.Join(", ", apart.Select(row => $"{FinanceEventTypes.Words(row.Role)} by {FinanceCloseChecks.Money(Math.Abs(row.Ledger - row.Register - row.ByHand))}"))}. Ask the administrator of ORYX to look into it.");
    }
}

/// <summary>Which papers of loans and trade credit need a second person. What a bank took always does, and so do the settings for loans.</summary>
public sealed class FinanceFundingSecondPerson : IFinanceSettingSource
{
    public IEnumerable<FinanceSetting> All()
    {
        yield return FinanceSecondPersonSettings.Of("approval.facility-limit", "Limits of bank facilities");
        yield return FinanceSecondPersonSettings.Of("approval.loan", "Loans");
        yield return FinanceSecondPersonSettings.Of("approval.loan-terms", "New terms of loans");
        yield return FinanceSecondPersonSettings.Of("approval.trade-credit", "Letters of credit and collections");
        yield return FinanceSecondPersonSettings.Of("approval.trade-credit-terms", "New terms of letters of credit and collections");
        yield return FinanceSecondPersonSettings.Of("approval.guarantee", "Guarantees");
        yield return FinanceSecondPersonSettings.Of("approval.guarantee-terms", "New terms of guarantees");
        yield return FinanceSecondPersonSettings.Of("approval.trade-documents", "Papers at the bank", "On: the person who entered the papers cannot accept or refuse them.");
    }
}
