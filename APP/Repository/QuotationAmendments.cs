using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.ProductionOrders;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>
/// A customer's change to a quotation already made into their customer order. The amendment lists every line the
/// order should now have. Once fulfilment has started, an increase must be covered by finished goods stock now:
/// otherwise the change cannot be made. No line can go below what has already left the premises. When the amendment
/// is approved it changes the customer order, and every packing list still on site is flagged to be revised.
/// </summary>
public static class QuotationAmendments
{
    public sealed record Line(Guid ProductId, Guid PackingId, int Quantity, decimal UnitPrice, Guid? PriceListRevisionId, decimal DiscountPercent);

    /// <summary>The customer order a converted quotation became, with its lines and what they have been packed from.</summary>
    public static async Task<Result<ProductionOrder>> OrderOf(ApplicationDbContext context, CustomerQuotation root)
    {
        if (root.AmendsQuotationId.HasValue)
            return Error.Validation("CustomerQuotation.Amendment", "Amend the original quotation, not one of its amendments.");
        if (root.Status != CustomerQuotationStatus.ConvertedToOrder)
            return Error.Conflict("CustomerQuotation.NotOrdered", $"Quotation {root.Code} is not a customer order yet; change the quotation itself.");
        var order = await context.ProductionOrders.AsSplitQuery()
            .Include(item => item.Products).ThenInclude(line => line.FulfilledQuantities)
            .FirstOrDefaultAsync(item => item.SourceCustomerQuotationId == root.Id);
        return order is null
            ? Error.NotFound("CustomerQuotation.Order", $"The customer order made from quotation {root.Code} was not found.")
            : order;
    }

    /// <summary>Why the amendment cannot be made to this order now, or null.</summary>
    public static async Task<Error?> Check(ApplicationDbContext context, ProductionOrder order, IReadOnlyList<Line> lines)
    {
        if (lines.Count == 0)
            return Error.Validation("CustomerQuotation.Items", "An amendment keeps at least one product; to stop the whole order, cancel it instead.");
        if (lines.GroupBy(line => (line.ProductId, line.PackingId)).Any(group => group.Count() > 1))
            return Error.Conflict("CustomerQuotation.DuplicateItem", "Product and packing combinations must be unique.");
        if (lines.Any(line => line.Quantity <= 0 || line.UnitPrice < 0 || line.DiscountPercent is < 0 or > 100))
            return Error.Validation("CustomerQuotation.Item", "Quantity, price and discount are outside allowed ranges.");

        var departed = await DepartedPacks(context, order.Id);
        foreach (var (key, packs) in departed)
        {
            var asked = lines.FirstOrDefault(line => line.ProductId == key.ProductId && line.PackingId == key.PackingId)?.Quantity ?? 0;
            // More than was ordered can have left; keeping or raising the ordered quantity is then still fine.
            var ordered = order.Products.FirstOrDefault(line => line.ProductId == key.ProductId && line.ProductPackingId == key.PackingId)?.TotalOrderQuantity ?? 0;
            if (asked < packs && asked < ordered)
                return Error.Validation("CustomerQuotation.Departed",
                    $"{packs} packs of a product have already left the premises; the order cannot go below that.");
        }

        var changed = lines.Count != order.Products.Count(line => line.TotalOrderQuantity > 0) || lines.Any(line =>
            Existing(order, line) is not { } existing || existing.TotalOrderQuantity != line.Quantity
            || existing.UnitPrice != line.UnitPrice || existing.DiscountPercent != line.DiscountPercent);
        if (!changed) return Error.Validation("CustomerQuotation.Unchanged", "The amendment changes nothing on the customer order.");

        if (!await FulfilmentStarted(context, order.Id)) return null;
        foreach (var line in lines)
        {
            var existing = Existing(order, line);
            if (line.Quantity <= (existing?.TotalOrderQuantity ?? 0)) continue;
            var needed = line.Quantity - (existing?.FulfilledQuantities.Sum(packed => packed.Quantity) ?? 0);
            if (needed <= 0) continue;
            var free = await FreePacks(context, line.ProductId, line.PackingId, order.CustomerId);
            if (needed > free)
            {
                var name = await context.Products.IgnoreQueryFilters().Where(product => product.Id == line.ProductId).Select(product => product.Name).FirstOrDefaultAsync();
                return Error.Validation("CustomerQuotation.Stock",
                    $"{name ?? "A product"}: the change needs {needed:0.##} packs from finished goods stock, but only {free:0.##} are available. It can be made once there is stock.");
            }
        }
        return null;
    }

    /// <summary>Changes the customer order to the approved amendment and flags its packing lists still on site.</summary>
    public static async Task<Result> Apply(ApplicationDbContext context, CustomerQuotation amendment, Guid? actorId)
    {
        if (!amendment.AmendsQuotationId.HasValue) return Result.Success();
        var root = await context.CustomerQuotations.FirstAsync(item => item.Id == amendment.AmendsQuotationId);
        var items = await context.Set<CustomerQuotationItem>().Where(item => item.CustomerQuotationId == amendment.Id).ToListAsync();
        var order = await OrderOf(context, root);
        if (order.IsFailure) return order.Error;
        var lines = items.Select(item => new Line(item.ProductId, item.ProductPackingId, item.Quantity, item.UnitPrice, item.PriceListRevisionId, item.DiscountPercent)).ToList();
        var problem = await Check(context, order.Value, lines);
        if (problem is not null) return problem;

        var now = DateTime.UtcNow;
        var customerOrder = order.Value;
        var packingIds = lines.Select(line => line.PackingId).ToList();
        var perShipper = await context.ProductPackings.Where(packing => packingIds.Contains(packing.Id)).ToDictionaryAsync(packing => packing.Id, packing => packing.PackPerShipper);
        var productIds = lines.Select(line => line.ProductId).ToList();
        var volumes = await context.Products.IgnoreQueryFilters().Where(product => productIds.Contains(product.Id)).ToDictionaryAsync(product => product.Id, product => product.BaseQuantity);
        foreach (var line in lines)
        {
            var target = Existing(customerOrder, line);
            if (target is null)
            {
                target = new ProductionOrderProducts
                {
                    ProductId = line.ProductId, ProductPackingId = line.PackingId, PriceCurrencyId = root.CurrencyId,
                    VolumePerPiece = volumes.GetValueOrDefault(line.ProductId) > 0 ? volumes[line.ProductId] : 1m,
                };
                customerOrder.Products.Add(target);
            }
            var shipper = perShipper.GetValueOrDefault(line.PackingId);
            target.TotalOrderQuantity = line.Quantity;
            target.Shippers = shipper > 0 ? line.Quantity / shipper : 0;
            target.Loose = shipper > 0 ? line.Quantity % shipper : line.Quantity;
            target.UnitPrice = line.UnitPrice;
            target.PriceListRevisionId = line.PriceListRevisionId;
            target.DiscountPercent = line.DiscountPercent;
        }
        foreach (var dropped in customerOrder.Products.Where(existing => !lines.Any(line => line.ProductId == existing.ProductId && line.PackingId == existing.ProductPackingId)).ToList())
        {
            // A line with packs still on a packing list stays at zero until that list is revised.
            dropped.TotalOrderQuantity = 0; dropped.Shippers = 0; dropped.Loose = 0;
            if (dropped.FulfilledQuantities.Sum(packed => packed.Quantity) == 0) await RemoveLine(context, customerOrder, dropped);
        }
        foreach (var line in customerOrder.Products) line.Fulfilled = line.RemainingQuantity <= 0;
        customerOrder.Status = OrderStatus(customerOrder);
        customerOrder.LastUpdatedById = actorId;
        customerOrder.UpdatedAt = now;

        var reason = $"Quotation {amendment.Code} changed the customer order: {amendment.AmendmentReason}";
        var onSite = await context.AllocateProductionOrders
            .Where(list => list.ProductionOrderId == customerOrder.Id && list.CancelledAt == null && list.DispatchedAt == null && list.DeliveredAt == null)
            .ToListAsync();
        foreach (var list in onSite)
        {
            list.RevisionRequiredAt = now;
            list.RevisionRequiredByQuotationId = amendment.Id;
            list.RevisionRequiredReason = reason.Length > 500 ? reason[..500] : reason;
        }

        var earlier = await context.CustomerQuotations
            .Where(item => (item.Id == root.Id || item.AmendsQuotationId == root.Id) && item.Id != amendment.Id && item.SupersededAt == null
                && (item.Id == root.Id || item.AmendmentAppliedAt != null))
            .ToListAsync();
        foreach (var item in earlier) item.SupersededAt = now;
        amendment.Status = CustomerQuotationStatus.ConvertedToOrder;
        amendment.AmendmentAppliedAt = now;
        return Result.Success();
    }

    /// <summary>Removes order lines left at zero with nothing packed, for example after their packing list was revised.</summary>
    public static async Task RemoveEmptyLines(ApplicationDbContext context, ProductionOrder order)
    {
        foreach (var line in order.Products.Where(line => line.TotalOrderQuantity == 0 && line.FulfilledQuantities.Sum(packed => packed.Quantity) == 0).ToList())
            await RemoveLine(context, order, line);
        foreach (var line in order.Products) line.Fulfilled = line.RemainingQuantity <= 0;
        order.Status = OrderStatus(order);
    }

    /// <summary>Products whose quantity the amendment increased over the revision it replaced: those must come from stock.</summary>
    public static async Task<List<(Guid ProductId, Guid PackingId, int Increase)>> TopUps(ApplicationDbContext context, Guid amendmentId)
    {
        var amendment = await context.CustomerQuotations.Include(item => item.Items).FirstOrDefaultAsync(item => item.Id == amendmentId);
        if (amendment?.AmendsQuotationId is not { } rootId) return [];
        var previous = await context.CustomerQuotations.Include(item => item.Items)
            .Where(item => (item.Id == rootId || (item.AmendsQuotationId == rootId && item.AmendmentAppliedAt != null)) && item.Revision < amendment.Revision)
            .OrderByDescending(item => item.Revision).FirstOrDefaultAsync();
        return amendment.Items.Select(item => (item.ProductId, item.ProductPackingId,
                Increase: item.Quantity - (previous?.Items.FirstOrDefault(old => old.ProductId == item.ProductId && old.ProductPackingId == item.ProductPackingId)?.Quantity ?? 0)))
            .Where(item => item.Increase > 0).ToList();
    }

    /// <summary>Whole packs of the product in its packing style that are released, in date, not yet on a packing list and not held for another customer.</summary>
    public static async Task<decimal> FreePacks(ApplicationDbContext context, Guid productId, Guid packingId, Guid customerId)
    {
        var notes = await context.FinishedGoodsTransferNotes.AsSplitQuery()
            .Include(note => note.BatchManufacturingRecord)
            .Include(note => note.ProductPacking).ThenInclude(packing => packing.PackingLists).ThenInclude(row => row.Uom)
            .Where(note => note.IsApproved && note.Approved && !note.IsOnHold && !note.RequiresStockReconciliation && note.ProductPackingId == packingId
                && note.BatchManufacturingRecord.ProductionScheduleProduct.ProductId == productId)
            .ToListAsync();
        return notes.Where(note => FinishedGoodsStock.HeldForAnother(note, customerId) is null).Sum(note => FinishedGoodsUnits.UnitsPerPack(note) is decimal perPack && perPack > 0 ? decimal.Floor(note.AvailableQuantity / perPack) : 0);
    }

    /// <summary>Packs that have left the premises, per product and packing style.</summary>
    public static async Task<Dictionary<(Guid ProductId, Guid? PackingId), decimal>> DepartedPacks(ApplicationDbContext context, Guid orderId)
    {
        var lists = await context.AllocateProductionOrders.AsSplitQuery().Include(list => list.Products).ThenInclude(product => product.FulfilledQuantities)
            .Where(list => list.ProductionOrderId == orderId && list.CancelledAt == null && (list.DispatchedAt != null || list.DeliveredAt != null))
            .ToListAsync();
        return lists.SelectMany(list => list.Products)
            .GroupBy(product => (product.ProductId, product.ProductPackingId))
            .ToDictionary(group => group.Key, group => group.Sum(product => product.FulfilledQuantities.Sum(packed => packed.Quantity)));
    }

    /// <summary>Fulfilment has started once the order has a packing list that is open or was retired for revision.</summary>
    private static Task<bool> FulfilmentStarted(ApplicationDbContext context, Guid orderId) =>
        context.AllocateProductionOrders.AnyAsync(list => list.ProductionOrderId == orderId && (list.CancelledAt == null || list.RevisedAt != null));

    private static ProductionOrderProducts Existing(ProductionOrder order, Line line) =>
        order.Products.FirstOrDefault(existing => existing.ProductId == line.ProductId && existing.ProductPackingId == line.PackingId);

    private static async Task RemoveLine(ApplicationDbContext context, ProductionOrder order, ProductionOrderProducts line)
    {
        order.Products.Remove(line);
        var demands = await context.DepartmentProductionOrderDemands
            .Where(demand => demand.ProductionOrderId == order.Id && demand.ProductId == line.ProductId && demand.ProductPackingId == line.ProductPackingId)
            .ToListAsync();
        context.DepartmentProductionOrderDemands.RemoveRange(demands);
    }

    private static ProductionOrderStatus OrderStatus(ProductionOrder order) =>
        order.Products.All(line => line.Fulfilled) ? ProductionOrderStatus.FullPackingReady
        : order.Products.Any(line => line.Fulfilled || line.FulfilledQuantities.Count > 0) ? ProductionOrderStatus.PartialPackingReady
        : ProductionOrderStatus.Pending;
}
