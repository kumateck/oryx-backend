using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>An account whose balance in other currencies is money, and the use of the account that holds its revaluation.</summary>
public sealed record FinanceMoneyAccount(Guid AccountId, FinanceAccountRole Adjustment);

/// <summary>
/// Names accounts without open items that hold money in other currencies, such as bank accounts or loans. An area that adds
/// such accounts registers its own beside this one. See "Revaluation" in docs/finance-ledger.md.
/// </summary>
public interface IFinanceMoneyAccounts { Task<List<FinanceMoneyAccount>> Of(Guid companyId); }

internal sealed class FinanceBankAccount(ApplicationDbContext db) : IFinanceMoneyAccounts
{
    public Task<List<FinanceMoneyAccount>> Of(Guid companyId) => db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId && (item.Role == FinanceAccountRole.Bank || item.Role == FinanceAccountRole.PettyCash || item.Role == FinanceAccountRole.MoneyBetweenAccounts
            || db.FinanceBankAccounts.Any(bank => bank.CompanyId == companyId && bank.LedgerAccountId == item.Id)))
        .Select(item => new FinanceMoneyAccount(item.Id, FinanceAccountRole.MoneyRevaluation)).ToListAsync();
}

/// <summary>
/// Brings open balances in other currencies to the rate of the last day of a month, and takes that back on the next day. The
/// difference stands on accounts of its own, so documents keep the amount they were recorded at and ageing still equals its account.
/// </summary>
public sealed class FinanceRevaluation(ApplicationDbContext db, FinanceLedgerService ledger, FinanceEvents events, IEnumerable<IFinanceMoneyAccounts> money)
{
    /// <summary>The uses that hold a revaluation. An area with another one adds it here and to the posting rule in its pack.</summary>
    public static readonly FinanceAccountRole[] Adjustments = [FinanceAccountRole.ReceivablesRevaluation, FinanceAccountRole.PayablesRevaluation, FinanceAccountRole.MoneyRevaluation];

    /// <summary>What is still to post for each use, beside what the page shows.</summary>
    internal sealed class Worked : FinanceRevaluationDto { public Dictionary<FinanceAccountRole, decimal> Left { get; } = []; }

    private sealed record Balance(Guid AccountId, Guid CurrencyId, decimal CurrencyAmount, decimal Ledger, FinanceAccountRole Adjustment);

    public async Task<Result<FinanceRevaluationDto>> Preview(Guid companyId, Guid periodId, Guid actor)
    {
        await using var snapshot = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead) : null;
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var period = await db.FinancePeriods.AsNoTracking().FirstOrDefaultAsync(item => item.Id == periodId && item.CompanyId == companyId);
        if (period is null) return Error.NotFound("FinanceLedger.Period", "The month was not found.");
        var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
        Worked work = await Work(company, period.EndDate);
        work.Refusal = (await Refused(period, work))?.Description;
        // Only the figures go out, not what this service keeps beside them.
        return new FinanceRevaluationDto
        {
            AsOf = work.AsOf, TakenBackOn = work.TakenBackOn, Currency = work.Currency, Lines = work.Lines, Needed = work.Needed, Posted = work.Posted, ToPost = work.ToPost,
            Outstanding = work.Outstanding, Refusal = work.Refusal,
        };
    }

    /// <summary>Posts the revaluation and takes it back on the next day, by the approved rule. Done twice, it posts only what changed.</summary>
    public Task<Result<Guid>> Post(Guid companyId, Guid periodId, PostFinanceRevaluationRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanPostFinanceRevaluation, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");
            var key = $"revaluation:{request.RequestId}";
            if (await db.FinanceEvents.AnyAsync(item => item.CompanyId == companyId && item.SourceKey == key)) return periodId;
            var period = await db.FinancePeriods.AsNoTracking().FirstOrDefaultAsync(item => item.Id == periodId && item.CompanyId == companyId);
            if (period is null) return Error.NotFound("FinanceLedger.Period", "The month was not found.");
            var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
            var work = await Work(company, period.EndDate);
            if (await Refused(period, work) is { } refused) return refused;
            if (work.ToPost != request.ToPost) return Error.Conflict("FinanceLedger.Revaluation", "The figures changed while you were working. Look at them again, then post.");
            var month = $"{period.EndDate:MMMM yyyy}";
            if (await Record(company, period.EndDate, key, month, $"Open balances at the rate of {period.EndDate:d MMMM yyyy}", work.Left, actor) is { } wrong) return wrong;
            var back = work.Left.ToDictionary(item => item.Key, item => -item.Value);
            return await Record(company, work.TakenBackOn, $"{key}:back", month, $"Revaluation of {month} taken back", back, actor) is { } failed ? failed : periodId;
        });

    private async Task<Error> Record(FinanceCompany company, DateOnly date, string key, string month, string words, Dictionary<FinanceAccountRole, decimal> amounts, Guid actor)
    {
        var fact = new FinanceEvent
        {
            Id = Guid.NewGuid(), CompanyId = company.Id, Type = FinanceEventType.BalancesRevalued, SourceKey = key, EffectKey = key, Date = date, Reference = $"Revaluation {month}", Description = words, CreatedById = actor,
            Amounts = amounts.Where(item => item.Value != 0).Select(item => new FinanceEventAmount { Name = FinanceEventTypes.Difference(item.Key, item.Value > 0), Amount = Math.Abs(item.Value), CurrencyId = company.LedgerCurrencyId }).ToList(),
        };
        if (!await events.Record(fact)) return Error.Conflict("FinanceLedger.Changed", "This was already posted. Refresh and try again.");
        var posted = await events.Post(company.Id, fact.Id);
        return posted.IsFailure ? posted.Error : null;
    }

    private async Task<Error> Refused(FinancePeriod period, Worked work)
    {
        if (period.Status != FinancePeriodStatus.Open) return Error.Conflict("FinanceLedger.PeriodClosed", "This month is closed.");
        if (work.Lines.FirstOrDefault(item => item.Rate is null) is { } missing) return Error.Conflict("FinanceLedger.RateMissing", $"There is no approved rate for {missing.Currency.Name} for the last day of the month. Add one and have it approved first.");
        if (!work.Outstanding) return Error.Conflict("FinanceLedger.Revaluation", "There is nothing to post.");
        var next = await db.FinancePeriods.AsNoTracking().FirstOrDefaultAsync(item => item.CompanyId == period.CompanyId && item.StartDate == work.TakenBackOn);
        return next is null ? Error.Conflict("FinanceLedger.NextYear", "The entry is taken back on the first day of the next month, which has no books yet. Open the next financial year first.")
            : next.Status == FinancePeriodStatus.Open ? null : Error.Conflict("FinanceLedger.PeriodClosed", "The next month is closed, so the entry could not be taken back there.");
    }

    internal async Task<Worked> Work(FinanceCompany company, DateOnly asOf)
    {
        var accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == company.Id).ToDictionaryAsync(item => item.Id);
        var currencies = await db.Currencies.AsNoTracking().ToDictionaryAsync(item => item.Id, item => new FinanceOptionDto { Id = item.Id, Name = item.Name, Symbol = item.Symbol });
        var work = new Worked { AsOf = asOf, TakenBackOn = asOf.AddDays(1), Currency = currencies[company.LedgerCurrencyId] };
        var needed = Adjustments.ToDictionary(role => role, _ => 0m);
        foreach (var balance in (await OpenItems(company, asOf)).Concat(await MoneyBalances(company, asOf)).OrderBy(item => accounts[item.AccountId].Number, StringComparer.Ordinal).ThenBy(item => currencies[item.CurrencyId].Name))
        {
            var account = accounts[balance.AccountId];
            var line = new FinanceRevaluationLineDto
            {
                AccountId = account.Id, Number = account.Number, Name = account.Name, Currency = currencies[balance.CurrencyId], CurrencyAmount = balance.CurrencyAmount, Ledger = balance.Ledger,
            };
            work.Lines.Add(line);
            var found = await ledger.RateOn(company, balance.CurrencyId, asOf);
            if (found.IsFailure) continue;
            var rate = found.Value.Rate;
            (line.Rate, line.RateDate, line.RateBase, line.RateQuote) = (rate.Rate, rate.Date, currencies[rate.BaseCurrencyId], currencies[rate.QuoteCurrencyId]);
            line.Value = FinanceLedgerService.InLedger(balance.CurrencyAmount, balance.CurrencyId, rate, company.LedgerDecimals);
            line.Difference = line.Value - balance.Ledger;
            needed[balance.Adjustment] += line.Difference.Value;
        }
        // Whatever stands there is part of the answer, so a second run, or one after a correction by hand, posts only the rest.
        var stands = await FinanceCloseChecks.Posted(db, company.Id, asOf).Where(line => line.Account.Role != null && Adjustments.Contains(line.Account.Role.Value))
            .GroupBy(line => line.Account.Role).Select(group => new { Role = group.Key, Balance = group.Sum(line => line.Debit - line.Credit) }).ToListAsync();
        foreach (var role in needed.Keys) work.Left[role] = needed[role] - (stands.FirstOrDefault(item => item.Role == role)?.Balance ?? 0);
        (work.Needed, work.Posted, work.ToPost, work.Outstanding) = (needed.Values.Sum(), stands.Sum(item => item.Balance), work.Left.Values.Sum(), work.Left.Values.Any(item => item != 0));
        return work;
    }

    /// <summary>Documents and payments of customers and suppliers that were still open on the day.</summary>
    private async Task<IEnumerable<Balance>> OpenItems(FinanceCompany company, DateOnly asOf)
    {
        var items = await FinanceCloseChecks.Posted(db, company.Id, asOf).Where(line => line.Account.Control != null && line.CurrencyId != company.LedgerCurrencyId).Select(line => new
        {
            line.AccountId, line.Account.Control, line.CurrencyId, Signed = line.Debit - line.Credit, line.CurrencyAmount,
            Taken = db.FinanceMatchLines.Where(part => part.EntryLineId == line.Id && part.Match.Date <= asOf).Sum(part => part.Amount),
            CurrencyTaken = db.FinanceMatchLines.Where(part => part.EntryLineId == line.Id && part.Match.Date <= asOf).Sum(part => part.CurrencyAmount),
        }).Where(item => item.Signed != item.Taken).ToListAsync();
        return items.GroupBy(item => (item.AccountId, item.Control, item.CurrencyId)).Select(group => new Balance(group.Key.AccountId, group.Key.CurrencyId,
            group.Sum(item => (item.Signed > 0 ? item.CurrencyAmount : -item.CurrencyAmount) - item.CurrencyTaken), group.Sum(item => item.Signed - item.Taken),
            group.Key.Control is FinanceAccountRole.Customers or FinanceAccountRole.SupplierClaims or FinanceAccountRole.StaffAdvances or FinanceAccountRole.StaffLoans ? FinanceAccountRole.ReceivablesRevaluation : FinanceAccountRole.PayablesRevaluation));
    }

    /// <summary>Money accounts by currency. When all of a currency is spent, what is left in the ledger is a difference in rates too.</summary>
    private async Task<IEnumerable<Balance>> MoneyBalances(FinanceCompany company, DateOnly asOf)
    {
        var named = new List<FinanceMoneyAccount>();
        foreach (var source in money) named.AddRange(await source.Of(company.Id));
        var uses = named.DistinctBy(item => item.AccountId).ToDictionary(item => item.AccountId, item => item.Adjustment);
        var ids = uses.Keys.ToList();
        var sums = await FinanceCloseChecks.Posted(db, company.Id, asOf).Where(line => ids.Contains(line.AccountId) && line.CurrencyId != company.LedgerCurrencyId)
            .GroupBy(line => new { line.AccountId, line.CurrencyId }).Select(group => new
            {
                group.Key.AccountId, group.Key.CurrencyId, Ledger = group.Sum(line => line.Debit - line.Credit), InCurrency = group.Sum(line => line.Debit > 0 ? line.CurrencyAmount : -line.CurrencyAmount),
            }).ToListAsync();
        return sums.Where(item => item.Ledger != 0 || item.InCurrency != 0).Select(item => new Balance(item.AccountId, item.CurrencyId, item.InCurrency, item.Ledger, uses[item.AccountId]));
    }
}
