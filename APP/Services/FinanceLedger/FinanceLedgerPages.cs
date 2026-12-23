using APP.Utils;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.FinanceLedger;

internal static class FinanceLedgerPages
{
    public static async Task<Paginateable<List<T>>> Of<T>(IQueryable<T> rows, int page, int pageSize)
    {
        (page, pageSize) = (Math.Max(1, page), Math.Clamp(pageSize, 1, 100));
        var count = await rows.CountAsync();
        var pages = (int)Math.Ceiling(count / (double)pageSize);
        return new()
        {
            Data = await rows.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(),
            PageIndex = page, PageCount = pages, TotalRecordCount = count, NumberOfPagesToShow = Math.Min(pages, 5),
            StartPageIndex = Math.Max(1, page - 2), StopPageIndex = Math.Min(pages, Math.Max(1, page - 2) + 4),
        };
    }
}
