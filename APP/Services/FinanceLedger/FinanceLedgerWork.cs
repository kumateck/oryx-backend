using System.Data;
using APP.Services.Authorization;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>Settings of the finance ledger. It is off unless a deployment switches it on.</summary>
public sealed class FinanceLedgerOptions
{
    public const string Section = "FinanceLedger";
    public bool Enabled { get; set; }
    /// <summary>Days between the approval of a supplier's bank details and the first payment to them. A working default, for the company to confirm.</summary>
    public int NewBankDetailDays { get; set; } = 3;
}

/// <summary>Runs one ledger change: one at a time for each company, in one transaction, after reloading the person's rights.</summary>
public static class FinanceLedgerWork
{
    public static readonly Error NoCompany = Error.NotFound("FinanceLedger.Company", "The company was not found, or you have no access to it.");
    private static readonly Error Changed = Error.Conflict("FinanceLedger.Changed", "This record changed while you were working. Refresh and try again.");

    public static Task<bool> IsMember(ApplicationDbContext db, Guid companyId, Guid? person) =>
        db.FinanceCompanyMembers.AnyAsync(item => item.CompanyId == companyId && item.UserId == person);

    public static Task<Result<T>> Write<T>(ApplicationDbContext db, string key, Guid actor, Guid? companyId, Func<Task<Result<T>>> action) =>
        Locked<T>(db, companyId, async () =>
        {
            if (!(await CurrentPermissionSet.Load(db, actor)).Contains(key))
                return Error.Forbidden("FinanceLedger.Permission", $"You need {key} for this action.");
            if (companyId is { } company && !await IsMember(db, company, actor)) return NoCompany;
            return await action();
        });

    /// <summary>The same lock and transaction without a person: only for work ORYX does by itself, such as posting facts.</summary>
    internal static async Task<Result<T>> Locked<T>(ApplicationDbContext db, Guid? companyId, Func<Task<Result<T>>> action)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted) : null;
        try
        {
            // The lock comes first, so everything read below is what the previous change left.
            var name = $"finance-ledger:{companyId?.ToString() ?? "companies"}";
            if (transaction is not null)
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({name}, 0))");
            var result = await action();
            if (result.IsFailure) { db.ChangeTracker.Clear(); return result; }
            if (transaction is not null) await transaction.CommitAsync();
            return result;
        }
        catch (Exception error) when (Refusal(error) is { } refusal) { db.ChangeTracker.Clear(); return refusal; }
    }

    /// <summary>What the database refused, in words the user can act on. Anything unexpected is not caught.</summary>
    private static Error Refusal(Exception error) => error switch
    {
        DbUpdateConcurrencyException => Changed,
        DbUpdateException { InnerException: PostgresException inner } => Refusal(inner),
        PostgresException { SqlState: "40001" or "40P01" or "23505" } => Changed,
        // Raised by the ledger's own triggers, with a message written for people.
        PostgresException { SqlState: "FL001" } rule => Error.Conflict("FinanceLedger.Rule", rule.MessageText),
        _ => null,
    };
}
