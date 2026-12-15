using APP.Utils;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Products;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class CustomerRepository
{
    public async Task<Result<Guid>> CreateQuotation(
        Guid customerId, CreateCustomerQuotationRequest request, Guid userId)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var customer = await context.Customers.AsNoTracking().FirstOrDefaultAsync(item => item.Id == customerId);
        if (customer is null) return Error.NotFound("Customer.NotFound", "Customer not found.");
        if (request.ValidUntil < DateTime.UtcNow)
            return Error.Validation("CustomerQuotation.ValidUntil", "Quotation validity cannot be in the past.");
        if (request.Items.Count == 0)
            return Error.Validation("CustomerQuotation.Items", "At least one item is required.");
        if (request.Items.GroupBy(item => new { item.ProductId, item.ProductPackingId }).Any(group => group.Count() > 1))
            return Error.Conflict("CustomerQuotation.DuplicateItem", "Product and packing combinations must be unique.");
        if (await context.CustomerQuotations.AnyAsync(item => item.Code == request.Code.Trim()))
            return Error.Conflict("CustomerQuotation.Code", "Quotation code already exists.");

        var productIds = request.Items.Select(item => item.ProductId).Distinct().ToList();
        var productPackingIds = request.Items.Select(item => item.ProductPackingId).Distinct().ToList();

        var deletedProduct = await DeletedProductGuard.Refuse(context, productIds);
        if (deletedProduct is not null) return deletedProduct;
        var products = await context.Products.IgnoreQueryFilters()
            .Where(item => productIds.Contains(item.Id) && !item.DeletedAt.HasValue)
            .ToDictionaryAsync(item => item.Id);
        if (products.Count != productIds.Count) return Error.NotFound("Product.NotFound", "One or more products were not found.");
        var packingProducts = await context.ProductPackings.Where(item => productPackingIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, item => item.ProductId);
        if (packingProducts.Count != productPackingIds.Count)
            return Error.NotFound("ProductPacking.NotFound", "One or more packing styles were not found.");
        if (request.Items.Any(item => packingProducts[item.ProductPackingId] != item.ProductId))
            return Error.Validation("CustomerQuotation.Packing", "Each packing style must belong to the product on its line.");

        var priceDate = DateTime.UtcNow;
        var baseCurrencyId = await CustomerPricingResolver.BaseCurrencyIdAsync(context);
        var currency = await ResolveQuotationCurrency(customer, request.Items, products, baseCurrencyId, priceDate);
        if (currency.IsFailure) return currency.Error;

        var quotation = new CustomerQuotation
        {
            CustomerId = customerId, CurrencyId = currency.Value,
            Code = request.Code.Trim(), Status = CustomerQuotationStatus.Draft,
            ValidUntil = request.ValidUntil, CreatedById = userId,
        };
        foreach (var requestItem in request.Items)
        {
            if (requestItem.Quantity <= 0 || requestItem.DiscountPercent is < 0 or > 100)
                return Error.Validation("CustomerQuotation.Item", "Quantity and discount are outside allowed ranges.");
            var price = requestItem.UnitPrice;
            Guid? priceListRevisionId = null;
            if (!price.HasValue)
            {
                var resolved = await ResolveUnitPrice(
                    customer, products[requestItem.ProductId], requestItem.ProductPackingId, baseCurrencyId, priceDate);
                if (resolved.IsFailure) return resolved.Error;
                price = resolved.Value.UnitPrice;
                priceListRevisionId = resolved.Value.PriceListRevisionId;
            }
            if (price < 0) return Error.Validation("CustomerQuotation.Price", "Unit price cannot be negative.");
            quotation.Items.Add(new CustomerQuotationItem
            {
                ProductId = requestItem.ProductId, ProductPackingId = requestItem.ProductPackingId,
                Quantity = requestItem.Quantity, UnitPrice = price.Value, PriceListRevisionId = priceListRevisionId,
                DiscountPercent = requestItem.DiscountPercent, CreatedById = userId,
            });
        }
        await context.CustomerQuotations.AddAsync(quotation);
        await context.SaveChangesAsync();
        return quotation.Id;
    }

    public async Task<Result<ResolvedQuotationPriceDto>> ResolveQuotationUnitPrice(
        Guid customerId, Guid productId, Guid productPackingId, DateTime asOf)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var customer = await context.Customers.AsNoTracking().FirstOrDefaultAsync(item => item.Id == customerId);
        if (customer is null) return Error.NotFound("Customer.NotFound", "Customer not found.");

        var deletedProduct = await DeletedProductGuard.Refuse(context, productId);
        if (deletedProduct is not null) return deletedProduct;
        var product = await context.Products.IgnoreQueryFilters()
            .FirstOrDefaultAsync(item => item.Id == productId && !item.DeletedAt.HasValue);
        if (product is null) return Error.NotFound("Product.NotFound", "Product not found.");
        if (!await context.ProductPackings.AnyAsync(item => item.Id == productPackingId && item.ProductId == productId))
            return Error.NotFound("ProductPacking.NotFound", "Packing style not found.");
        var baseCurrencyId = await CustomerPricingResolver.BaseCurrencyIdAsync(context);
        return await ResolveUnitPrice(customer, product, productPackingId, baseCurrencyId, asOf);
    }

    /// <summary>
    /// Same precedence <see cref="CreateQuotation"/> applies when a request omits a unit price:
    /// the single active pricing agreement for this customer/product/packing, else the product's
    /// list price. Backed by <see cref="CustomerPricingResolver"/> so the quotation, production
    /// order, and production schedule report paths can never disagree on what "the resolved
    /// price" means. The price must already be in the customer's preferred currency (when one
    /// is set): a list price or agreement in another currency is rejected, never converted.
    /// </summary>
    private async Task<Result<ResolvedQuotationPriceDto>> ResolveUnitPrice(
        Customer customer, Product product, Guid productPackingId, Guid? baseCurrencyId, DateTime asOf)
    {
        var resolution = await CustomerPricingResolver.ResolveAsync(context, customer.Id, product.Id, productPackingId,
            product.Price, CustomerPricingResolver.ListPriceCurrency(product, baseCurrencyId), asOf);
        if (resolution.Ambiguous)
            return Error.Conflict("CustomerPricing.Ambiguous", "Multiple active pricing agreements match.");
        if (!resolution.FromAgreement && resolution.UnitPrice <= 0)
            return Error.Validation(
                "CustomerQuotation.PriceRequired",
                $"{product.Name} has no list price. Set it in Finance > Costing, add a pricing agreement, or enter the unit price.");
        if (!resolution.CurrencyId.HasValue)
            return Error.Validation(
                "CustomerQuotation.CurrencyRequired",
                $"The list price of {product.Name} has no currency. Set it in Finance > Costing.");
        if (customer.CurrencyId.HasValue && resolution.CurrencyId != customer.CurrencyId)
            return Error.Conflict("CustomerPricing.Currency", resolution.FromAgreement
                ? "Active pricing currency differs from the customer's preferred currency."
                : $"The list price of {product.Name} is in a different currency from the customer's preferred currency. Add a pricing agreement in the customer's currency or enter the unit price.");
        return new ResolvedQuotationPriceDto
        {
            UnitPrice = resolution.UnitPrice, FromAgreement = resolution.FromAgreement, CurrencyId = resolution.CurrencyId,
            PriceListRevisionId = resolution.PriceListRevisionId,
        };
    }

    public async Task<Result<CustomerQuotationDto>> GetQuotation(Guid quotationId, DateTime? asOf = null)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var quotation = await QuotationQuery().FirstOrDefaultAsync(item => item.Id == quotationId);
        if (quotation is null) return Error.NotFound("CustomerQuotation.NotFound", "Quotation not found.");
        var dto = MapQuotation(quotation, asOf ?? DateTime.UtcNow);
        // The original and its amendments, so either one shows the whole history of the customer's order.
        var rootId = quotation.AmendsQuotationId ?? quotation.Id;
        dto.Revisions = await context.CustomerQuotations.AsNoTracking()
            .Where(item => item.Id == rootId || item.AmendsQuotationId == rootId)
            .OrderBy(item => item.Revision)
            .Select(item => new CustomerQuotationRevisionDto
            {
                Id = item.Id, Code = item.Code, Revision = item.Revision, Status = item.Status, Approved = item.Approved,
                AmendmentReason = item.AmendmentReason, CreatedAt = item.CreatedAt, AmendmentAppliedAt = item.AmendmentAppliedAt, SupersededAt = item.SupersededAt,
            })
            .ToListAsync();
        if (dto.Revisions.Count == 1 && dto.Revisions[0].Revision == 0 && quotation.Status != CustomerQuotationStatus.ConvertedToOrder) dto.Revisions = [];
        return dto;
    }

    public async Task<Result<Paginateable<IEnumerable<CustomerQuotationDto>>>> GetActiveQuotations(
        Guid customerId, int page, int pageSize, DateTime? asOf = null)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        if (!await CustomerExists(customerId)) return Error.NotFound("Customer.NotFound", "Customer not found.");
        var date = asOf ?? DateTime.UtcNow;
        var query = QuotationQuery().Where(item => item.CustomerId == customerId && item.ValidUntil >= date
            && item.Status != CustomerQuotationStatus.Rejected
            && item.Status != CustomerQuotationStatus.Expired
            && item.Status != CustomerQuotationStatus.ConvertedToOrder);
        return await PaginationHelper.GetPaginatedResultAsync(query, page, pageSize,
            item => MapQuotation(item, date));
    }

    public async Task<Result<List<CustomerQuotationDto>>> GetConvertibleQuotations(
        Guid customerId, DateTime? asOf = null)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        if (!await CustomerExists(customerId))
            return Error.NotFound("Customer.NotFound", "Customer not found.");
        var date = asOf ?? DateTime.UtcNow;
        var quotations = await QuotationQuery()
            .Where(item => item.CustomerId == customerId
                && item.Status == CustomerQuotationStatus.Accepted
                && item.Approved
                && item.ValidUntil >= date
                && !context.ProductionOrders.Any(order =>
                    order.SourceCustomerQuotationId == item.Id))
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync();
        return quotations.Select(item => MapQuotation(item, date)).ToList();
    }

    private IQueryable<CustomerQuotation> QuotationQuery()
        => context.CustomerQuotations.AsNoTracking().AsSplitQuery().Include(item => item.Customer)
            .Include(item => item.Currency).Include(item => item.Items).ThenInclude(item => item.Product)
            .Include(item => item.Items).ThenInclude(item => item.ProductPacking).Include(item => item.Approvals);

    private static CustomerQuotationDto MapQuotation(CustomerQuotation item, DateTime asOf) => new()
    {
        Id = item.Id, CreatedAt = item.CreatedAt, CustomerId = item.CustomerId,
        CustomerName = item.Customer?.Name, Code = item.Code,
        Currency = item.Currency is null ? null : new CurrencyDto { Id = item.Currency.Id, Name = item.Currency.Name, Symbol = item.Currency.Symbol },
        Status = item.ValidUntil < asOf && item.Status is CustomerQuotationStatus.Draft or CustomerQuotationStatus.Sent
            ? CustomerQuotationStatus.Expired : item.Status,
        ValidUntil = item.ValidUntil, Approved = item.Approved,
        Items =
        [
            .. item.Items.Select(line => new CustomerQuotationItemDto
            {
                Id = line.Id, CreatedAt = line.CreatedAt, ProductId = line.ProductId,
                ProductName = line.Product?.Name, Quantity = line.Quantity, ProductPackingId = line.ProductPackingId,
                ProductPackingName = line.ProductPacking?.Name, UnitPrice = line.UnitPrice, PriceListRevisionId = line.PriceListRevisionId,
                PackPerShipper = line.ProductPacking?.PackPerShipper ?? 0,
                Shippers = line.ProductPacking != null && line.ProductPacking.PackPerShipper > 0
                    ? line.Quantity / line.ProductPacking.PackPerShipper : 0,
                Loose = line.ProductPacking != null && line.ProductPacking.PackPerShipper > 0
                    ? line.Quantity % line.ProductPacking.PackPerShipper : line.Quantity,
                DiscountPercent = line.DiscountPercent, TotalValue = line.TotalValue,
            })
        ],
        TotalValue = item.Items.Sum(line => line.TotalValue),
        Approvals =
        [
            .. item.Approvals.OrderBy(stage => stage.Order).Select(stage => new CustomerQuotationApprovalDto
            {
                Id = stage.Id, Order = stage.Order, Required = stage.Required, Status = stage.Status,
                ApprovalTime = stage.ApprovalTime, Comments = stage.Comments,
            })
        ],
        AmendsQuotationId = item.AmendsQuotationId, Revision = item.Revision, AmendmentReason = item.AmendmentReason,
        AmendmentAppliedAt = item.AmendmentAppliedAt, SupersededAt = item.SupersededAt,
    };
}
