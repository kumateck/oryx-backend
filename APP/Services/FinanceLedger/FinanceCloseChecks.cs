using System.Security.Cryptography;
using System.Text;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace APP.Services.FinanceLedger;

/// <summary>The month being looked at. Today decides whether it is over.</summary>
public sealed record FinanceCloseMonth(FinanceCompany Company, FinancePeriod Period, DateOnly Today);

/// <summary>
/// What a check found. Ready needs nothing. ToSign needs a person who says why it is right. Blocked must be put right first
/// and cannot be signed away.
/// </summary>
/// <param name="Detail">One or two sentences a bookkeeper can act on.</param>
/// <param name="Seen">For ToSign: a mark of the figures behind it. A signature stands while it stays the same. Empty uses the detail.</param>
public sealed record FinanceCloseFinding(FinanceCloseState State, string Detail, string Seen = null)
{
    public static FinanceCloseFinding Ready(string detail) => new(FinanceCloseState.Ready, detail);
    public static FinanceCloseFinding ToSign(string detail, string seen = null) => new(FinanceCloseState.ToSign, detail, seen);
    public static FinanceCloseFinding Blocked(string detail) => new(FinanceCloseState.Blocked, detail);
}

/// <summary>
/// One line of the month close. This is how any area adds its own: write a class, and register it once with
/// <c>services.AddScoped&lt;IFinanceCloseCheck, MyCheck&gt;()</c>. The close page, the signatures, the lock and the record of the
/// closing then handle it without further code. See "Adding a check" in docs/finance-ledger.md.
/// </summary>
public interface IFinanceCloseCheck
{
    /// <summary>Small letters and dashes, at most 60. Signatures keep it, so it never changes.</summary>
    string Key { get; }
    string Name { get; }
    /// <summary>The place in the list. The ledger's own checks use tens from 10 to 200.</summary>
    int Order { get; }
    /// <summary>The finance ledger page where it is put right, such as "waiting", or null.</summary>
    string Page { get; }
    /// <summary>True when no setting of a company may soften it, because the books would be wrong without it.</summary>
    bool AlwaysRight => false;
    /// <summary>
    /// Reads only, inside the transaction that closes the month and after the month is locked. It must look at everything dated
    /// up to the last day of the month, never write, and never start a transaction of its own.
    /// </summary>
    Task<FinanceCloseFinding> Look(FinanceCloseMonth month);
}

/// <summary>The checks of the ledger itself.</summary>
public static class FinanceCloseChecks
{
    public static void Add(IServiceCollection services)
    {
        services.AddScoped<FinanceSettings>().AddScoped<IFinanceSettingSource, FinanceSecondPersonSettings>().AddScoped<IFinanceSettingSource, FinanceCloseCheckSettings>();
        services.AddScoped<FinanceClosing>().AddScoped<FinanceRevaluation>().AddScoped<FinanceYears>();
        services.AddScoped<IFinanceMoneyAccounts, FinanceBankAccount>().AddScoped<IFinanceMoneyAccounts, FinanceGroupMoney>();
        services.AddScoped<IFinanceCloseCheck, GroupDealingsAnswered>();
        services.AddScoped<IFinanceCloseCheck, MonthOver>().AddScoped<IFinanceCloseCheck, EarlierMonths>().AddScoped<IFinanceCloseCheck, YearMoved>()
            .AddScoped<IFinanceCloseCheck, WaitingFacts>().AddScoped<IFinanceCloseCheck, FactsSetAside>().AddScoped<IFinanceCloseCheck, EntriesToApprove>()
            .AddScoped<IFinanceCloseCheck, ClosingRates>().AddScoped<IFinanceCloseCheck, Revalued>().AddScoped<IFinanceCloseCheck, OpenItemsAgree>()
            .AddScoped<IFinanceCloseCheck, StockAgrees>().AddScoped<IFinanceCloseCheck, CostsShared>().AddScoped<IFinanceCloseCheck, BankAgreed>()
            .AddScoped<IFinanceCloseCheck, DepreciationPosted>().AddScoped<IFinanceCloseCheck, LeaseInterestPosted>().AddScoped<IFinanceCloseCheck, ExpectedLossesSet>()
            .AddScoped<IFinanceCloseCheck, CostsComplete>().AddScoped<IFinanceCloseCheck, StatementsReviewed>();
    }

    internal static string Money(decimal amount) => amount.ToString("#,##0.00########");

    /// <summary>"3 facts wait", "1 fact waits".</summary>
    internal static string Count(int count, string one, string many) => $"{count} {(count == 1 ? one : many)}";

    internal static IQueryable<FinanceEntryLine> Posted(ApplicationDbContext db, Guid companyId, DateOnly asOf) => db.FinanceEntryLines.AsNoTracking()
        .Where(line => line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= asOf);

    /// <summary>Changes whenever an entry is posted up to the day. Posted entries never go away, so counting them is enough.</summary>
    internal static async Task<string> Books(ApplicationDbContext db, FinanceCloseMonth month) =>
        $"entries:{await db.FinanceEntries.CountAsync(item => item.CompanyId == month.Company.Id && item.Status == FinanceEntryStatus.Posted && item.Date <= month.Period.EndDate)}";
}

internal sealed class MonthOver : IFinanceCloseCheck
{
    public string Key => "month-over"; public bool AlwaysRight => true; public string Name => "The month is over"; public int Order => 10; public string Page => null;

    public Task<FinanceCloseFinding> Look(FinanceCloseMonth month) => Task.FromResult(
        month.Today > month.Period.EndDate ? FinanceCloseFinding.Ready($"The month ended on {month.Period.EndDate:d MMMM yyyy}.")
        : month.Company.Kind == FinanceCompanyKind.Practice
            ? FinanceCloseFinding.ToSign($"The month ends on {month.Period.EndDate:d MMMM yyyy}. In a practice company you may close it early.")
            : FinanceCloseFinding.Blocked($"The month ends on {month.Period.EndDate:d MMMM yyyy}. Close it from the next day."));
}

internal sealed class EarlierMonths(ApplicationDbContext db) : IFinanceCloseCheck
{
    public string Key => "earlier-months"; public bool AlwaysRight => true; public string Name => "Earlier months are closed"; public int Order => 20; public string Page => null;

    public async Task<FinanceCloseFinding> Look(FinanceCloseMonth month)
    {
        var open = await db.FinancePeriods.AsNoTracking().Where(item => item.CompanyId == month.Company.Id && item.StartDate < month.Period.StartDate && item.Status != FinancePeriodStatus.Closed)
            .OrderBy(item => item.StartDate).Select(item => (DateOnly?)item.StartDate).FirstOrDefaultAsync();
        return open is { } first ? FinanceCloseFinding.Blocked($"Months close in order. Close {first:MMMM yyyy} first.") : FinanceCloseFinding.Ready("Every earlier month is closed.");
    }
}

internal sealed class YearMoved(ApplicationDbContext db) : IFinanceCloseCheck
{
    public string Key => "year-moved"; public bool AlwaysRight => true; public string Name => "Profit of last year moved"; public int Order => 30; public string Page => null;

    public async Task<FinanceCloseFinding> Look(FinanceCloseMonth month)
    {
        var last = month.Period.StartDate.AddDays(-1);
        if (month.Period.Number != 1 || !await db.FinancePeriods.AnyAsync(item => item.CompanyId == month.Company.Id && item.EndDate == last))
            return FinanceCloseFinding.Ready("Only the first month of a year after another one needs this.");
        // The entry is dated in this month, so it could not be posted once the month is closed.
        return (await FinanceYears.ToMove(db, month.Company.Id, last)).Count == 0 ? FinanceCloseFinding.Ready("The profit of last year is in retained earnings.")
            : FinanceCloseFinding.Blocked("The profit of last year is not in retained earnings yet. Prepare its entry on the close page and have another person approve it.");
    }
}

internal sealed class WaitingFacts(ApplicationDbContext db) : IFinanceCloseCheck
{
    public string Key => "waiting-facts"; public string Name => "No fact waits"; public int Order => 40; public string Page => "waiting";

    public async Task<FinanceCloseFinding> Look(FinanceCloseMonth month)
    {
        var waiting = await db.FinanceEvents.CountAsync(item => item.CompanyId == month.Company.Id && item.Status == FinanceEventStatus.Waiting && item.Date <= month.Period.EndDate);
        return waiting == 0 ? FinanceCloseFinding.Ready("Every fact up to the end of the month is posted or set aside.")
            : FinanceCloseFinding.Blocked($"{FinanceCloseChecks.Count(waiting, "fact is", "facts are")} not posted yet. Each one says what it needs.");
    }
}

internal sealed class FactsSetAside(ApplicationDbContext db) : IFinanceCloseCheck
{
    public string Key => "facts-set-aside"; public string Name => "Facts set aside"; public int Order => 50; public string Page => "waiting";

    public async Task<FinanceCloseFinding> Look(FinanceCloseMonth month)
    {
        // One of an earlier month that was set aside after that month closed was never shown there, so it shows here.
        var shown = await db.FinancePeriodClosings.Where(item => item.CompanyId == month.Company.Id && item.Period.StartDate < month.Period.StartDate).MaxAsync(item => (DateTime?)item.CreatedAt);
        var facts = await db.FinanceEvents.AsNoTracking().Where(item => item.CompanyId == month.Company.Id && item.Status == FinanceEventStatus.Dismissed && item.Date <= month.Period.EndDate
                && (item.Date >= month.Period.StartDate || shown == null || item.DismissedAt > shown))
            .OrderBy(item => item.Date).ThenBy(item => item.Id).Select(item => new { item.Id, Name = item.Reference ?? item.Description, item.DismissReason }).ToListAsync();
        if (facts.Count == 0) return FinanceCloseFinding.Ready("No fact was set aside.");
        var mark = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', facts.Select(item => $"{item.Id}{item.DismissReason}")))));
        return FinanceCloseFinding.ToSign($"{FinanceCloseChecks.Count(facts.Count, "fact was", "facts were")} set aside and {(facts.Count == 1 ? "is" : "are")} not in the books: "
            + string.Join("; ", facts.Take(3).Select(item => $"{item.Name} ({item.DismissReason})")) + (facts.Count > 3 ? $"; and {facts.Count - 3} more." : ".") + " Confirm that this is right.", mark);
    }
}

internal sealed class EntriesToApprove(ApplicationDbContext db) : IFinanceCloseCheck
{
    public string Key => "entries-to-approve"; public bool AlwaysRight => true; public string Name => "No entry waits for approval"; public int Order => 60; public string Page => "entries";

    public async Task<FinanceCloseFinding> Look(FinanceCloseMonth month)
    {
        var waiting = await db.FinanceEntries.CountAsync(item => item.CompanyId == month.Company.Id && item.Status == FinanceEntryStatus.AwaitingApproval && item.Date <= month.Period.EndDate);
        return waiting == 0 ? FinanceCloseFinding.Ready("Every entry up to the end of the month is posted or rejected.")
            : FinanceCloseFinding.Blocked($"{FinanceCloseChecks.Count(waiting, "entry waits", "entries wait")} for approval. Approve or reject {(waiting == 1 ? "it" : "them")} first.");
    }
}

internal sealed class ClosingRates(FinanceRevaluation revaluation) : IFinanceCloseCheck
{
    public string Key => "closing-rates"; public string Name => "Exchange rates of the last day"; public int Order => 70; public string Page => "rates";

    public async Task<FinanceCloseFinding> Look(FinanceCloseMonth month)
    {
        var lines = (await revaluation.Work(month.Company, month.Period.EndDate)).Lines;
        var missing = lines.Where(item => item.Rate is null).Select(item => item.Currency.Name).Distinct().Order().ToList();
        return missing.Count > 0 ? FinanceCloseFinding.Blocked($"No approved rate from the last {month.Company.RateMaxAgeDays} days of the month for: {string.Join(", ", missing)}.")
            : FinanceCloseFinding.Ready(lines.Count == 0 ? "Nothing is open in another currency." : "Every currency with an open balance has an approved rate.");
    }
}

internal sealed class Revalued(FinanceRevaluation revaluation) : IFinanceCloseCheck
{
    public string Key => "revalued"; public string Name => "Other currencies at the closing rate"; public int Order => 80; public string Page => "revaluation";

    public async Task<FinanceCloseFinding> Look(FinanceCloseMonth month)
    {
        var work = await revaluation.Work(month.Company, month.Period.EndDate);
        if (work.Lines.Any(item => item.Rate is null)) return FinanceCloseFinding.Blocked("This can be worked out once every rate is approved.");
        return !work.Outstanding ? FinanceCloseFinding.Ready(work.Lines.Count == 0 ? "Nothing is open in another currency." : "Open balances in other currencies stand at the rate of the last day.")
            : FinanceCloseFinding.Blocked("Open balances in other currencies are not at the rate of the last day yet. Post the revaluation.");
    }
}

internal sealed class OpenItemsAgree(ApplicationDbContext db) : IFinanceCloseCheck
{
    public string Key => "open-items"; public string Name => "Open items equal the ledger"; public int Order => 90; public string Page => "open-items";

    public async Task<FinanceCloseFinding> Look(FinanceCloseMonth month)
    {
        // An open item is a posted line less its matches, so the two differ by exactly what the matches of an account do not take from both sides.
        var apart = await db.FinanceMatchLines.AsNoTracking().Where(part => part.Match.CompanyId == month.Company.Id && part.Match.Date <= month.Period.EndDate)
            .GroupBy(part => new { part.EntryLine.Account.Number, part.EntryLine.Account.Name }).Select(group => new { group.Key.Number, group.Key.Name, Taken = group.Sum(part => part.Amount) })
            .Where(item => item.Taken != 0).ToListAsync();
        return apart.Count == 0 ? FinanceCloseFinding.Ready("What customers and suppliers owe or are owed equals their accounts.")
            : FinanceCloseFinding.Blocked($"The open items differ from: {string.Join(", ", apart.OrderBy(item => item.Number, StringComparer.Ordinal).Select(item => $"{item.Number} {item.Name} by {FinanceCloseChecks.Money(Math.Abs(item.Taken))}"))}. Ask the administrator of ORYX to look into it.");
    }
}

internal sealed class StockAgrees(ApplicationDbContext db) : IFinanceCloseCheck
{
    public string Key => "stock-value"; public string Name => "Stock equals the ledger"; public int Order => 100; public string Page => "stock-value";

    public async Task<FinanceCloseFinding> Look(FinanceCloseMonth month)
    {
        var stock = FinanceCloseChecks.Posted(db, month.Company.Id, month.Period.EndDate).Where(line => line.Account.Stock != null);
        var ledger = await stock.GroupBy(line => line.Account.Stock).Select(group => new { Place = group.Key, Balance = group.Sum(line => line.Debit - line.Credit) }).ToListAsync();
        var without = await stock.Where(line => !db.FinanceStockMoves.Any(move => move.EntryId == line.EntryId))
            .GroupBy(line => line.Account.Stock).Select(group => new { Place = group.Key, Balance = group.Sum(line => line.Debit - line.Credit) }).ToListAsync();
        var batches = await db.FinanceStockMoves.AsNoTracking().Where(move => move.CompanyId == month.Company.Id && move.Entry.Date <= month.Period.EndDate)
            .GroupBy(move => move.Place).Select(group => new { Place = group.Key, Value = group.Sum(move => move.Value) }).ToListAsync();
        var apart = ledger.Select(item => item.Place!.Value).Union(batches.Select(item => item.Place)).Where(place => FinanceStockCosting.Holds(place)).Select(place => new
        {
            Place = place, By = (ledger.FirstOrDefault(item => item.Place == place)?.Balance ?? 0) - (without.FirstOrDefault(item => item.Place == place)?.Balance ?? 0)
                - (batches.FirstOrDefault(item => item.Place == place)?.Value ?? 0),
        }).Where(item => item.By != 0).ToList();
        return apart.Count == 0 ? FinanceCloseFinding.Ready("The value of the batches equals the stock accounts.")
            : FinanceCloseFinding.Blocked($"The batches differ from the ledger for: {string.Join(", ", apart.Select(item => $"{FinanceEventTypes.Words(item.Place)} by {FinanceCloseChecks.Money(Math.Abs(item.By))}"))}. Ask the administrator of ORYX to look into it.");
    }
}

internal sealed class CostsShared(ApplicationDbContext db) : IFinanceCloseCheck
{
    public string Key => "costs-shared"; public string Name => "Labour and overhead shared to batches"; public int Order => 110; public string Page => null;

    public async Task<FinanceCloseFinding> Look(FinanceCloseMonth month)
    {
        var left = await FinanceCloseChecks.Posted(db, month.Company.Id, month.Period.EndDate).Where(line => line.Account.Role == FinanceAccountRole.LabourPool || line.Account.Role == FinanceAccountRole.OverheadPool)
            .GroupBy(line => new { line.Account.Number, line.Account.Name }).Select(group => new { group.Key.Number, group.Key.Name, Balance = group.Sum(line => line.Debit - line.Credit) })
            .Where(item => item.Balance != 0).ToListAsync();
        return left.Count == 0 ? FinanceCloseFinding.Ready("Nothing is left to share.")
            : FinanceCloseFinding.ToSign($"Not shared to a batch or taken as a cost yet: {string.Join(", ", left.OrderBy(item => item.Number, StringComparer.Ordinal).Select(item => $"{item.Name} {FinanceCloseChecks.Money(item.Balance)}"))}. Post it as a cost of the month, or say why it stays.");
    }
}

internal sealed class BankAgreed(ApplicationDbContext db) : IFinanceCloseCheck
{
    public string Key => "bank-agreed"; public string Name => "Bank agrees with the bank statement"; public int Order => 180; public string Page => null;

    public async Task<FinanceCloseFinding> Look(FinanceCloseMonth month)
    {
        var bank = FinanceCloseChecks.Posted(db, month.Company.Id, month.Period.EndDate)
            .Where(line => line.Account.Role == FinanceAccountRole.Bank || db.FinanceBankAccounts.Any(item => item.CompanyId == month.Company.Id && item.LedgerAccountId == line.AccountId));
        return FinanceCloseFinding.ToSign($"The ledger shows {FinanceCloseChecks.Money(await bank.SumAsync(line => line.Debit - line.Credit))} in the bank on {month.Period.EndDate:d MMMM yyyy}. Compare every bank account with its statement.",
            $"bank:{await bank.CountAsync()}");
    }
}

internal sealed class DepreciationPosted(ApplicationDbContext db) : IFinanceCloseCheck
{
    public string Key => "depreciation-posted"; public string Name => "Depreciation is posted"; public int Order => 120; public string Page => null;

    public Task<FinanceCloseFinding> Look(FinanceCloseMonth month) => Months(db, month, FinanceAssetRunKind.Depreciation, "depreciation");

    /// <summary>Whether a month up to this one still has something of the asset register or the leases to post.</summary>
    internal static async Task<FinanceCloseFinding> Months(ApplicationDbContext db, FinanceCloseMonth month, FinanceAssetRunKind kind, string what) =>
        await FinanceAssetRuns.Behind(db, month.Company.Id, kind, month.Period.EndDate.AddDays(1)) is { } first
            ? FinanceCloseFinding.Blocked($"The {what} of {first:MMMM yyyy} is not posted yet.") : FinanceCloseFinding.Ready($"No {what} is left to post.");
}

internal sealed class LeaseInterestPosted(ApplicationDbContext db) : IFinanceCloseCheck
{
    public string Key => "lease-interest-posted"; public string Name => "Lease interest is posted"; public int Order => 130; public string Page => null;

    public Task<FinanceCloseFinding> Look(FinanceCloseMonth month) => DepreciationPosted.Months(db, month, FinanceAssetRunKind.LeaseInterest, "lease interest");
}

internal sealed class CostsComplete(ApplicationDbContext db) : IFinanceCloseCheck
{
    public string Key => "costs-complete"; public string Name => "Costs of the month are complete"; public int Order => 190; public string Page => "entries";

    public async Task<FinanceCloseFinding> Look(FinanceCloseMonth month) => FinanceCloseFinding.ToSign(
        "Enter costs without a bill yet, the month's part of prepayments, and wages.", await FinanceCloseChecks.Books(db, month));
}

internal sealed class StatementsReviewed(ApplicationDbContext db) : IFinanceCloseCheck
{
    public string Key => "statements-reviewed"; public string Name => "Statements reviewed"; public int Order => 200; public string Page => "statements";

    public async Task<FinanceCloseFinding> Look(FinanceCloseMonth month) => FinanceCloseFinding.ToSign(
        "Read the profit and loss and the balance sheet beside the month before, and explain what is unusual.", await FinanceCloseChecks.Books(db, month));
}
