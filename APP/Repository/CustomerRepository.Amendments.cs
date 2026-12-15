using System.Data;
using APP.Services.Authorization;
using APP.Utils;
using DOMAIN.Entities.Customers;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class CustomerRepository
{
    /// <summary>
    /// Records the customer's change to a quotation already made into their customer order, as the next revision
    /// of it, and sends it for quotation approval. Approval then changes the customer order. A line without a price
    /// keeps the order line's price; a new product's price resolves as on a new quotation.
    /// </summary>
    public async Task<Result<Guid>> AmendQuotation(Guid quotationId, AmendCustomerQuotationRequest request, Guid userId)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        await using var transaction = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync(IsolationLevel.Serializable) : null;
        if (!(await CurrentPermissionSet.Load(context, userId)).Contains(PermissionKeys.CanAmendCustomerQuotation))
            return Error.Forbidden("CustomerQuotation.Permission", "Your current permissions do not allow amending a customer's quotation.");
        if (string.IsNullOrWhiteSpace(request?.Reason) || request.Reason.Trim().Length > 450)
            return Error.Validation("CustomerQuotation.Reason", "Record why the customer changed the order (at most 450 characters).");
        if (request.ValidUntil < DateTime.UtcNow)
            return Error.Validation("CustomerQuotation.ValidUntil", "The amendment's validity cannot be in the past.");

        var root = await context.CustomerQuotations.Include(item => item.Customer).FirstOrDefaultAsync(item => item.Id == quotationId);
        if (root is null) return Error.NotFound("CustomerQuotation.NotFound", "Quotation not found.");
        var order = await QuotationAmendments.OrderOf(context, root);
        if (order.IsFailure) return order.Error;
        if (await context.CustomerQuotations.AnyAsync(item => item.AmendsQuotationId == root.Id
                && (item.Status == CustomerQuotationStatus.Draft || item.Status == CustomerQuotationStatus.Sent || (item.Status == CustomerQuotationStatus.Accepted && item.AmendmentAppliedAt == null))))
            return Error.Conflict("CustomerQuotation.AmendmentPending", "An amendment of this quotation is already waiting for approval.");
        if (await context.Approvals.CountAsync(item => item.ItemType == nameof(CustomerQuotation)) > 1)
            return Error.Conflict("CustomerQuotation.ApprovalAmbiguous", "Multiple quotation approval configurations exist.");

        var items = request.Items ?? [];
        var productIds = items.Select(item => item.ProductId).Distinct().ToList();
        var deleted = await DeletedProductGuard.Refuse(context, productIds);
        if (deleted is not null) return deleted;
        var products = await context.Products.IgnoreQueryFilters().Where(item => productIds.Contains(item.Id) && !item.DeletedAt.HasValue).ToDictionaryAsync(item => item.Id);
        if (products.Count != productIds.Count) return Error.NotFound("Product.NotFound", "One or more products were not found.");
        var packingIds = items.Select(item => item.ProductPackingId).Distinct().ToList();
        var packingProducts = await context.ProductPackings.Where(item => packingIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.ProductId);
        if (packingProducts.Count != packingIds.Count) return Error.NotFound("ProductPacking.NotFound", "One or more packing styles were not found.");
        if (items.Any(item => packingProducts[item.ProductPackingId] != item.ProductId))
            return Error.Validation("CustomerQuotation.Packing", "Each packing style must belong to the product on its line.");

        var baseCurrencyId = await CustomerPricingResolver.BaseCurrencyIdAsync(context);
        var lines = new List<QuotationAmendments.Line>();
        foreach (var item in items)
        {
            var existing = order.Value.Products.FirstOrDefault(line => line.ProductId == item.ProductId && line.ProductPackingId == item.ProductPackingId);
            var price = item.UnitPrice ?? existing?.UnitPrice;
            var revision = item.UnitPrice.HasValue ? null : existing?.PriceListRevisionId;
            if (!price.HasValue)
            {
                var resolved = await ResolveUnitPrice(root.Customer, products[item.ProductId], item.ProductPackingId, baseCurrencyId, DateTime.UtcNow);
                if (resolved.IsFailure) return resolved.Error;
                if (resolved.Value.CurrencyId != root.CurrencyId)
                    return Error.Validation("CustomerQuotation.Currency", $"Enter the unit price of {products[item.ProductId].Name}: its resolved price is in a different currency from the order.");
                price = resolved.Value.UnitPrice;
                revision = resolved.Value.PriceListRevisionId;
            }
            lines.Add(new QuotationAmendments.Line(item.ProductId, item.ProductPackingId, item.Quantity, price.Value, revision, item.DiscountPercent));
        }
        var problem = await QuotationAmendments.Check(context, order.Value, lines);
        if (problem is not null) return problem;

        var number = await context.CustomerQuotations.Where(item => item.AmendsQuotationId == root.Id).Select(item => (int?)item.Revision).MaxAsync() ?? 0;
        var amendment = new CustomerQuotation
        {
            CustomerId = root.CustomerId, CurrencyId = root.CurrencyId, Code = $"{root.Code}-R{number + 1}",
            Status = CustomerQuotationStatus.Sent, ValidUntil = request.ValidUntil, CreatedById = userId,
            AmendsQuotationId = root.Id, Revision = number + 1, AmendmentReason = request.Reason.Trim(),
            Items =
            [
                .. lines.Select(line => new CustomerQuotationItem
                {
                    ProductId = line.ProductId, ProductPackingId = line.PackingId, Quantity = line.Quantity, UnitPrice = line.UnitPrice,
                    PriceListRevisionId = line.PriceListRevisionId, DiscountPercent = line.DiscountPercent, CreatedById = userId,
                })
            ],
        };
        if (await context.CustomerQuotations.AnyAsync(item => item.Code == amendment.Code))
            return Error.Conflict("CustomerQuotation.Code", $"Quotation code {amendment.Code} already exists.");
        await context.CustomerQuotations.AddAsync(amendment);
        await context.SaveChangesAsync();
        await approvalRepository.CreateInitialApprovalsAsync(nameof(CustomerQuotation), amendment.Id);
        if (transaction is not null) await transaction.CommitAsync();
        return amendment.Id;
    }
}
