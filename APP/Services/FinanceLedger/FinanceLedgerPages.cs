using APP.Utils;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.FinanceLedger;

internal static class FinanceLedgerPages
{
    public static async Task<Paginateable<List<T>>> Of<T>(IQueryable<T> rows, int page, int pageSize)
    {
        (page, pageSize) = (Math.Max(1, page), Math.Clamp(pageSize, 1, 100));
        var count = await rows.CountAsync();
        return Page(await rows.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(), count, page, pageSize);
    }

    /// <summary>A page of rows that had to be worked out first.</summary>
    public static Paginateable<List<T>> Of<T>(List<T> rows, int page, int pageSize)
    {
        (page, pageSize) = (Math.Max(1, page), Math.Clamp(pageSize, 1, 100));
        return Page(rows.Skip((page - 1) * pageSize).Take(pageSize).ToList(), rows.Count, page, pageSize);
    }

    private static Paginateable<List<T>> Page<T>(List<T> data, int count, int page, int pageSize)
    {
        var pages = (int)Math.Ceiling(count / (double)pageSize);
        return new()
        {
            Data = data,
            PageIndex = page, PageCount = pages, TotalRecordCount = count, NumberOfPagesToShow = Math.Min(pages, 5),
            StartPageIndex = Math.Max(1, page - 2), StopPageIndex = Math.Min(pages, Math.Max(1, page - 2) + 4),
        };
    }
}
