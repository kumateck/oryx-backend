using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.ProductionOrders;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class ProductionOrderRepository
{
    /// <summary>
    /// Builds packing lists from a received transfer note instead of choosing batches by hand. The note's customer
    /// names the orders: that customer's approved production orders still waiting for this product in this packing
    /// style, earliest promised delivery first, then oldest. Each order gets one packing list of whole packs, up to
    /// what it still needs, until the note has no whole pack left. Whatever is left (more than the customer ordered)
    /// becomes general stock, which may serve any customer. An order the goods cannot fill stays open, to be
    /// completed by a later production. Every list passes the same checks as a hand-made one and starts its own approval. All lists are
    /// saved together, or none.
    /// </summary>
    public Task<Result<List<Guid>>> GeneratePackingListsFromTransferNote(
        Guid transferNoteId, GeneratePackingListFromTransferNoteRequest request) =>
        FinishedGoodsStock.Write(context, PermissionKeys.CanGeneratePackingList, null,
            () => GeneratePackingListsFromTransferNoteCore(transferNoteId, request));

    private async Task<Result<List<Guid>>> GeneratePackingListsFromTransferNoteCore(
        Guid transferNoteId, GeneratePackingListFromTransferNoteRequest request)
    {
        var note = await context.FinishedGoodsTransferNotes.AsSplitQuery()
            .Include(item => item.BatchManufacturingRecord).ThenInclude(batch => batch.ProductionScheduleProduct)
            .Include(item => item.ProductPacking).ThenInclude(packing => packing.PackingLists).ThenInclude(row => row.Uom)
            .FirstOrDefaultAsync(item => item.Id == transferNoteId);
        if (note is null)
            return Error.NotFound("FinishedGoodsTransferNote.NotFound", "Transfer note not found.");
        if (!note.IsApproved)
            return Error.Validation("FinishedGoodsTransferNote.NotReceived", "Receive the goods into the store before building a packing list.");
        if (note.HeldForCustomerId is not { } customerId)
            return Error.Validation("FinishedGoodsTransferNote.NoCustomer",
                note.CustomerId is null
                    ? "This transfer is general stock. Build the packing list from the customer's production order."
                    : "What is left of this transfer is already general stock. Build the packing list from the customer's production order.");
        var eligibility = FinishedGoodsStock.Eligible(note);
        if (eligibility is not null) return eligibility;
        var productId = note.BatchManufacturingRecord?.ProductionScheduleProduct?.ProductId;
        if (productId is null || note.ProductPackingId is null)
            return Error.Validation("FinishedGoodsTransferNote.Packing", "This transfer has no product or packing style to match an order.");
        var unitsPerPack = FinishedGoodsUnits.UnitsPerPack(note);
        if (unitsPerPack is not > 0)
            return Error.Validation("FinishedGoodsTransferNote.Packing", PackConversion.CannotConvert(note.ProductPacking));

        var packsLeft = decimal.Floor(note.AvailableQuantity / unitsPerPack.Value);
        if (packsLeft <= 0)
            return Error.Validation("FinishedGoodsTransferNote.Empty", "No whole pack of this transfer is left to pack.");

        var packingId = note.ProductPackingId;
        var orders = await context.ProductionOrders.AsSplitQuery()
            .Include(order => order.Products).ThenInclude(line => line.FulfilledQuantities)
            .Where(order => order.CustomerId == customerId && order.Approved && order.ApprovalRejectedAt == null
                && order.Products.Any(line => line.ProductId == productId && line.ProductPackingId == packingId && !line.Fulfilled))
            .OrderBy(order => order.PromisedDeliveryDate ?? DateTime.MaxValue).ThenBy(order => order.CreatedAt)
            .ToListAsync();

        // Each list is of the product's department and, when the customer's request exists there, fulfils it.
        var departmentId = await context.Products.IgnoreQueryFilters().Where(product => product.Id == productId)
            .Select(product => product.DepartmentId).FirstOrDefaultAsync();
        var orderIds = orders.Select(order => order.Id).ToList();
        var requests = await context.DepartmentProductionOrderDemands.AsNoTracking()
            .Where(demand => orderIds.Contains(demand.ProductionOrderId) && demand.ProductId == productId && demand.ProductPackingId == packingId
                && demand.DepartmentProductionOrder.DeletedAt == null && demand.DepartmentProductionOrder.DepartmentId == departmentId)
            .Select(demand => new { demand.ProductionOrderId, demand.DepartmentProductionOrderId }).ToListAsync();

        var created = new List<Guid>();
        foreach (var order in orders)
        {
            if (packsLeft <= 0) break;
            var line = order.Products.FirstOrDefault(item => item.ProductId == productId && item.ProductPackingId == packingId
                && !item.Fulfilled && item.RemainingQuantity > 0);
            if (line is null) continue;
            var packs = Math.Min(decimal.Floor(line.RemainingQuantity), packsLeft);
            if (packs <= 0) continue;
            var allocation = await CreateProductOrderAllocationCore(new AllocateProductionOrderRequest
            {
                ProductionOrderId = order.Id,
                DepartmentId = departmentId,
                DepartmentProductionOrderId = requests.FirstOrDefault(item => item.ProductionOrderId == order.Id)?.DepartmentProductionOrderId,
                // Nothing is chosen by hand, so the list goes straight to Costing instead of waiting as a draft.
                Submit = true,
                FefoExceptionReason = request?.FefoExceptionReason,
                Products =
                [
                    new AllocateProductionOrderProductRequest
                    {
                        ProductId = productId.Value, ProductPackingId = packingId,
                        FulfilledQuantities = [new AllocateProductQuantityRequest { FinishedGoodsTransferNoteId = note.Id, Quantity = packs }],
                    },
                ],
            });
            if (allocation.IsFailure) return allocation.Error;
            created.Add(allocation.Value);
            packsLeft -= packs;
        }

        // Packs the customer did not order are surplus: they become general stock for any customer's order.
        if (packsLeft > 0)
            note.CustomerHoldReleasedAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
        return created;
    }
}
