using System.Data;
using APP.Services.Authorization;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>How every EHS change is saved: one lock, one transaction, and the person's permission read again just before it.</summary>
internal static class EhsWork
{
    internal static readonly Error Changed = Error.Conflict("Ehs.Changed", "Somebody else changed this in the meantime. Reload it and try again.");

    internal static Error Refused(string key) => Error.Forbidden("Ehs.Permission", $"You need {key} for this action.");

    /// <param name="subject">What is locked: a list, the rules or a record's ID. Changes to the same one wait for each other.</param>
    internal static async Task<Result<T>> Write<T>(ApplicationDbContext db, string subject, string key, Guid actor, Func<HashSet<string>, Task<Result<T>>> action)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted) : null;
        try
        {
            // The lock comes first, so everything read below is what the previous change left.
            await Lock(db, subject);
            var grants = await CurrentPermissionSet.Load(db, actor);
            var result = grants.Contains(key) ? await action(grants) : Refused(key);
            if (result.IsFailure) { db.ChangeTracker.Clear(); return result; }
            if (transaction is not null) await transaction.CommitAsync();
            return result;
        }
        catch (Exception error) when (IsClash(error)) { db.ChangeTracker.Clear(); return Changed; }
    }

    /// <summary>
    /// Waits for others who change the same thing, until the transaction ends. Take a second lock only in this order, so that nobody
    /// waits for each other: a record, then "lists", then "numbers".
    /// </summary>
    internal static async Task Lock(ApplicationDbContext db, string subject)
    {
        var name = $"ehs:{subject}";
        if (db.Database.IsRelational()) await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({name}, 0))");
    }

    private static bool IsClash(Exception error) => error is DbUpdateConcurrencyException
        || (error is DbUpdateException { InnerException: PostgresException inner } ? inner : error as PostgresException) is { SqlState: "40001" or "40P01" or "23505" };
}
