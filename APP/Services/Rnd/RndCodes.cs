using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Rnd;

/// <summary>
/// The next number in a yearly series such as <c>TRB-2026-0001</c>. Call it inside the transaction that saves the code:
/// the lock it takes lasts until that transaction ends, so two people cannot be given the same number.
/// </summary>
internal static class RndCodes
{
    internal static async Task<string> Next(ApplicationDbContext context, string prefix, IQueryable<string> codes, IEnumerable<string> unsaved = null)
    {
        var series = $"{prefix}-{DateTime.UtcNow.Year}-";
        if (context.Database.IsRelational())
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({series}))");
        var used = await codes.Where(code => code.StartsWith(series)).ToListAsync();
        // Codes given earlier in this same change are not in the database yet.
        used.AddRange((unsaved ?? []).Where(code => code is not null && code.StartsWith(series)));
        var last = used.Select(code => int.TryParse(code[series.Length..], out var number) ? number : 0).DefaultIfEmpty().Max();
        return $"{series}{last + 1:D4}";
    }
}
