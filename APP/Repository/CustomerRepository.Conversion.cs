using System.Data;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.ProductionOrders;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class CustomerRepository
{
    public async Task<Result<Guid>> ConvertQuotationToProductionOrder(Guid quotationId, Guid userId)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        await using var transaction = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync(IsolationLevel.Serializable) : null;
        var quotation = await context.CustomerQuotations
            .Include(item => item.Items).ThenInclude(item => item.Product)
            .Include(item => item.Items).ThenInclude(item => item.ProductPacking)
            .FirstOrDefaultAsync(item => item.Id == quotationId);
        if (quotation is null) return Error.NotFound("CustomerQuotation.NotFound", "Quotation not found.");
        if (QuotationOrders.Refuse(quotation) is { } refused) return refused;
        if (await context.ProductionOrders.AnyAsync(item => item.SourceCustomerQuotationId == quotationId))
            return Error.Conflict("CustomerQuotation.Converted", "Quotation already has a production order.");

        var deletedProduct = await DeletedProductGuard.Refuse(context, quotation.Items.Select(item => item.ProductId));
        if (deletedProduct is not null) return deletedProduct;

        var order = QuotationOrders.Build(quotation, userId);
        QuotationOrders.MarkOrdered(quotation, userId);
        await context.ProductionOrders.AddAsync(order);
        await context.SaveChangesAsync();

        await approvalRepository.CreateInitialApprovalsAsync(nameof(ProductionOrder), order.Id);

        if (transaction is not null) await transaction.CommitAsync();
        return order.Id;
    }
}
