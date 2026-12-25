using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>An open item as it is after every match so far, on any date. Debits are above zero, credits below.</summary>
internal sealed class FinanceItemState
{
    public Guid Id { get; init; }
    public Guid EntryId { get; init; }
    public Guid AccountId { get; init; }
    public Guid? PartyId { get; init; }
    public Guid CurrencyId { get; init; }
    public Guid? RateId { get; init; }
    public DateOnly Date { get; init; }
    public decimal Signed { get; init; }
    public decimal CurrencyAmount { get; init; }
    public decimal Taken { get; init; }
    public decimal CurrencyTaken { get; init; }
    public DateOnly? LastMatch { get; init; }
    /// <summary>What it was brought in by, when a fact did.</summary>
    public FinanceEventType? Source { get; init; }

    public decimal Open => Signed - Taken;
    /// <summary>In the currency of the document, never below zero.</summary>
    public decimal CurrencyOpen => Open == 0 ? 0 : CurrencyAmount - Math.Abs(CurrencyTaken);
    /// <summary>A match goes after the item and after its last match, so what an earlier day showed never changes.</summary>
    public DateOnly Earliest => LastMatch > Date ? LastMatch.Value : Date;

    /// <summary>The ledger amount of a part of what is open. The last part takes the rest, so nothing is left behind.</summary>
    public decimal Part(decimal amount, int decimals)
    {
        if (amount >= CurrencyOpen) return Open;
        // Multiplying first is exact; only very large amounts must divide first to fit.
        var share = Math.Abs(Open) < 10_000_000_000_000m && amount < 10_000_000_000_000m ? Open * amount / CurrencyOpen : Open * (amount / CurrencyOpen);
        return Math.Round(share, decimals, MidpointRounding.AwayFromZero);
    }
}

/// <summary>What one match takes from one item, with the sign of the item.</summary>
internal readonly record struct FinanceMatchPart(Guid EntryLineId, decimal Amount, decimal CurrencyAmount);

/// <summary>The only code that writes matches. Every caller holds the company's lock; the database checks the result again.</summary>
internal static class FinanceMatching
{
    /// <summary>The uses whose accounts hold balances of customers, suppliers and staff.</summary>
    public static bool Holds(FinanceAccountRole? role) =>
        role is FinanceAccountRole.Customers or FinanceAccountRole.Suppliers or FinanceAccountRole.OtherCreditors or FinanceAccountRole.SupplierClaims
            or FinanceAccountRole.StaffClaims or FinanceAccountRole.StaffAdvances or FinanceAccountRole.SupplierRebateClaims
            || HoldsPayroll(role);

    /// <summary>The uses whose accounts hold what payroll leaves open: debts to staff and to each body, and loans to staff.</summary>
    public static bool HoldsPayroll(FinanceAccountRole? role) => role is { } use && FinanceEventTypes.PayrollDebts.ContainsKey(use);

    /// <summary>The side a bill, an invoice or a claim is on. The other side is money or a credit.</summary>
    public static FinanceSide DocumentSide(FinanceAccountRole role) =>
        role is FinanceAccountRole.Customers or FinanceAccountRole.SupplierClaims or FinanceAccountRole.StaffAdvances or FinanceAccountRole.StaffLoans or FinanceAccountRole.SupplierRebateClaims ? FinanceSide.Debit : FinanceSide.Credit;

    public static Task<List<FinanceItemState>> Items(ApplicationDbContext db, Guid companyId, IReadOnlyCollection<Guid> lines) =>
        States(db, companyId, item => item.Where(line => lines.Contains(line.Id)));

    public static Task<List<FinanceItemState>> States(ApplicationDbContext db, Guid companyId, Func<IQueryable<FinanceEntryLine>, IQueryable<FinanceEntryLine>> which) =>
        which(db.FinanceEntryLines.AsNoTracking().Where(line => line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted && line.Account.Control != null))
            .OrderBy(line => line.Entry.Number).ThenBy(line => line.Order).Select(line => new FinanceItemState
            {
                Id = line.Id, EntryId = line.EntryId, AccountId = line.AccountId, PartyId = line.PartyId, CurrencyId = line.CurrencyId, RateId = line.RateId, Date = line.Entry.Date,
                Signed = line.Debit - line.Credit, CurrencyAmount = line.CurrencyAmount, Source = line.Entry.Event == null ? null : line.Entry.Event.Type,
                Taken = db.FinanceMatchLines.Where(part => part.EntryLineId == line.Id).Sum(part => part.Amount),
                CurrencyTaken = db.FinanceMatchLines.Where(part => part.EntryLineId == line.Id).Sum(part => part.CurrencyAmount),
                LastMatch = db.FinanceMatchLines.Where(part => part.EntryLineId == line.Id).Max(part => (DateOnly?)part.Match.Date),
            }).ToListAsync();

    /// <summary>Saves a match, or says why its month refuses it. The caller has checked the parts.</summary>
    public static async Task<Error> Save(ApplicationDbContext db, FinanceMatch match, IEnumerable<FinanceMatchPart> parts)
    {
        var month = await db.FinancePeriods.AsNoTracking().FirstOrDefaultAsync(item => item.CompanyId == match.CompanyId && item.StartDate <= match.Date && item.EndDate >= match.Date);
        if (month is not { Status: FinancePeriodStatus.Open }) return Error.Conflict("FinanceLedger.PeriodClosed", $"The period of {match.Date:MMMM yyyy} is not open.");
        match.Id = Guid.NewGuid();
        match.CreatedAt = DateTime.UtcNow;
        if (match.RequestId == Guid.Empty) match.RequestId = match.Id;
        match.Lines = parts.Select(part => new FinanceMatchLine { Id = Guid.NewGuid(), EntryLineId = part.EntryLineId, Amount = part.Amount, CurrencyAmount = part.CurrencyAmount }).ToList();
        match.LineCount = match.Lines.Count;
        db.FinanceMatches.Add(match);
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Why an entry cannot be reversed on a day while its items are matched, or null when it can.</summary>
    public static async Task<Error> ReversalRefused(ApplicationDbContext db, Guid companyId, Guid entryId, DateOnly date)
    {
        var items = await States(db, companyId, lines => lines.Where(line => line.EntryId == entryId));
        if (items.Any(item => item.Taken != 0))
            return Error.Conflict("FinanceLedger.Matched", "This entry is matched with other bills or payments. Undo the matching first.");
        return items.Where(item => item.Earliest > date).Select(item => (DateOnly?)item.Earliest).Max() is { } last
            ? Error.Validation("FinanceLedger.ReversalDate", $"Its matching was undone on {last:d MMMM yyyy}. Date the reversal on that day or later.") : null;
    }

    /// <summary>A posted reversal closes the items of the entry it reverses, each against its opposite.</summary>
    public static async Task<Error> CloseReversed(ApplicationDbContext db, FinanceEntry reversal, Guid actor)
    {
        var originals = await db.FinanceEntryLines.AsNoTracking().Where(line => line.EntryId == reversal.ReversesEntryId && line.Account.Control != null)
            .Select(line => new { line.Id, line.Order, Signed = line.Debit - line.Credit, line.CurrencyAmount }).ToListAsync();
        var opposites = await db.FinanceEntryLines.AsNoTracking().Where(line => line.EntryId == reversal.Id).ToDictionaryAsync(line => line.Order, line => line.Id);
        foreach (var item in originals)
        {
            var currency = item.Signed > 0 ? item.CurrencyAmount : -item.CurrencyAmount;
            var match = new FinanceMatch { CompanyId = reversal.CompanyId, Date = reversal.Date, ReversalId = reversal.Id, CreatedById = actor };
            if (await Save(db, match, [new(item.Id, item.Signed, currency), new(opposites[item.Order], -item.Signed, -currency)]) is { } refused) return refused;
        }
        return null;
    }
}
