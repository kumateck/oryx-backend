using DOMAIN.Entities.Customers;
using DOMAIN.Entities.ProductionOrders;
using SHARED;

namespace APP.Repository;

/// <summary>
/// Turns an accepted, approved quotation into its customer order, at the quotation's prices and discounts. Used by
/// converting one quotation and by generating department orders from several.
/// </summary>
public static class QuotationOrders
{
    /// <summary>Why the quotation cannot be ordered, or null. The caller checks it has no order yet.</summary>
    public static Error? Refuse(CustomerQuotation quotation)
    {
        if (quotation.Status != CustomerQuotationStatus.Accepted || !quotation.Approved)
            return Error.Conflict("CustomerQuotation.Status", $"Quotation {quotation.Code} is not accepted and approved.");
        if (quotation.ValidUntil < DateTime.UtcNow)
            return Error.Validation("CustomerQuotation.Expired", $"Quotation {quotation.Code} has expired.");
        return null;
    }

    /// <summary>The customer order for a quotation whose items include their product and packing style.</summary>
    public static ProductionOrder Build(CustomerQuotation quotation, Guid userId) => new()
    {
        CustomerId = quotation.CustomerId, Code = $"PO-{quotation.Code}",
        Status = ProductionOrderStatus.Pending, SourceCustomerQuotationId = quotation.Id,
        CreatedById = userId,
        Products =
        [
            .. quotation.Items.Select(item =>
            {
                var perShipper = item.ProductPacking?.PackPerShipper ?? 0;
                return new ProductionOrderProducts
                {
                    ProductId = item.ProductId, TotalOrderQuantity = item.Quantity,
                    VolumePerPiece = item.Product.BaseQuantity > 0 ? item.Product.BaseQuantity : 1m,
                    ProductPackingId = item.ProductPackingId, UnitPrice = item.UnitPrice, PriceListRevisionId = item.PriceListRevisionId, PriceCurrencyId = quotation.CurrencyId,
                    DiscountPercent = item.DiscountPercent,
                    Shippers = perShipper > 0 ? item.Quantity / perShipper : 0,
                    Loose = perShipper > 0 ? item.Quantity % perShipper : item.Quantity,
                };
            })
        ],
    };

    /// <summary>Marks the quotation as made into an order.</summary>
    public static void MarkOrdered(CustomerQuotation quotation, Guid userId)
    {
        quotation.Status = CustomerQuotationStatus.ConvertedToOrder;
        quotation.UpdatedAt = DateTime.UtcNow;
        quotation.LastUpdatedById = userId;
    }
}
