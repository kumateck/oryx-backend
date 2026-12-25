using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>What one loan or credit holds on one use of the ledger. Debits are above zero, credits below.</summary>
internal readonly record struct FinanceFundingBalance(decimal Amount, decimal Ledger, DateOnly LastMove);

/// <summary>Keeps the register of loans and trade finance equal to the ledger. Every caller holds the company's lock.</summary>
internal static class FinanceFundingLedger
{
    private const FinanceAccountRole AfterYear = FinanceAccountRole.LoansAfterYear, WithinYear = FinanceAccountRole.LoansWithinYear, Interest = FinanceAccountRole.InterestPayable,
        FeesToSpread = FinanceAccountRole.LoanFeesToSpread, Margin = FinanceAccountRole.MarginDeposits, Bills = FinanceAccountRole.AcceptedBills, Import = FinanceAccountRole.ImportFinance;

    /// <summary>The uses whose balance belongs to a loan or credit, in the order they are shown.</summary>
    public static readonly FinanceAccountRole[] Uses = [AfterYear, WithinYear, Import, Interest, FeesToSpread, Bills, Margin];
    public static readonly FinanceAccountRole[] Principal = [AfterYear, WithinYear, Import];

    public static bool Holds(FinanceAccountRole? role) => role is { } used && Uses.Contains(used);
    public static bool IsLoan(FinanceFundingKind kind) => kind is FinanceFundingKind.Loan or FinanceFundingKind.TradeLoan;
    private static bool OfLoan(FinanceAccountRole role) => role is not (Bills or Margin);

    public static async Task<Dictionary<FinanceAccountRole, FinanceFundingBalance>> Balances(ApplicationDbContext db, Guid fundingId, DateOnly? asOf = null) =>
        (await db.FinanceFundingMoves.AsNoTracking().Where(move => move.FundingId == fundingId && (asOf == null || move.Entry.Date <= asOf))
            .Select(move => new { move.Role, move.Amount, move.Ledger, move.Entry.Date }).ToListAsync())
        .GroupBy(move => move.Role).ToDictionary(group => group.Key, group => new FinanceFundingBalance(group.Sum(move => move.Amount), group.Sum(move => move.Ledger), group.Max(move => move.Date)));

    /// <summary>Reads what a posted entry changed on the accounts of loans and credits and gives each part to its loan or credit.</summary>
    public static async Task<Error> Save(ApplicationDbContext db, FinanceEntry entry, IReadOnlyList<FinanceFunding> touched)
    {
        var lines = await db.FinanceEntryLines.AsNoTracking().Where(line => line.EntryId == entry.Id && line.Account.Funding != null)
            .Select(line => new { Role = line.Account.Funding!.Value, line.CurrencyId, Amount = line.Debit > 0 ? line.CurrencyAmount : -line.CurrencyAmount, Ledger = line.Debit - line.Credit }).ToListAsync();
        foreach (var part in lines.GroupBy(line => line.Role))
        {
            if (touched.FirstOrDefault(item => IsLoan(item.Kind) == OfLoan(part.Key)) is not { } owner)
                return Error.Conflict("FinanceLedger.Funding", $"The posting rule uses the account for {FinanceEventTypes.Words(part.Key)}, which this has no balance on. Correct the rule first.");
            db.FinanceFundingMoves.Add(new()
            {
                Id = Guid.NewGuid(), CompanyId = entry.CompanyId, EntryId = entry.Id, FundingId = owner.Id, Role = part.Key,
                Amount = part.Where(line => line.CurrencyId == owner.CurrencyId).Sum(line => line.Amount), Ledger = part.Sum(line => line.Ledger),
            });
        }
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Why an entry cannot be reversed, or null when it can: nothing may have happened to its loan or credit since.</summary>
    public static async Task<Error> ReversalRefused(ApplicationDbContext db, Guid entryId, DateOnly date)
    {
        var steps = await db.FinanceFundingSteps.AsNoTracking().Where(step => step.EntryId == entryId && step.FundingId != null).Select(step => new { step.FundingId, step.Order }).ToListAsync();
        foreach (var step in steps)
        {
            var later = await db.FinanceFundingSteps.AsNoTracking().Where(other => other.FundingId == step.FundingId && other.Order > step.Order)
                .Select(other => new { other.Date, other.Entry.Number, Live = other.UndoesStepId == null && !db.FinanceFundingSteps.Any(undo => undo.UndoesStepId == other.Id) }).ToListAsync();
            if (later.Where(other => other.Live).MaxBy(other => other.Number) is { } blocking)
                return Error.Conflict("FinanceLedger.FundingMoved", $"The same loan or credit changed again in entry {blocking.Number}. Reverse that entry first.");
            if (later.Count > 0 && later.Max(other => other.Date) is var last && last > date)
                return Error.Validation("FinanceLedger.ReversalDate", $"A later entry on this loan or credit was reversed on {last:d MMMM yyyy}. Date the reversal on that day or later.");
        }
        return null;
    }

    /// <summary>A posted reversal gives the loan or credit back what the entry changed, and puts its papers back where they were.</summary>
    public static async Task Reverse(ApplicationDbContext db, FinanceEntry reversal, Guid actor)
    {
        var steps = await db.FinanceFundingSteps.AsNoTracking().Where(step => step.EntryId == reversal.ReversesEntryId).ToListAsync();
        if (steps.Count == 0) return;
        foreach (var move in await db.FinanceFundingMoves.AsNoTracking().Where(move => move.EntryId == reversal.ReversesEntryId).ToListAsync())
            db.FinanceFundingMoves.Add(new() { Id = Guid.NewGuid(), CompanyId = move.CompanyId, EntryId = reversal.Id, FundingId = move.FundingId, Role = move.Role, Amount = -move.Amount, Ledger = -move.Ledger });
        foreach (var step in steps)
        {
            db.FinanceFundingSteps.Add(new()
            {
                Id = Guid.NewGuid(), CompanyId = step.CompanyId, RequestId = reversal.RequestId, FundingId = step.FundingId, FacilityId = step.FacilityId, Kind = step.Kind, Date = reversal.Date,
                Order = await NextOrder(db, step.FundingId), Amount = -step.Amount, Principal = -step.Principal, Early = step.Early, DocumentsId = step.DocumentsId, Note = reversal.Reason,
                EntryId = reversal.Id, UndoesStepId = step.Id, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            });
            if (step.DocumentsId is { } id && step.Kind is FinanceFundingStepKind.Paid or FinanceFundingStepKind.Accepted)
            {
                var papers = await db.FinanceFundingDocuments.SingleAsync(item => item.Id == step.DocumentsId);
                if (step.Kind == FinanceFundingStepKind.Paid) papers.Status = FinanceDocumentsStatus.Accepted;
                else (papers.Status, papers.AnsweredOn, papers.AnsweredAt, papers.AnsweredById, papers.AnswerReason, papers.DueOn) = (FinanceDocumentsStatus.Waiting, null, null, null, null, null);
            }
            if (step.FundingId is { } owner && await db.FinanceFundings.SingleAsync(item => item.Id == owner) is { Status: FinanceFundingStatus.Closed } closed)
                (closed.Status, closed.ClosedOn, closed.ClosingEvidence) = (closed.IssuedOn is null ? FinanceFundingStatus.Approved : FinanceFundingStatus.Issued, null, null);
        }
        await db.SaveChangesAsync();
    }

    public static async Task<int> NextOrder(ApplicationDbContext db, Guid? fundingId) =>
        fundingId is null ? 0 : await db.FinanceFundingSteps.Where(step => step.FundingId == fundingId).MaxAsync(step => (int?)step.Order) + 1 ?? 1;
}
