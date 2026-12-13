using DOMAIN.Entities.Products;
using DOMAIN.Entities.Materials;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>
/// The number of a stock requisition: RM or PM, B for a beta-lactam department or N, the year, and the next number in that
/// series. Production and R&amp;D trials share one series. The caller holds the stock table locks, so no number is given twice.
/// </summary>
internal static class StockRequisitionCode
{
    internal static async Task<string> Next(ApplicationDbContext context, MaterialKind kind, Division? division)
    {
        var series = $"{(kind == MaterialKind.Package ? "PM" : "RM")}/{(division == Division.BetaLactam ? "B" : "N")}/{DateTime.UtcNow:yy}/";
        // The longest code first, so that 1000 comes after 999.
        var last = await context.Requisitions.IgnoreQueryFilters().Where(item => item.Code.StartsWith(series))
            .OrderByDescending(item => item.Code.Length).ThenByDescending(item => item.Code).Select(item => item.Code).FirstOrDefaultAsync();
        return $"{series}{(int.TryParse(last?.Split('/').Last(), out var number) ? number : 0) + 1:D3}";
    }
}
