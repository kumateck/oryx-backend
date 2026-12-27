using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.Shipping;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Shipping;

/// <summary>
/// Loading, Batch Substitution, Waybills and Delivery for commercial transactions. A transaction can be loaded before or after it
/// is approved to customer orders; its waybill and dispatch wait for that approval. It is loaded in one or more loading records (LD); each loading record gets one waybill (WB) from the packs actually loaded; Dispatch issues the
/// stock; the proof of delivery records what the customer received. Batch substitutions (BS) swap packs of a packing list to
/// another eligible batch once approved, up to dispatch.
/// </summary>
public sealed partial class ShippingService(ApplicationDbContext context, TimeProvider clock = null, APP.Services.FinanceLedger.IDeliveryCredit credit = null)
{
    public const string SubstitutionModelType = "BatchSubstitution";
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    private async Task<Result> Save(string key)
    {
        var denied = await FinishedGoodsStock.Require(context, key);
        if (denied is not null) return denied;
        await context.SaveChangesAsync();
        return Result.Success();
    }

    /// <summary>One page of an ordered projection.</summary>
    private static async Task<Paginateable<IEnumerable<T>>> Page<T>(IQueryable<T> query, int page, int pageSize)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100);
        var total = await query.CountAsync();
        var rows = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        return new Paginateable<IEnumerable<T>>
        {
            Data = rows, PageIndex = page, PageCount = pages, TotalRecordCount = total, NumberOfPagesToShow = pageSize, StartPageIndex = 1, StopPageIndex = pages,
        };
    }

    /// <summary>The next code of a kind: PREFIX-yyMMdd-nnn.</summary>
    private async Task<string> NextCode(string kind, IQueryable<string> codes)
    {
        var prefix = $"{kind}-{Now:yyMMdd}-";
        var taken = await codes.Where(code => code != null && code.StartsWith(prefix)).ToListAsync();
        var last = taken.Select(code => int.TryParse(code[prefix.Length..], out var number) ? number : 0).DefaultIfEmpty(0).Max();
        return $"{prefix}{last + 1:000}";
    }

    /// <summary>The packs each packing list holds from each batch.</summary>
    private static Dictionary<(Guid List, Guid Note), decimal> Allocated(IEnumerable<AllocateProductionOrder> lists) => lists
        .SelectMany(list => list.Products.SelectMany(product => product.FulfilledQuantities.Select(line => (list.Id, line.FinishedGoodsTransferNoteId, line.Quantity))))
        .GroupBy(line => (line.Id, line.FinishedGoodsTransferNoteId)).ToDictionary(group => group.Key, group => group.Sum(line => line.Quantity));

    /// <summary>The packs already loaded from each packing list's batches.</summary>
    private async Task<Dictionary<(Guid List, Guid Note), decimal>> Loaded(IReadOnlyCollection<Guid> listIds) =>
        (await context.LoadingRecordLines.AsNoTracking().Where(line => listIds.Contains(line.AllocateProductionOrderId) && line.LoadingRecord.DeletedAt == null)
            .Select(line => new { line.AllocateProductionOrderId, line.FinishedGoodsTransferNoteId, line.LoadedPacks }).ToListAsync())
        .GroupBy(line => (line.AllocateProductionOrderId, line.FinishedGoodsTransferNoteId)).ToDictionary(group => group.Key, group => group.Sum(line => line.LoadedPacks));

    private IQueryable<AllocateProductionOrder> ListsWithStock => context.AllocateProductionOrders.IgnoreAutoIncludes().AsSplitQuery()
        .Include(list => list.Products).ThenInclude(product => product.FulfilledQuantities).ThenInclude(line => line.FinishedGoodsTransferNote).ThenInclude(note => note.BatchManufacturingRecord)
        .Include(list => list.Products).ThenInclude(product => product.FulfilledQuantities).ThenInclude(line => line.FinishedGoodsTransferNote).ThenInclude(note => note.ProductPacking)
        .Include(list => list.Products).ThenInclude(product => product.Product)
        .Include(list => list.Products).ThenInclude(product => product.ProductPacking);

    /// <summary>What an approved transaction still has to load, line by line.</summary>
    private async Task<List<LoadableLineDto>> Loadable(CommercialTransaction transaction)
    {
        var ids = transaction.PackingLists.Where(item => item.ReleasedAt == null).Select(item => item.AllocateProductionOrderId).ToList();
        var lists = await ListsWithStock.AsNoTracking().Where(list => ids.Contains(list.Id) && list.CancelledAt == null).ToListAsync();
        // Before the order is approved, a packing list that was edited or awaits revision is not settled, so it is not loaded.
        if (transaction.Status != CommercialTransactionStatus.Approved)
            lists = lists.Where(list => list.SubmittedAt != null && list.Approved && list.RevisionRequiredAt == null).ToList();
        var loaded = await Loaded(ids);
        return lists.SelectMany(list => list.Products.SelectMany(product => product.FulfilledQuantities
                .GroupBy(line => line.FinishedGoodsTransferNoteId)
                .Select(group => new LoadableLineDto
                {
                    AllocateProductionOrderId = list.Id, PackingListCode = list.Code, ProductId = product.ProductId, ProductName = product.Product?.Name,
                    ProductPackingId = product.ProductPackingId, PackingStyle = product.ProductPacking?.Name, PacksPerShipper = product.ProductPacking?.PackPerShipper,
                    FinishedGoodsTransferNoteId = group.Key, BatchNumber = group.First().FinishedGoodsTransferNote?.BatchManufacturingRecord?.BatchNumber,
                    PlannedPacks = group.Sum(line => line.Quantity) - loaded.GetValueOrDefault((list.Id, group.Key)),
                })))
            .Where(line => line.PlannedPacks > 0).OrderBy(line => line.PackingListCode).ThenBy(line => line.ProductName).ToList();
    }

    /// <summary>Tab 1: costed transactions with packs still to load, approved ones first. The rest can be loaded but not dispatched yet.</summary>
    public async Task<List<ReadyForLoadingDto>> ReadyForLoading(Guid? customerId)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var transactions = await context.CommercialTransactions.AsNoTracking().Include(item => item.Customer).Include(item => item.PackingLists).ThenInclude(item => item.AllocateProductionOrder)
            .Where(item => item.Status != CommercialTransactionStatus.Cancelled && (customerId == null || item.CustomerId == customerId))
            .OrderBy(item => item.ApprovedAt == null).ThenBy(item => item.ApprovedAt).ThenBy(item => item.CreatedAt).ToListAsync();
        var started = await context.LoadingRecords.AsNoTracking().Select(item => item.CommercialTransactionId).Distinct().ToListAsync();
        var ready = new List<ReadyForLoadingDto>();
        foreach (var transaction in transactions)
        {
            var lines = await Loadable(transaction);
            var owed = await Owed(transaction);
            if (lines.Count + owed.Count == 0) continue;
            ready.Add(new ReadyForLoadingDto
            {
                CommercialTransactionId = transaction.Id, Code = transaction.Code, CustomerId = transaction.CustomerId, CustomerName = transaction.Customer?.Name,
                OrderApproved = transaction.Status == CommercialTransactionStatus.Approved,
                Status = started.Contains(transaction.Id) ? "Partially Loaded" : "Ready for Loading",
                PackingLists = transaction.PackingLists.Where(item => item.ReleasedAt == null).Select(item => item.AllocateProductionOrder?.Code).Where(code => code != null).Order().ToList(),
                Lines = lines, Owed = owed,
                Stock = await FreeStock(lines.Select(line => line.ProductPackingId).Concat(owed.Select(line => line.ProductPackingId)).Distinct().ToList(), transaction.CustomerId),
            });
        }
        return ready;
    }
}
