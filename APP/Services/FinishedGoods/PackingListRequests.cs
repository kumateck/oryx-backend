using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.Materials.Batch;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.FinishedGoods;

/// <summary>A customer request (CPO) the New Customer Packing List dialog can fulfil, with its products.</summary>
public sealed record PackingListRequestDto(Guid DepartmentProductionOrderId, string Code, Guid ProductionOrderId, string OrderCode,
    List<PackingListRequestProductDto> Products);

/// <summary>A requested product card: what is still requested and what the store can pack, in packs, with its batches.</summary>
public sealed record PackingListRequestProductDto(Guid ProductId, string ProductName, string ProductCode, Guid? ProductPackingId, string PackingStyle,
    decimal? PacksPerShipper, decimal Requested, decimal Available, List<PackingListBatchDto> Batches);

/// <summary>A batch of the product in the requested packing style, earliest expiry first.</summary>
public sealed record PackingListBatchDto(Guid FinishedGoodsTransferNoteId, string BatchNumber, DateTime? ManufacturingDate, DateTime? ExpiryDate,
    string PackingStyle, decimal? PacksPerShipper, decimal AvailablePacks);

/// <summary>
/// The choices of the New Customer Packing List (Per Department) dialog: the customer's open requests for one department,
/// each requested product with the packs still requested and the released, unexpired batches that can fill it (FEFO order).
/// Only products the request asks for appear; a product with no stock has no batches and an Available of zero.
/// </summary>
public sealed class PackingListRequests(ApplicationDbContext context)
{
    public async Task<List<PackingListRequestDto>> For(Guid customerId, Guid departmentId)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var demands = await context.DepartmentProductionOrderDemands.AsNoTracking()
            .Where(demand => demand.DepartmentProductionOrder.DeletedAt == null && demand.DepartmentProductionOrder.DepartmentId == departmentId
                && demand.ProductionOrder.DeletedAt == null && demand.ProductionOrder.CustomerId == customerId && demand.ProductionOrder.Approved)
            .Select(demand => new { demand.DepartmentProductionOrderId, demand.DepartmentProductionOrder.Code, demand.ProductionOrderId, OrderCode = demand.ProductionOrder.Code,
                demand.ProductId, demand.ProductPackingId, CreatedAt = demand.DepartmentProductionOrder.CreatedAt })
            .ToListAsync();
        if (demands.Count == 0) return [];
        var orderIds = demands.Select(demand => demand.ProductionOrderId).Distinct().ToList();
        var orders = await context.ProductionOrders.AsNoTracking().AsSplitQuery()
            .Include(order => order.Products).ThenInclude(line => line.FulfilledQuantities)
            .Include(order => order.Products).ThenInclude(line => line.Product)
            .Include(order => order.Products).ThenInclude(line => line.ProductPacking)
            .Where(order => orderIds.Contains(order.Id)).ToListAsync();
        var productIds = demands.Select(demand => demand.ProductId).Distinct().ToList();
        var notes = await context.FinishedGoodsTransferNotes.AsNoTracking().AsSplitQuery()
            .Include(note => note.BatchManufacturingRecord)
            .Include(note => note.ProductPacking).ThenInclude(packing => packing.PackingLists).ThenInclude(level => level.Uom)
            .Where(note => note.IsApproved && note.Approved && productIds.Contains(note.BatchManufacturingRecord.ProductionScheduleProduct.ProductId))
            .Select(note => new { note, note.BatchManufacturingRecord.ProductionScheduleProduct.ProductId })
            .ToListAsync();
        return demands.GroupBy(demand => new { demand.DepartmentProductionOrderId, demand.Code, demand.ProductionOrderId, demand.OrderCode, demand.CreatedAt })
            .OrderBy(group => group.Key.CreatedAt)
            .Select(group =>
            {
                var order = orders.First(item => item.Id == group.Key.ProductionOrderId);
                var products = group.Select(demand => order.Products.FirstOrDefault(line => line.ProductId == demand.ProductId && line.ProductPackingId == demand.ProductPackingId))
                    .Where(line => line is not null && line.RemainingQuantity > 0)
                    .Select(line =>
                    {
                        var batches = notes.Where(item => item.ProductId == line.ProductId && item.note.ProductPackingId == line.ProductPackingId
                                && FinishedGoodsStock.Eligible(item.note) is null)
                            .Select(item => Batch(item.note)).Where(batch => batch is { AvailablePacks: > 0 })
                            .OrderBy(batch => batch.ExpiryDate).ThenBy(batch => batch.BatchNumber).ToList();
                        return new PackingListRequestProductDto(line.ProductId, line.Product?.Name, line.Product?.Code, line.ProductPackingId, line.ProductPacking?.Name,
                            line.ProductPacking?.PackPerShipper, line.RemainingQuantity, batches.Sum(batch => batch.AvailablePacks), batches);
                    }).ToList();
                return new PackingListRequestDto(group.Key.DepartmentProductionOrderId, group.Key.Code, group.Key.ProductionOrderId, group.Key.OrderCode, products);
            })
            .Where(request => request.Products.Count > 0).ToList();
    }

    private static PackingListBatchDto Batch(FinishedGoodsTransferNote note)
    {
        var unitsPerPack = FinishedGoodsUnits.UnitsPerPack(note);
        if (unitsPerPack is not > 0) return null;
        return new PackingListBatchDto(note.Id, note.BatchManufacturingRecord?.BatchNumber, note.BatchManufacturingRecord?.ManufacturingDate,
            note.BatchManufacturingRecord?.ExpiryDate, note.ProductPacking?.Name ?? note.PackingStyleSnapshot,
            FinishedGoodsUnits.PacksPerShipper(note), decimal.Floor(note.AvailableQuantity / unitsPerPack.Value));
    }
}
