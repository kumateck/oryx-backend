using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace APP.Services.FinanceLedger;

/// <summary>What became of one daily fact.</summary>
internal sealed record FinanceDailyReading(FinanceDailyStatus Status, string Reason, List<FinanceEvent> Facts)
{
    public static FinanceDailyReading Send(params FinanceEvent[] facts) => new(FinanceDailyStatus.Sent, null, [.. facts]);
    public static FinanceDailyReading Nothing(string why) => new(FinanceDailyStatus.NoEntry, why, []);
    public static FinanceDailyReading Person(string why) => new(FinanceDailyStatus.NeedsPerson, why, []);
}

/// <summary>Something the fact needs is not there yet. The reader tries again later.</summary>
internal sealed class FinanceDailyWait(string reason) : Exception(reason);

/// <summary>
/// Turns what daily work saved into facts for the ledger, in the order it happened. Prices, names and units are read here, never
/// while a store, quality or production user saves. Reading a fact twice makes no second ledger fact: each has its own key.
/// </summary>
public sealed class FinanceDailyReader(ApplicationDbContext db, FinanceEvents events, ILogger<FinanceDailyReader> logger)
{
    private static readonly int[] RetryMinutes = [1, 5, 10, 30, 60];

    /// <summary>Reads the next daily fact that is due. False when none is.</summary>
    public async Task<bool> ReadNext(DateTime now)
    {
        var due = await db.FinanceDailyFacts.AsNoTracking().Where(item => item.Status == FinanceDailyStatus.Waiting && item.NextAttemptAt <= now)
            .OrderBy(item => item.CreatedAt).ThenBy(item => item.Id).Select(item => new { item.Id, item.CompanyId }).FirstOrDefaultAsync();
        if (due is null) return false;
        string wait;
        try
        {
            await FinanceLedgerWork.Locked<bool>(db, due.CompanyId, async () =>
            {
                var fact = await db.FinanceDailyFacts.SingleOrDefaultAsync(item => item.Id == due.Id);
                // Another server may have read it, or a reset removed it, while this one waited for the lock.
                if (fact is not { Status: FinanceDailyStatus.Waiting }) return true;
                await Read(fact);
                return true;
            });
            db.ChangeTracker.Clear();
            return true;
        }
        catch (FinanceDailyWait missing) { wait = missing.Message; }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // One record finance cannot read must not hold up the others.
            logger.LogError(error, "Daily fact {Fact} could not be read", due.Id);
            wait = "ORYX could not read this yet and will try again.";
        }
        db.ChangeTracker.Clear();
        await FinanceLedgerWork.Locked<bool>(db, due.CompanyId, async () =>
        {
            var fact = await db.FinanceDailyFacts.SingleOrDefaultAsync(item => item.Id == due.Id);
            if (fact is not { Status: FinanceDailyStatus.Waiting }) return true;
            fact.NextAttemptAt = now.AddMinutes(RetryMinutes[Math.Min(fact.Attempts, RetryMinutes.Length - 1)]);
            fact.Attempts++;
            fact.Reason = Short(wait);
            await db.SaveChangesAsync();
            return true;
        });
        db.ChangeTracker.Clear();
        return true;
    }

    private async Task Read(FinanceDailyFact fact)
    {
        var reading = await new FinanceDailyMapping(db, fact).Map();
        foreach (var made in reading.Facts) await events.Record(made);
        (fact.Status, fact.Reason, fact.Facts) = (reading.Status, Short(reading.Reason), reading.Facts.Select(item => item.SourceKey).ToList());
        fact.Attempts++;
        await db.SaveChangesAsync();
    }

    internal static string Short(string text) => text is { Length: > 1000 } ? text[..1000] : text;
}
