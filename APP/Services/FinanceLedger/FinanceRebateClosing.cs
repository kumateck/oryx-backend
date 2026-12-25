using DOMAIN.Entities.FinanceLedger;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.FinanceLedger;

public sealed partial class FinanceRebates
{
    /// <summary>What a month still needs before it closes. Once closed, a rebate of that month can only be recorded in a later one.</summary>
    internal async Task<FinanceCloseFinding> Closing(FinanceCompany company, DateOnly last)
    {
        var agreements = await db.FinanceRebateAgreements.AsNoTracking().Where(item => item.CompanyId == company.Id && item.Status == FinanceDecision.Approved && item.StartDate <= last)
            .OrderBy(item => item.Name).ThenBy(item => item.Id).ToListAsync();
        if (agreements.Count == 0) return FinanceCloseFinding.Ready("No supplier rebate is agreed for this month.");
        var changes = await db.FinanceRebateChanges.AsNoTracking().Where(item => item.CompanyId == company.Id && item.Date <= last && item.Status != FinanceDecision.Rejected)
            .Select(item => new { item.Id, item.AgreementId, item.Kind, item.Status, item.ExpectedTotal }).ToListAsync();
        var waiting = changes.Count(item => item.Status == FinanceDecision.AwaitingApproval);
        if (waiting > 0) return FinanceCloseFinding.Blocked($"{FinanceCloseChecks.Count(waiting, "change of a rebate waits", "changes of rebates wait")} for approval. Approve or reject {(waiting == 1 ? "it" : "them")} first.");
        var apart = new List<string>();
        foreach (var agreement in agreements)
        {
            var worked = Work(agreement, await Purchases(agreement, last), null, company.LedgerDecimals);
            if (worked.IsFailure) { apart.Add($"{agreement.Name}: {worked.Error.Description}"); continue; }
            var prefixes = changes.Where(item => item.AgreementId == agreement.Id && item.Kind == FinanceRebateChangeKind.Expected).Select(item => $"{Prefix(agreement.Id)}change:{item.Id}:").ToList();
            var recorded = (await Facts(company.Id, agreement.Id)).Where(fact => fact.Date <= last && (fact.ReversedOn is null || fact.ReversedOn > last) && prefixes.Any(fact.Key.StartsWith)).Sum(fact => fact.Amount);
            // Before the period is over more may be recorded than is earned, when two people counted on a step.
            if (recorded < worked.Value.Total || recorded > worked.Value.Total && agreement.LastDay <= last)
                apart.Add($"{agreement.Name}: earned {FinanceCloseChecks.Money(worked.Value.Total)}, recorded {FinanceCloseChecks.Money(recorded)}");
        }
        return apart.Count == 0 ? FinanceCloseFinding.Ready("The rebates that purchases earned are recorded.")
            : FinanceCloseFinding.ToSign($"Not recorded as earned: {string.Join("; ", apart)}. Record it, or say why it stays.");
    }
}

internal sealed class RebatesRecorded(FinanceRebates rebates) : IFinanceCloseCheck
{
    public string Key => "supplier-rebates"; public string Name => "Supplier rebates recorded"; public int Order => 125; public string Page => "rebates";

    public Task<FinanceCloseFinding> Look(FinanceCloseMonth month) => rebates.Closing(month.Company, month.Period.EndDate);
}
