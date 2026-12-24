using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>Works out what a payroll or a provision is worth in the books when its fact is posted. The caller holds the company's lock.</summary>
internal sealed class FinancePayrollPosting(ApplicationDbContext db, FinanceLedgerService ledger)
{
    public const string Cost = "cost";

    public static bool Handles(FinanceEventType type) => type is FinanceEventType.PayrollApproved or FinanceEventType.StaffProvisionSet;

    public static string PartyKey(FinanceAccountRole use, string body) => $"payroll:{use}:{body.Trim().ToLowerInvariant()}";

    public Task<Result<List<FinanceEventAmount>>> Amounts(FinanceCompany company, FinanceEvent fact, List<FinanceEventAmount> amounts) =>
        fact.Type == FinanceEventType.PayrollApproved ? Payroll(company, fact, amounts) : Provision(company, fact);

    /// <summary>
    /// Converts each debt on its own, so a debt is worth the same as when it is paid at that rate. The cents that rounding leaves
    /// go to the largest cost, never to an exchange account.
    /// </summary>
    private async Task<Result<List<FinanceEventAmount>>> Payroll(FinanceCompany company, FinanceEvent fact, List<FinanceEventAmount> amounts)
    {
        if (amounts.Count == 0 || amounts.DistinctBy(item => item.CurrencyId).Count() != 1) return Error.Conflict("FinanceLedger.Payroll", "This payroll holds no amounts, or holds more than one currency.");
        if (amounts.Sum(item => item.Name == Cost ? item.Amount : -item.Amount) != 0) return Error.Conflict("FinanceLedger.Payroll", "The cost of this payroll is not the same as what is owed.");
        var rate = await ledger.RateOn(company, amounts[0].CurrencyId, fact.Date);
        if (rate.IsFailure) return rate.Error;
        var worth = amounts.Select(item => FinanceLedgerService.InLedger(item.Amount, item.CurrencyId, rate.Value.Rate, company.LedgerDecimals)).ToList();
        var left = amounts.Select((item, index) => item.Name == Cost ? -worth[index] : worth[index]).Sum();
        if (left != 0 && amounts.Where(item => item.Name == Cost).MaxBy(item => Math.Abs(item.Amount)) is { } largest) worth[amounts.IndexOf(largest)] += left;
        return amounts.Select((item, index) => (FinanceEventAmount)new FinanceCostedAmount
        {
            Name = item.Name, CurrencyId = item.CurrencyId, Amount = item.Amount, Ledger = worth[index], RateId = rate.Value.Rate?.Id, AccountId = item.AccountId, PartyKey = item.PartyKey, PartyName = item.PartyName,
            DueDate = item.DueDate, Note = item.Note, CostCentreId = item.CostCentreId,
        }).Where(item => ((FinanceCostedAmount)item).Ledger != 0).ToList();
    }

    /// <summary>The fact says what is owed on the day. What is posted is the change from what the account already holds.</summary>
    private async Task<Result<List<FinanceEventAmount>>> Provision(FinanceCompany company, FinanceEvent fact)
    {
        var wanted = fact.Amounts.Single();
        var use = wanted.Name == Name(FinanceStaffProvisionKind.Leave) ? FinanceAccountRole.LeaveOwed : FinanceAccountRole.EndOfServiceOwed;
        var rate = await ledger.RateOn(company, wanted.CurrencyId, fact.Date);
        if (rate.IsFailure) return rate.Error;
        // What is posted is a change, so the amounts must go in one after the other.
        if (await db.FinanceStaffProvisions.Where(item => item.EventId == fact.Id).Select(item => new { item.Kind, item.CreatedAt }).FirstOrDefaultAsync() is { } own)
        {
            var others = db.FinanceStaffProvisions.Where(item => item.CompanyId == company.Id && item.Kind == own.Kind && item.EventId != null && item.EventId != fact.Id);
            if (await others.AnyAsync(item => item.Event.Status == FinanceEventStatus.Waiting && (item.Date < fact.Date || item.Date == fact.Date && item.CreatedAt < own.CreatedAt)))
                return Error.Conflict("FinanceLedger.Provision", "An earlier amount of this kind is not posted yet. This one follows it.");
            if (await others.AnyAsync(item => item.Event.Status == FinanceEventStatus.Posted && (item.Date > fact.Date || item.Date == fact.Date && item.CreatedAt > own.CreatedAt)))
                return Error.Conflict("FinanceLedger.Provision", "A later amount of this kind is already posted. Set this fact aside.");
        }
        var held = await db.FinanceEntryLines.Where(line => line.Account.CompanyId == company.Id && line.Account.Role == use && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= fact.Date)
            .SumAsync(line => line.Credit - line.Debit);
        var change = FinanceLedgerService.InLedger(wanted.Amount, wanted.CurrencyId, rate.Value.Rate, company.LedgerDecimals) - held;
        if (change == 0) return Error.Conflict("FinanceLedger.Provision", "The account already holds this amount, so there is nothing to post. Set this fact aside.");
        return new List<FinanceEventAmount> { new FinanceCostedAmount { Name = wanted.Name, CurrencyId = company.LedgerCurrencyId, Amount = change, Ledger = change } };
    }

    public static string Name(FinanceStaffProvisionKind kind) => kind == FinanceStaffProvisionKind.Leave ? "leave" : "endOfService";

    /// <summary>Keeps only the debts to the body that is paid, and settles them on the account that holds them.</summary>
    public static Result<List<(FinanceEventSettles Wanted, List<FinanceItemState> Items)>> OfOneBody(List<(FinanceEventSettles Wanted, List<FinanceItemState> Items)> named, Guid? body, List<FinanceEventAmount> amounts)
    {
        if (named.Count == 0) return Error.Conflict("FinanceLedger.Settles", "Say which payroll this payment is for.");
        var kept = named.Select(item => (item.Wanted, Items: item.Items.Where(state => body != null && state.PartyId == body).ToList())).ToList();
        if (kept.Any(item => item.Items.Count == 0)) return Error.Conflict("FinanceLedger.Settles", "A payroll it names owes nothing to this body.");
        if (kept.SelectMany(item => item.Items).Select(item => item.AccountId).Distinct().ToList() is not [var account])
            return Error.Conflict("FinanceLedger.Settles", "The debts it names are on different accounts. Each account needs its own payment.");
        // A payment list that is not what the payroll owes is stopped, not put on the account as money without a reason.
        if (amounts.FirstOrDefault(item => item.Name == FinanceEventTypes.Settled) is { } list)
        {
            var due = kept.SelectMany(item => item.Items.Where(state => state.CurrencyId == list.CurrencyId && state.Signed < 0).Select(state => (Open: state.CurrencyOpen, Pays: item.Wanted.Amount ?? state.CurrencyOpen))).ToList();
            if (due.Any(item => item.Pays > item.Open) || due.Count > 0 && due.Sum(item => item.Pays) != list.Amount)
                return Error.Conflict("FinanceLedger.Settles", $"The payment is {list.Amount:#,##0.00}, but what it is for comes to {due.Sum(item => Math.Min(item.Pays, item.Open)):#,##0.00}. Check the payment list against the payroll.");
        }
        foreach (var settled in amounts.Where(item => item.Name == FinanceEventTypes.Settled)) settled.AccountId = account;
        return kept;
    }
}
