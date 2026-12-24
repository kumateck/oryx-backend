using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>Saves facts for finance, posts them by the approved rules, and lists the ones that wait. See docs/finance-ledger.md.</summary>
public sealed class FinanceEvents(ApplicationDbContext db, FinanceLedgerService ledger, IOptions<FinanceLedgerOptions> options, ILogger<FinanceEvents> logger)
{
    private const string TryAgain = "ORYX could not post this yet and will try again.";
    private static readonly Error NoFact = Error.NotFound("FinanceLedger.Fact", "The fact was not found.");
    private static readonly int[] RetryMinutes = [5, 10, 20, 40, 60];

    /// <summary>
    /// Saves a fact in the caller's transaction, so the fact and the work it describes are kept or lost together. A fact
    /// already saved for the same source action is left alone. It checks no account, rate or rule: that comes at posting.
    /// </summary>
    /// <returns>False when the source action already has its fact, or the ledger is switched off and nothing is kept.</returns>
    public async Task<bool> Record(FinanceEvent fact)
    {
        if (!options.Value.Enabled) return false;
        if (fact.Id == Guid.Empty) fact.Id = Guid.NewGuid();
        if (fact.CreatedAt == default) fact.CreatedAt = DateTime.UtcNow;
        if (fact.NextAttemptAt == default) fact.NextAttemptAt = fact.CreatedAt;
        if (!db.Database.IsRelational())
        {
            if (await db.FinanceEvents.AnyAsync(item => item.CompanyId == fact.CompanyId && item.SourceKey == fact.SourceKey)) return false;
            db.FinanceEvents.Add(fact); await db.SaveChangesAsync(); return true;
        }
        var amounts = System.Text.Json.JsonSerializer.Serialize(fact.Amounts, System.Text.Json.JsonSerializerOptions.Web);
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "FinanceEvents" ("Id", "CompanyId", "Type", "SourceKey", "EffectKey", "Date", "Reference", "Description", "Amounts", "Status", "Attempts", "NextAttemptAt", "CreatedAt", "CreatedById")
            VALUES ({fact.Id}, {fact.CompanyId}, {(int)fact.Type}, {fact.SourceKey}, {fact.EffectKey}, {fact.Date}, {fact.Reference}, {fact.Description}, {amounts}::jsonb, 0, 0, {fact.NextAttemptAt}, {fact.CreatedAt}, {fact.CreatedById})
            ON CONFLICT ("CompanyId", "SourceKey") DO NOTHING
            """) == 1;
    }

    /// <summary>Posts the next fact that is due, or notes why it must wait. False when nothing is due.</summary>
    public async Task<bool> PostNext(DateTime now)
    {
        var due = await db.FinanceEvents.AsNoTracking().Where(item => item.Status == FinanceEventStatus.Waiting && item.NextAttemptAt <= now)
            .OrderBy(item => item.NextAttemptAt).ThenBy(item => item.Date).ThenBy(item => item.CreatedAt).ThenBy(item => item.Id)
            .Select(item => new { item.Id, item.CompanyId }).FirstOrDefaultAsync();
        if (due is null) return false;
        string reason;
        try
        {
            var posted = await FinanceLedgerWork.Locked<bool>(db, due.CompanyId, () => Post(due.CompanyId, due.Id));
            if (posted.IsSuccess) return true;
            reason = posted.Errors[0].Description;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // One fact that cannot be posted must not hold up the others.
            logger.LogError(error, "Finance fact {Fact} could not be posted", due.Id);
            db.ChangeTracker.Clear();
            reason = TryAgain;
        }
        await FinanceLedgerWork.Locked<bool>(db, due.CompanyId, async () =>
        {
            var fact = await db.FinanceEvents.SingleOrDefaultAsync(item => item.Id == due.Id);
            if (fact is not { Status: FinanceEventStatus.Waiting }) return true;
            fact.NextAttemptAt = now.AddMinutes(RetryMinutes[Math.Min(fact.Attempts, RetryMinutes.Length - 1)]);
            fact.Attempts++; fact.WaitReason = reason.Length > 1000 ? reason[..1000] : reason;
            await db.SaveChangesAsync();
            return true;
        });
        db.ChangeTracker.Clear();
        return true;
    }

    private async Task<Result<bool>> Post(Guid companyId, Guid id)
    {
        var fact = await db.FinanceEvents.SingleOrDefaultAsync(item => item.Id == id);
        // Another worker may have posted it, or a reset removed it, while this one waited for the lock.
        if (fact is not { Status: FinanceEventStatus.Waiting }) return true;
        var what = FinanceEventTypes.Words(fact.Type);
        var twin = await db.FinanceEvents.Where(item => item.CompanyId == companyId && item.EffectKey == fact.EffectKey && item.Status == FinanceEventStatus.Posted)
            .Select(item => new { item.Reference, item.Description }).FirstOrDefaultAsync();
        if (twin is not null) return Error.Conflict("FinanceLedger.Effect", $"This was already posted from {twin.Reference ?? twin.Description}. Set this one aside if it is the same thing.");
        var rule = await db.FinancePostingRules.AsNoTracking()
            .Where(item => item.CompanyId == companyId && item.Type == fact.Type && item.Status == FinanceDecision.Approved && item.FromDate <= fact.Date)
            .OrderByDescending(item => item.FromDate).ThenByDescending(item => item.Version).FirstOrDefaultAsync();
        if (rule is null) return Error.Conflict("FinanceLedger.Rule", $"There is no approved posting rule for {what} on {fact.Date:d MMMM yyyy}.");
        var amounts = fact.Amounts.Where(item => item.Amount != 0).ToList();
        if (amounts.FirstOrDefault(item => rule.Lines.All(line => line.Amount != item.Name)) is { } unused)
            return Error.Conflict("FinanceLedger.Rule", $"The posting rule for {what} does not say what to do with the amount \"{FinanceEventTypes.Words(unused.Name)}\".");

        var accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId && item.Role != null).ToDictionaryAsync(item => item.Role!.Value, item => item.Id);
        var lines = new List<CreateFinanceEntryLineRequest>();
        foreach (var line in rule.Lines)
            foreach (var amount in amounts.Where(item => item.Name == line.Amount))
            {
                if (!accounts.TryGetValue(line.Role, out var account)) return NoAccount(line.Role);
                lines.Add(new() { AccountId = account, Side = line.Side, CurrencyId = amount.CurrencyId, Amount = amount.Amount });
            }
        Guid? difference = null;
        if (rule.DifferenceRole is { } role)
        {
            if (!accounts.TryGetValue(role, out var account)) return NoAccount(role);
            difference = account;
        }
        var composed = await ledger.Compose(companyId, fact.Id, fact.Date, fact.Description, lines, fact.CreatedById, difference);
        if (composed.IsFailure) return composed.Error;
        var entry = composed.Value;
        (entry.EventId, entry.RuleId) = (fact.Id, rule.Id);
        db.FinanceEntries.Add(entry);
        // The database accepts a new entry only as waiting, then checks everything when it becomes posted.
        await db.SaveChangesAsync();
        var company = await db.FinanceCompanies.SingleAsync(item => item.Id == companyId);
        (entry.Number, entry.Status, entry.DecidedAt) = (++company.LastEntryNumber, FinanceEntryStatus.Posted, DateTime.UtcNow);
        await db.SaveChangesAsync();
        (fact.Status, fact.WaitReason) = (FinanceEventStatus.Posted, null);
        await db.SaveChangesAsync();
        return true;
    }

    private static Error NoAccount(FinanceAccountRole role) => Error.Conflict("FinanceLedger.Role", $"No open account is set for {FinanceEventTypes.Words(role)}.");

    /// <summary>Something a waiting fact may need has changed, so try them all again now. The caller holds the company's lock.</summary>
    internal static async Task TryWaitingNow(ApplicationDbContext db, Guid companyId)
    {
        var now = DateTime.UtcNow;
        var waiting = db.FinanceEvents.Where(item => item.CompanyId == companyId && item.Status == FinanceEventStatus.Waiting && item.NextAttemptAt > now);
        if (db.Database.IsRelational()) { await waiting.ExecuteUpdateAsync(set => set.SetProperty(item => item.NextAttemptAt, now)); return; }
        foreach (var fact in await waiting.ToListAsync()) fact.NextAttemptAt = now;
        await db.SaveChangesAsync();
    }

    public async Task<Result<Paginateable<List<FinanceEventDto>>>> List(Guid companyId, FinanceEventStatus? status, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var facts = db.FinanceEvents.AsNoTracking().Where(item => item.CompanyId == companyId && (status == null || item.Status == status));
        return await FinanceLedgerPages.Of(facts.OrderByDescending(item => item.Date).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Select(item => new FinanceEventDto
        {
            Id = item.Id, Type = item.Type, Date = item.Date, Reference = item.Reference, Description = item.Description, Status = item.Status, Attempts = item.Attempts,
            NextAttemptAt = item.NextAttemptAt, WaitReason = item.WaitReason, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, CreatedAt = item.CreatedAt,
            DismissedBy = item.DismissedBy == null ? null : item.DismissedBy.FirstName + " " + item.DismissedBy.LastName, DismissReason = item.DismissReason,
            Entry = db.FinanceEntries.Where(entry => entry.EventId == item.Id).Select(entry => new FinanceEntryLinkDto { Id = entry.Id, Number = entry.Number, Status = entry.Status }).FirstOrDefault(),
        }), page, pageSize);
    }

    /// <summary>Tries a waiting fact again now, or brings back one that was set aside by mistake.</summary>
    public Task<Result<Guid>> Retry(Guid companyId, Guid id, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanRetryFinanceWaitingEvent, actor, companyId, async () =>
        {
            var fact = await db.FinanceEvents.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (fact is null) return NoFact;
            if (fact.Status == FinanceEventStatus.Posted) return Error.Conflict("FinanceLedger.FactPosted", "This fact is already posted.");
            (fact.Status, fact.NextAttemptAt) = (FinanceEventStatus.Waiting, DateTime.UtcNow);
            await db.SaveChangesAsync();
            return fact.Id;
        });

    /// <summary>Sets a fact aside with a reason. It stays on record and can be brought back.</summary>
    public Task<Result<Guid>> Dismiss(Guid companyId, Guid id, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanDismissFinanceWaitingEvent, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var fact = await db.FinanceEvents.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (fact is null) return NoFact;
            if (fact.Status != FinanceEventStatus.Waiting) return Error.Conflict("FinanceLedger.FactDecided", "Only a waiting fact can be set aside.");
            (fact.Status, fact.DismissedAt, fact.DismissedById, fact.DismissReason) = (FinanceEventStatus.Dismissed, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return fact.Id;
        });
}
