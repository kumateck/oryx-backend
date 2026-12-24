using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>What an asset is worth, added up from its moves.</summary>
internal sealed record FinanceAssetFigures(decimal Cost, decimal Depreciation, decimal Reserve, DateOnly? Last)
{
    public static readonly FinanceAssetFigures None = new(0, 0, 0, null);
    public decimal Value => Cost - Depreciation;
}

/// <summary>
/// Posts what happened to assets and leases, and saves their moves with the entry. The entry, its moves and the approved request
/// are kept or lost together, so the register can never differ from the ledger. Every caller holds the company's lock.
/// </summary>
internal static class FinanceAssetLedger
{
    /// <summary>The uses whose accounts are explained by assets and leases. An entry by hand on them is shown apart.</summary>
    public static readonly IReadOnlyList<FinanceAccountRole> Kept =
    [
        FinanceAccountRole.AssetCost, FinanceAccountRole.AccumulatedDepreciation, FinanceAccountRole.IntangibleAssets, FinanceAccountRole.RightOfUseAssets, FinanceAccountRole.LeaseLiabilities, FinanceAccountRole.RevaluationReserve,
    ];

    /// <summary>These facts are posted together with their moves, never by the worker that posts facts from daily work.</summary>
    public static bool Owns(FinanceEventType type) => type is >= FinanceEventType.AssetAcquired and <= FinanceEventType.LeaseChanged;

    /// <summary>The account behind the register keeps its use, or an earlier day would no longer agree.</summary>
    public static async Task<Error> RoleRefused(ApplicationDbContext db, FinanceAccount account, FinanceAccountRole? wanted) =>
        account.Role is { } role && role != wanted && Kept.Contains(role)
            && await db.FinanceEntryLines.AnyAsync(line => line.AccountId == account.Id && (db.FinanceAssetMoves.Any(move => move.EntryId == line.EntryId) || db.FinanceLeaseMoves.Any(move => move.EntryId == line.EntryId)))
            ? Error.Conflict("FinanceLedger.Role", $"The asset register and the leases stand behind {account.Number} {account.Name}, so it keeps its use.") : null;

    public static async Task<Dictionary<Guid, FinanceAssetFigures>> Figures(ApplicationDbContext db, IReadOnlyCollection<Guid> assets, DateOnly? asOf = null) =>
        (await db.FinanceAssetMoves.AsNoTracking().Where(move => assets.Contains(move.AssetId) && (asOf == null || move.Entry.Date <= asOf)).GroupBy(move => move.AssetId)
            .Select(group => new { group.Key, Cost = group.Sum(move => move.Cost), Depreciation = group.Sum(move => move.Depreciation), Reserve = group.Sum(move => move.Reserve), Last = group.Max(move => (DateOnly?)move.Entry.Date) }).ToListAsync())
        .ToDictionary(item => item.Key, item => new FinanceAssetFigures(item.Cost, item.Depreciation, item.Reserve, item.Last));

    /// <summary>The amounts a move puts on each account, debits above zero.</summary>
    internal static IEnumerable<(FinanceAccountRole Role, decimal Amount)> Places(FinanceAssetMove move, FinanceAssetKind kind)
    {
        if (kind == FinanceAssetKind.Tangible)
        {
            yield return (FinanceAccountRole.AssetCost, move.Cost);
            yield return (FinanceAccountRole.AccumulatedDepreciation, -move.Depreciation);
        }
        else yield return (kind == FinanceAssetKind.Intangible ? FinanceAccountRole.IntangibleAssets : FinanceAccountRole.RightOfUseAssets, move.Cost - move.Depreciation);
        yield return (FinanceAccountRole.RevaluationReserve, -move.Reserve);
    }

    /// <summary>Records the fact, posts it now and saves the moves. When it cannot be posted nothing is kept, and the person sees why.</summary>
    public static async Task<Result<Guid>> Post(ApplicationDbContext db, FinanceEvents events, FinanceEvent fact, List<FinanceAssetMove> assets, List<FinanceLeaseMove> leases)
    {
        fact.Amounts = fact.Amounts.Where(item => item.Amount != 0).ToList();
        if (fact.Amounts.Any(item => item.Amount < 0)) throw new InvalidOperationException("A fact about an asset has only amounts above zero.");
        if (fact.Amounts.Count == 0) return Error.Conflict("FinanceLedger.Fact", "It changes no amount, so there is nothing to post.");
        if (!await events.Record(fact)) return Error.Conflict("FinanceLedger.Fact", "This was already recorded, or the finance ledger is switched off.");
        var posted = await events.Post(fact.CompanyId, fact.Id, withMoves: true);
        if (posted.IsFailure) return posted.Error;
        var entry = await db.FinanceEntries.AsNoTracking().Include(item => item.Lines).SingleAsync(item => item.EventId == fact.Id);
        if (await Refused(db, entry, assets, leases) is { } refused) return refused;
        await Save(db, entry.Id, assets, leases);
        return entry.Id;
    }

    /// <summary>Puts assets behind an entry that already brought their cost to the ledger. Together they must take all of it.</summary>
    public static async Task<Error> Adopt(ApplicationDbContext db, Guid entryId, List<FinanceAssetMove> assets)
    {
        var entry = await db.FinanceEntries.AsNoTracking().Include(item => item.Lines).SingleAsync(item => item.Id == entryId);
        if (await Refused(db, entry, assets, []) is { } refused) return refused;
        await Save(db, entryId, assets, []);
        return null;
    }

    private static async Task Save(ApplicationDbContext db, Guid entry, List<FinanceAssetMove> assets, List<FinanceLeaseMove> leases)
    {
        foreach (var move in assets) (move.Id, move.EntryId) = (Guid.NewGuid(), entry);
        foreach (var move in leases) (move.Id, move.EntryId) = (Guid.NewGuid(), entry);
        db.FinanceAssetMoves.AddRange(assets); db.FinanceLeaseMoves.AddRange(leases);
        await db.SaveChangesAsync();
    }

    /// <summary>The moves must equal the lines of the entry, account by account, and no asset may be worth less than nothing on any day.</summary>
    private static async Task<Error> Refused(ApplicationDbContext db, FinanceEntry entry, List<FinanceAssetMove> assets, List<FinanceLeaseMove> leases)
    {
        var used = entry.Lines.Select(line => line.AccountId).Distinct().ToList();
        var roles = await db.FinanceAccounts.AsNoTracking().Where(item => used.Contains(item.Id) && item.Role != null).ToDictionaryAsync(item => item.Id, item => item.Role!.Value);
        var ids = assets.Select(move => move.AssetId).Distinct().ToList();
        var kinds = await db.FinanceAssets.Where(item => ids.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.Kind);
        var written = entry.Lines.Where(line => roles.TryGetValue(line.AccountId, out var role) && Kept.Contains(role)).Select(line => (Role: roles[line.AccountId], Amount: line.Credit - line.Debit));
        var kept = assets.SelectMany(move => Places(move, kinds[move.AssetId])).Concat(leases.Select(move => (Role: FinanceAccountRole.LeaseLiabilities, Amount: -move.Value)));
        if (written.Concat(kept).GroupBy(item => item.Role).FirstOrDefault(group => group.Sum(item => item.Amount) != 0) is { } uneven)
            return Error.Conflict("FinanceLedger.AssetRule", $"The entry does not put on {FinanceEventTypes.Words(uneven.Key)} what the register says. Correct the posting rule or the amounts first, so that the register and the ledger stay equal.");
        var before = await db.FinanceAssetMoves.AsNoTracking().Where(move => ids.Contains(move.AssetId)).Select(move => new { move.AssetId, move.Entry.Date, move.Cost, move.Depreciation }).ToListAsync();
        foreach (var asset in before.Concat(assets.Select(move => new { move.AssetId, entry.Date, move.Cost, move.Depreciation })).GroupBy(move => move.AssetId))
        {
            decimal cost = 0, depreciation = 0;
            foreach (var day in asset.GroupBy(move => move.Date).OrderBy(day => day.Key))
            {
                (cost, depreciation) = (cost + day.Sum(move => move.Cost), depreciation + day.Sum(move => move.Depreciation));
                if (cost < 0 || depreciation < 0 || depreciation > cost)
                    return Error.Conflict("FinanceLedger.AssetValue", $"On {day.Key:d MMMM yyyy} an asset would be worth less than nothing. Choose a later date.");
            }
        }
        return null;
    }

    private static readonly FinanceAssetChangeStatus[] Live = [FinanceAssetChangeStatus.AwaitingApproval, FinanceAssetChangeStatus.Approved];

    /// <summary>Why an entry cannot be reversed, or null when it can: nothing may have happened to its assets or leases since.</summary>
    public static async Task<Error> ReversalRefused(ApplicationDbContext db, Guid entryId, DateOnly date)
    {
        var assets = await db.FinanceAssetMoves.Where(move => move.EntryId == entryId).Select(move => new { move.AssetId, move.TermsId }).ToListAsync();
        var leases = await db.FinanceLeaseMoves.Where(move => move.EntryId == entryId).Select(move => move.LeaseId).Distinct().ToListAsync();
        if (assets.Count == 0 && leases.Count == 0) return null;
        var number = await db.FinanceEntries.Where(item => item.Id == entryId).Select(item => item.Number).SingleAsync();
        var ids = assets.Select(item => item.AssetId).ToList();
        var run = await db.FinanceAssetRuns.AsNoTracking().FirstOrDefaultAsync(item => item.EntryId == entryId);
        if (run is not null && await db.FinanceAssetRuns.Where(item => item.CompanyId == run.CompanyId && item.Kind == run.Kind && item.Month > run.Month && Live.Contains(item.Status)).OrderByDescending(item => item.Month).Select(item => (DateOnly?)item.Month).FirstOrDefaultAsync() is { } laterMonth)
            return Error.Conflict("FinanceLedger.AssetMoved", $"{laterMonth:MMMM yyyy} was done after it. Reverse the last month first.");
        // An entry that was itself reversed left nothing behind.
        var blocking = await db.FinanceAssetMoves.Where(move => ids.Contains(move.AssetId) && move.Entry.Number > number && move.Entry.ReversesEntryId == null
                && !db.FinanceEntries.Any(other => other.ReversesEntryId == move.EntryId && other.Status == FinanceEntryStatus.Posted))
            .OrderByDescending(move => move.Entry.Number).Select(move => new { move.Entry.Number, move.Asset.Name }).FirstOrDefaultAsync();
        if (blocking is not null) return Error.Conflict("FinanceLedger.AssetMoved", $"{blocking.Name} changed again in entry {blocking.Number}. Reverse that entry first.");
        // Payments and months of interest are worked out again each month, so only a change of the contract stands in the way, or anything after the start.
        var start = await db.FinanceLeases.AnyAsync(item => leases.Contains(item.Id) && db.FinanceLeaseMoves.Where(move => move.LeaseId == item.Id).Min(move => move.Entry.Number) == number);
        var change = await db.FinanceLeaseChanges.AsNoTracking().FirstOrDefaultAsync(item => item.EntryId == entryId);
        var whole = start || change is { Kind: not FinanceLeaseChangeKind.Payment };
        var after = await db.FinanceLeaseMoves.Where(move => leases.Contains(move.LeaseId) && move.Entry.Number > number && move.Entry.ReversesEntryId == null
                && !db.FinanceEntries.Any(other => other.ReversesEntryId == move.EntryId && other.Status == FinanceEntryStatus.Posted)
                && (whole || db.FinanceLeaseChanges.Any(item => item.EntryId == move.EntryId && item.Kind != FinanceLeaseChangeKind.Payment)))
            .OrderByDescending(move => move.Entry.Number).Select(move => new { move.Entry.Number, move.Lease.Name }).FirstOrDefaultAsync();
        if (after is not null) return Error.Conflict("FinanceLedger.AssetMoved", $"{after.Name} changed again in entry {after.Number}. Reverse that entry first.");
        if (await db.FinanceAssetChanges.AnyAsync(item => ids.Contains(item.AssetId) && item.Status == FinanceAssetChangeStatus.AwaitingApproval) || await db.FinanceLeaseChanges.AnyAsync(item => whole && leases.Contains(item.LeaseId) && item.Status == FinanceAssetChangeStatus.AwaitingApproval))
            return Error.Conflict("FinanceLedger.AssetWaiting", "A request about it waits for approval. Decide that request first.");
        var last = await db.FinanceAssetMoves.Where(move => ids.Contains(move.AssetId) && move.Entry.Number > number).MaxAsync(move => (DateOnly?)move.Entry.Date);
        if (last > date) return Error.Validation("FinanceLedger.ReversalDate", $"A later entry on it was reversed on {last:d MMMM yyyy}. Date the reversal on that day or later.");
        var done = await db.FinanceAssetChanges.AsNoTracking().FirstOrDefaultAsync(item => item.EntryId == entryId);
        var terms = await db.FinanceAssets.Where(item => ids.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.TermsId);
        var changed = done is { Kind: not (FinanceAssetChangeKind.Buy or FinanceAssetChangeKind.TakeOn) } && done.Before.Any(item => item.AfterTermsId != terms.GetValueOrDefault(item.AssetId))
            || run is not null && assets.Any(item => item.TermsId != terms[item.AssetId]) || change is not null && change.AfterTermsId != await db.FinanceLeases.Where(item => item.Id == change.LeaseId).Select(item => item.TermsId).FirstOrDefaultAsync();
        return changed ? Error.Conflict("FinanceLedger.AssetMoved", "Its life or its terms changed after this. Correct it with a new change instead.") : null;
    }

    /// <summary>A posted reversal takes the exact opposite from every asset and lease, and puts back how they stood.</summary>
    public static async Task<Error> Reverse(ApplicationDbContext db, FinanceEntry reversal)
    {
        var original = reversal.ReversesEntryId!.Value;
        var assets = (await db.FinanceAssetMoves.AsNoTracking().Where(move => move.EntryId == original).ToListAsync()).Select(move => new FinanceAssetMove
        {
            CompanyId = move.CompanyId, AssetId = move.AssetId, Kind = move.Kind, Cost = -move.Cost, Depreciation = -move.Depreciation, Reserve = -move.Reserve, Result = -move.Result, Proceeds = -move.Proceeds, TermsId = move.TermsId, Units = -move.Units,
        }).ToList();
        var leases = (await db.FinanceLeaseMoves.AsNoTracking().Where(move => move.EntryId == original).ToListAsync()).Select(move => new FinanceLeaseMove
        {
            CompanyId = move.CompanyId, LeaseId = move.LeaseId, TermsId = move.TermsId, Amount = -move.Amount, Value = -move.Value, PaidAmount = -move.PaidAmount, PaidOn = move.PaidOn, Interest = -move.Interest, Exchange = -move.Exchange, Paid = -move.Paid, Rent = -move.Rent, Result = -move.Result,
        }).ToList();
        if (assets.Count == 0 && leases.Count == 0) return null;
        var entry = await db.FinanceEntries.AsNoTracking().Include(item => item.Lines).SingleAsync(item => item.Id == reversal.Id);
        if (await Refused(db, entry, assets, leases) is { } refused) return refused;
        await Save(db, reversal.Id, assets, leases);

        if (await db.FinanceAssetRuns.FirstOrDefaultAsync(item => item.EntryId == original) is { } run) run.Status = FinanceAssetChangeStatus.Reversed;
        if (await db.FinanceAssetChanges.FirstOrDefaultAsync(item => item.EntryId == original) is { } change)
        {
            change.Status = FinanceAssetChangeStatus.Reversed;
            foreach (var before in change.Before)
            {
                var asset = await db.FinanceAssets.SingleAsync(item => item.Id == before.AssetId);
                if (change.Kind is FinanceAssetChangeKind.Buy or FinanceAssetChangeKind.TakeOn) asset.Status = FinanceAssetStatus.Refused;
                else (asset.Status, asset.TermsId, asset.ReadyOn, asset.DisposedOn) = (before.Status, before.TermsId, before.ReadyOn, null);
                asset.Version++;
            }
            await FinanceAssetTaxItems.Undo(db, change);
        }
        if (await db.FinanceLeaseChanges.Include(item => item.Lease).FirstOrDefaultAsync(item => item.EntryId == original) is { } altered)
        {
            altered.Status = FinanceAssetChangeStatus.Reversed;
            if (altered.Kind != FinanceLeaseChangeKind.Payment)
            {
                (altered.Lease.Status, altered.Lease.TermsId, altered.Lease.EndedOn) = (FinanceLeaseStatus.Active, altered.BeforeTermsId, null);
                altered.Lease.EndsOn = await db.FinanceLeaseTerms.Where(item => item.Id == altered.BeforeTermsId).Select(item => item.EndsOn).SingleAsync();
                var asset = await db.FinanceAssets.SingleAsync(item => item.Id == altered.Lease.AssetId);
                (asset.Status, asset.TermsId, asset.DisposedOn, asset.Version) = (FinanceAssetStatus.InUse, altered.BeforeAssetTermsId, null, asset.Version + 1);
            }
        }
        else if (leases.Count == 1 && await db.FinanceAssetMoves.AnyAsync(move => move.EntryId == original && move.Kind == FinanceAssetMoveKind.LeaseStart))
        {
            var lease = await db.FinanceLeases.SingleAsync(item => item.Id == leases[0].LeaseId);
            var asset = await db.FinanceAssets.SingleAsync(item => item.Id == lease.AssetId);
            (lease.Status, asset.Status, asset.Version) = (FinanceLeaseStatus.Refused, FinanceAssetStatus.Refused, asset.Version + 1);
        }
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Removes everything about assets and leases from a practice company that is being reset. Classes stay, like the accounts.</summary>
    public static async Task Clear(ApplicationDbContext db, Guid companyId)
    {
        await db.FinanceAssets.Where(item => item.CompanyId == companyId).ExecuteUpdateAsync(set => set.SetProperty(item => item.TermsId, (Guid?)null).SetProperty(item => item.ParentId, (Guid?)null));
        await db.FinanceLeases.Where(item => item.CompanyId == companyId).ExecuteUpdateAsync(set => set.SetProperty(item => item.TermsId, (Guid?)null));
        await db.FinanceAssetCountLines.Where(item => item.Count.CompanyId == companyId).ExecuteDeleteAsync();
        await db.FinanceAssetCounts.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
        await db.FinanceAssetTaxYears.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
        await db.FinanceAssetTaxItems.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
        await db.FinanceAssetMoves.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
        await db.FinanceLeaseMoves.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
        await db.FinanceAssetRuns.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
        await db.FinanceAssetChanges.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
        await db.FinanceLeaseChanges.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
        await db.FinanceAssetTerms.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
        await db.FinanceLeaseTerms.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
        await db.FinanceLeases.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
        await db.FinanceAssets.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
    }
}
