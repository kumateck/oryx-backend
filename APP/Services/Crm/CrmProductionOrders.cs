using APP.Services.Production;
using DOMAIN.Entities.Customers;
using APP.Utils;
using SHARED;
using DOMAIN.Entities.ProductionOrders;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Crm;

/// <summary>
/// Production Orders (CRM and Production): one row per product with open customer demand, each customer's request under it,
/// the total requested packs, the standard yield per batch and the suggested batches. CRM sees the whole company, by department
/// or all departments; Production Planning sees only the signed-in user's production department.
/// </summary>
public sealed class CrmProductionOrders(ApplicationDbContext context)
{
    /// <summary>CRM: company-wide; one department, or all when none is given.</summary>
    public Task<List<CrmProductionProductDto>> ForCompany(Guid? departmentId) => ByProduct(departmentId);

    /// <summary>Production Planning: the signed-in user's production department only.</summary>
    public async Task<Result<List<CrmProductionProductDto>>> ForOwnDepartment()
    {
        if (await OwnDepartment() is not { } own)
            return Error.Validation("ProductionOrders.Department", "Your account is not in a production department.");
        return await ByProduct(own);
    }

    private async Task<List<CrmProductionProductDto>> ByProduct(Guid? department)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var query = context.DepartmentProductionOrderDemands.AsNoTracking()
            .Where(demand => demand.ProductionOrder.DeletedAt == null && demand.ProductionOrder.Status != ProductionOrderStatus.FullPackingReady
                && demand.DepartmentProductionOrder.DeletedAt == null);
        if (department is { } chosen) query = query.Where(demand => demand.DepartmentProductionOrder.DepartmentId == chosen);
        var demands = await query.Select(demand => new
        {
            demand.ProductId, demand.ProductPackingId, demand.DepartmentProductionOrder.DepartmentId, Department = demand.DepartmentProductionOrder.Department.Name,
            Cpo = demand.DepartmentProductionOrder.Code, demand.ProductionOrderId, demand.ProductionOrder.CustomerId, Customer = demand.ProductionOrder.Customer.Name,
            QuotationId = demand.ProductionOrder.SourceCustomerQuotationId, Quotation = demand.ProductionOrder.SourceCustomerQuotation.Code,
            QuotationStatus = (CustomerQuotationStatus?)demand.ProductionOrder.SourceCustomerQuotation.Status,
            OnHold = (bool?)demand.ProductionOrder.SourceCustomerQuotation.OnHold, OrderStatus = demand.ProductionOrder.Status,
            Packs = demand.ProductionOrder.Products.Where(line => line.ProductId == demand.ProductId && line.ProductPackingId == demand.ProductPackingId)
                .Sum(line => line.TotalOrderQuantity),
        }).ToListAsync();
        var productIds = demands.Select(item => item.ProductId).Distinct().ToList();
        var packingIds = demands.Select(item => item.ProductPackingId).OfType<Guid>().Distinct().ToList();
        var products = await context.Products.IgnoreQueryFilters().AsNoTracking().Where(product => productIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id);
        var packings = await context.ProductPackings.IgnoreQueryFilters().AsNoTracking().AsSplitQuery()
            .Include(packing => packing.PackingLists).ThenInclude(row => row.Uom)
            .Where(packing => packingIds.Contains(packing.Id)).ToDictionaryAsync(packing => packing.Id);
        return demands.Where(item => item.Packs > 0)
            .GroupBy(item => (item.ProductId, item.ProductPackingId, item.DepartmentId))
            .Select(group =>
            {
                var first = group.First();
                var product = products.GetValueOrDefault(first.ProductId);
                var packing = first.ProductPackingId is { } id ? packings.GetValueOrDefault(id) : null;
                var row = new CrmProductionProductDto
                {
                    ProductId = first.ProductId, ProductName = product?.Name, ProductCode = product?.Code, ProductPackingId = first.ProductPackingId,
                    PackingStyle = packing?.Name, DepartmentId = first.DepartmentId, DepartmentName = first.Department,
                    Customers = group.OrderBy(item => item.Customer).Select(item => new CrmProductionRequestDto
                    {
                        CustomerId = item.CustomerId, CustomerName = item.Customer, QuotationId = item.QuotationId ?? Guid.Empty, QuotationCode = item.Quotation,
                        ProductionOrderCode = item.Cpo, Packs = item.Packs,
                        Status = CrmQuotationService.Status(item.QuotationStatus ?? CustomerQuotationStatus.ConvertedToOrder, item.OnHold ?? false, item.OrderStatus),
                    }).ToList(),
                    TotalRequestedPacks = group.Sum(item => item.Packs),
                };
                Plan(row, packing);
                return row;
            })
            .OrderBy(row => row.DepartmentName).ThenBy(row => row.ProductName).ToList();
    }

    /// <summary>The suggested batches, as the schedule's batch plan works them out: full batches, then a half batch when half is enough.</summary>
    private static void Plan(CrmProductionProductDto row, DOMAIN.Entities.Products.ProductPacking packing)
    {
        if (packing is null) { row.Problem = "No packing style."; return; }
        var unitsPerPack = PackConversion.UnitsPerPack(packing);
        if (unitsPerPack is not > 0) { row.Problem = PackConversion.CannotConvert(packing); return; }
        if (packing.ExpectedYield <= 0) { row.Problem = $"No standard yield is set on the packing style {packing.Name}."; return; }
        row.StandardYieldPerBatch = decimal.Floor(packing.ExpectedYield / unitsPerPack.Value);
        var needed = row.TotalRequestedPacks * unitsPerPack.Value / packing.ExpectedYield;
        var full = decimal.Floor(needed);
        var rest = needed - full;
        row.HalfBatch = rest > 0 && rest <= 0.5m;
        if (rest > 0.5m) full += 1;
        row.FullBatches = (int)full;
    }

    private async Task<Guid?> OwnDepartment()
    {
        var id = context.CurrentDepartmentId;
        if (id is null) return null;
        var type = await context.Departments.AsNoTracking().Where(item => item.Id == id).Select(item => (DepartmentType?)item.Type).FirstOrDefaultAsync();
        return type == DepartmentType.Production ? id : null;
    }
}
