using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.FinanceLedger;

/// <summary>What group companies owe each other in another currency is revalued at month end like any other money.</summary>
internal sealed class FinanceGroupMoney(ApplicationDbContext db) : IFinanceMoneyAccounts
{
    public Task<List<FinanceMoneyAccount>> Of(Guid companyId) => db.FinanceAccounts.AsNoTracking()
        .Where(item => item.CompanyId == companyId && (item.Internal == FinanceAccountRole.OwedByGroup || item.Internal == FinanceAccountRole.OwedToGroup))
        .Select(item => new FinanceMoneyAccount(item.Id, item.Internal == FinanceAccountRole.OwedByGroup ? FinanceAccountRole.ReceivablesRevaluation : FinanceAccountRole.PayablesRevaluation)).ToListAsync();
}

/// <summary>A dealing dated in a closed month could no longer be accepted, so a company answers all of them before it closes.</summary>
internal sealed class GroupDealingsAnswered(ApplicationDbContext db) : IFinanceCloseCheck
{
    public string Key => "group-dealings"; public string Name => "Dealings with group companies are accepted"; public int Order => 170; public string Page => "group-dealings";

    public async Task<FinanceCloseFinding> Look(FinanceCloseMonth month)
    {
        var waiting = await FinanceGroupReadiness.Waiting(db, month.Company.Id).CountAsync(item => item.Date <= month.Period.EndDate || item.CancelCompanyId != null && item.CancelDate <= month.Period.EndDate);
        return waiting == 0 ? FinanceCloseFinding.Ready("No dealing with a group company waits.")
            : FinanceCloseFinding.Blocked($"{FinanceCloseChecks.Count(waiting, "dealing with a group company waits", "dealings with group companies wait")} for an answer. Once this month is closed, {(waiting == 1 ? "it" : "they")} could not be posted.");
    }
}

/// <summary>The two lines of the readiness list for a company in a group. A company alone sees neither.</summary>
internal static class FinanceGroupReadiness
{
    /// <summary>Dealings of a company that are not finished: prepared, sent, disputed, or with a cancellation nobody answered.</summary>
    public static IQueryable<FinanceDealing> Waiting(ApplicationDbContext db, Guid companyId) => db.FinanceDealings.AsNoTracking().Where(item =>
        (item.PreparedByCompanyId == companyId || (item.ClaimCompanyId == companyId || item.DebtCompanyId == companyId) && item.ApprovedAt != null)
        && (item.Status == FinanceDealingStatus.AwaitingApproval || item.Status == FinanceDealingStatus.Sent || item.Status == FinanceDealingStatus.Disputed || item.Status == FinanceDealingStatus.Accepted && item.CancelCompanyId != null));

    public static async Task<List<FinanceCheckDto>> Checks(ApplicationDbContext db, Guid companyId)
    {
        if (await FinanceGroupAccess.GroupOf(db, companyId) is null) return [];
        FinanceAccountRole[] needed = [FinanceAccountRole.OwedByGroup, FinanceAccountRole.OwedToGroup, FinanceAccountRole.GroupIncome, FinanceAccountRole.GroupCosts];
        var known = await db.FinanceAccounts.Where(item => item.CompanyId == companyId && item.Role != null && item.ClosedAt == null).Select(item => item.Role!.Value).ToListAsync();
        var uses = needed.Except(known).Select(use => FinanceEventTypes.Words(use)).ToList();
        var alone = await db.FinanceAccounts.CountAsync(item => item.CompanyId == companyId && item.ClosedAt == null && !db.FinanceGroupAccountMatches.Any(match => match.AccountId == item.Id));
        var waiting = await Waiting(db, companyId).CountAsync();
        return
        [
            uses.Count > 0 ? new() { Code = FinanceCheckCode.GroupAccounts, State = FinanceCheckState.Missing, Detail = $"Dealings with group companies need an account for: {string.Join(", ", uses)}. Apply the newest industry pack, or choose the accounts." }
                : new() { Code = FinanceCheckCode.GroupAccounts, State = alone > 0 ? FinanceCheckState.Attention : FinanceCheckState.Ready, Detail = alone > 0 ? $"{FinanceCloseChecks.Count(alone, "account has", "accounts have")} no group account yet. Combined statements stop when such an account is used." : "Every account belongs to a group account." },
            new() { Code = FinanceCheckCode.GroupDealings, State = waiting > 0 ? FinanceCheckState.Attention : FinanceCheckState.Ready, Detail = waiting > 0 ? $"{FinanceCloseChecks.Count(waiting, "dealing with a group company waits", "dealings with group companies wait")} for an answer." : "No dealing with a group company waits." },
        ];
    }
}
