using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Repository;

/// <summary>Packing-list codes: PL-yyMMdd-nnn for a first list; a revision keeps its first list's code with -R and its number.</summary>
internal static class PackingListCodes
{
    internal static async Task<string> Next(ApplicationDbContext context, Guid? revisionOfId, int revisionNumber)
    {
        if (revisionOfId.HasValue)
        {
            var previous = await context.AllocateProductionOrders.IgnoreQueryFilters().IgnoreAutoIncludes()
                .Where(list => list.Id == revisionOfId).Select(list => list.Code).FirstOrDefaultAsync();
            if (!string.IsNullOrEmpty(previous)) return $"{Root(previous)}-R{revisionNumber}";
        }
        var prefix = $"PL-{DateTime.UtcNow:yyMMdd}-";
        var codes = await context.AllocateProductionOrders.IgnoreQueryFilters().IgnoreAutoIncludes()
            .Where(list => list.Code != null && list.Code.StartsWith(prefix)).Select(list => list.Code).ToListAsync();
        var last = codes.Select(code => int.TryParse(Root(code)[prefix.Length..], out var number) ? number : 0).DefaultIfEmpty(0).Max();
        return $"{prefix}{last + 1:000}";
    }

    private static string Root(string code)
    {
        var revision = code.IndexOf("-R", StringComparison.Ordinal);
        return revision < 0 ? code : code[..revision];
    }
}
