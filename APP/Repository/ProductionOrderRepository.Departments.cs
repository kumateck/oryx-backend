using APP.Services.Reviews;
using APP.Services.Authorization;
using System.Data;
using APP.Utils;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.ProductionOrders;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>
/// Department production orders: management chooses approved quotations (and customer orders not yet sent to a
/// department), and each production department gets one order with every customer's demand for its products. The
/// customer orders underneath keep the prices, packing lists, invoices and waybills, as before.
/// </summary>
public partial class ProductionOrderRepository
{
    private const int MaxGenerationSources = 100;

    /// <summary>One customer's demand for a product, from a customer order line or, before it is made, a quotation item.</summary>
    private sealed record DemandSeed(
        Department Department, ProductionOrder Order, CustomerQuotation Quotation, Customer Customer,
        Guid ProductId, Guid? ProductPackingId, DOMAIN.Entities.Products.Product Product, DOMAIN.Entities.Products.ProductPacking Packing);

    /// <summary>Approved quotations not yet ordered, and customer orders with products not yet on a department order.</summary>
    public async Task<Result<DepartmentProductionOrderSourcesDto>> GetDepartmentOrderSources()
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var now = DateTime.UtcNow;
        var ordered = context.ProductionOrders.Where(order => order.SourceCustomerQuotationId != null).Select(order => order.SourceCustomerQuotationId);
        var quotations = await context.CustomerQuotations.AsNoTracking().AsSplitQuery()
            .Include(item => item.Customer)
            .Include(item => item.Items).ThenInclude(item => item.Product).ThenInclude(item => item.Department)
            .Include(item => item.Items).ThenInclude(item => item.ProductPacking)
            .Where(item => item.Status == CustomerQuotationStatus.Accepted && item.Approved && item.ValidUntil >= now && !ordered.Contains(item.Id))
            .OrderBy(item => item.Customer.Name).ThenBy(item => item.Code)
            .ToListAsync();
        var orders = await OpenCustomerOrders(null);
        var taken = await TakenDemands(orders.Select(order => order.Id).ToList());
        return new DepartmentProductionOrderSourcesDto
        {
            Quotations = [.. quotations.Select(quotation => new DepartmentOrderSourceDto
            {
                Id = quotation.Id, Code = quotation.Code, Customer = CustomerOf(quotation.Customer), CreatedAt = quotation.CreatedAt, ValidUntil = quotation.ValidUntil,
                Lines = [.. quotation.Items.Select(item => new DepartmentOrderSourceLineDto { Product = ProductOf(item.Product, item.ProductPacking), Department = DepartmentOf(item.Product?.Department), Quantity = item.Quantity })],
            })],
            CustomerOrders = [.. orders.Select(order => (order, lines: order.Products.Where(line => !taken.Contains((order.Id, line.ProductId, line.ProductPackingId))).ToList()))
                .Where(item => item.lines.Count > 0)
                .Select(item => new DepartmentOrderSourceDto
                {
                    Id = item.order.Id, Code = item.order.Code, Customer = CustomerOf(item.order.Customer), CreatedAt = item.order.CreatedAt,
                    Lines = [.. item.lines.Select(line => new DepartmentOrderSourceLineDto { Product = ProductOf(line.Product, line.ProductPacking), Department = DepartmentOf(line.Product?.Department), Quantity = line.RemainingQuantity })],
                })],
        };
    }

    /// <summary>The department orders the chosen quotations and customer orders would make. Nothing is saved.</summary>
    public async Task<Result<List<DepartmentProductionOrderDto>>> PreviewDepartmentOrders(GenerateDepartmentProductionOrdersRequest request)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var plan = await PlanDemands(request, Guid.Empty);
        if (plan.IsFailure) return plan.Error ?? plan.Errors[0];
        return plan.Value.seeds.GroupBy(seed => seed.Department.Id)
            .Select(group => Describe(new DepartmentProductionOrder { Department = group.First().Department, DepartmentId = group.Key }, group.ToList()))
            .OrderBy(order => order.Department.Name).ToList();
    }

    /// <summary>
    /// Makes the customer orders for the chosen quotations, then one department order per department with every
    /// customer's demand for its products, all under one generation reference.
    /// </summary>
    public async Task<Result<DepartmentProductionOrderGenerationDto>> GenerateDepartmentOrders(GenerateDepartmentProductionOrdersRequest request, Guid userId)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        await using var transaction = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync(IsolationLevel.Serializable) : null;
        // Generating converts quotations into orders; the grant is read again inside the transaction.
        if (!(await CurrentPermissionSet.Load(context, userId)).Contains(PermissionKeys.CanConvertCustomerQuotation))
            return Error.Forbidden("DepartmentProductionOrder.Permission", "Your current permissions do not allow generating production orders.");
        var plan = await PlanDemands(request, userId);
        if (plan.IsFailure) return plan.Error ?? plan.Errors[0];
        var (seeds, quotations) = plan.Value;

        var newOrders = seeds.Select(seed => seed.Order).Where(order => order.Id == Guid.Empty).Distinct().ToList();
        foreach (var quotation in quotations) QuotationOrders.MarkOrdered(quotation, userId);
        await context.ProductionOrders.AddRangeAsync(newOrders);
        await context.SaveChangesAsync();
        foreach (var order in newOrders) await approvalRepository.CreateInitialApprovalsAsync(nameof(ProductionOrder), order.Id);

        var today = DateTime.UtcNow.Date;
        var made = await context.DepartmentProductionOrders.IgnoreQueryFilters().Where(order => order.CreatedAt >= today)
            .Select(order => order.GenerationId).Distinct().CountAsync();
        var generation = new DepartmentProductionOrderGenerationDto { GenerationId = Guid.NewGuid(), GenerationCode = $"PRD-{today:yyMMdd}-{made + 1:D3}" };
        var created = new List<(DepartmentProductionOrder order, List<DemandSeed> seeds)>();
        foreach (var group in seeds.GroupBy(seed => seed.Department.Id).OrderBy(group => group.First().Department.Name))
        {
            var department = group.First().Department;
            var order = new DepartmentProductionOrder
            {
                GenerationId = generation.GenerationId, GenerationCode = generation.GenerationCode, DepartmentId = department.Id, CreatedById = userId,
                Code = $"{generation.GenerationCode}-{DepartmentTag(department)}",
                Demands = [.. group.Select(seed => new DepartmentProductionOrderDemand { ProductionOrderId = seed.Order.Id, ProductId = seed.ProductId, ProductPackingId = seed.ProductPackingId })],
            };
            await context.DepartmentProductionOrders.AddAsync(order);
            created.Add((order, group.ToList()));
        }
        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        generation.Orders = [.. created.Select(item => Summarise(Describe(item.order, item.seeds)))];
        return generation;
    }

    /// <summary>
    /// Department orders, newest first. A user of a production department sees only their department's; management
    /// and the finished goods warehouse see every department's and may choose one.
    /// </summary>
    public async Task<Result<Paginateable<IEnumerable<DepartmentProductionOrderListDto>>>> GetDepartmentOrders(
        int page, int pageSize, string searchQuery, Guid? departmentId, bool? fulfilled)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var department = await DepartmentScope() ?? departmentId;
        var query = DepartmentOrdersQuery();
        if (department is not null) query = query.Where(order => order.DepartmentId == department);
        var described = (await query.OrderByDescending(order => order.CreatedAt).ToListAsync()).Select(order => Describe(order, SeedsOf(order)));
        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            // By order or generation number, customer, customer order or product.
            var words = searchQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            described = described.Where(order =>
            {
                var text = string.Join(' ', new[] { order.Code, order.GenerationCode }.Concat(order.Lines.SelectMany(line =>
                    new[] { line.Product?.Name, line.Product?.Code }.Concat(line.Customers.SelectMany(item => new[] { item.Customer?.Name, item.CustomerOrderCode, item.QuotationCode })))));
                return words.All(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
            });
        }
        var rows = described.Select(Summarise).ToList();
        if (fulfilled is not null) rows = rows.Where(row => row.Fulfilled == fulfilled).ToList();
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 1000);
        var pageCount = (int)Math.Ceiling(rows.Count / (double)pageSize);
        return new Paginateable<IEnumerable<DepartmentProductionOrderListDto>>
        {
            Data = rows.Skip((page - 1) * pageSize).Take(pageSize).ToList(), PageIndex = page, PageCount = pageCount, TotalRecordCount = rows.Count,
        };
    }

    /// <summary>One department order, product first, each customer's demand underneath.</summary>
    public async Task<Result<DepartmentProductionOrderDto>> GetDepartmentOrder(Guid id)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var own = await DepartmentScope();
        var order = await DepartmentOrdersQuery().FirstOrDefaultAsync(item => item.Id == id);
        if (order is null || (own is not null && order.DepartmentId != own))
            return Error.NotFound("DepartmentProductionOrder.NotFound", "Department production order not found.");
        var dto = Describe(order, SeedsOf(order));
        dto.Signers = await DocumentSigners.Of(context, order);
        return dto;
    }

    private IQueryable<DepartmentProductionOrder> DepartmentOrdersQuery() => context.DepartmentProductionOrders.AsNoTracking().AsSplitQuery()
        .Include(order => order.Department)
        .Include(order => order.CreatedBy)
        .Include(order => order.Demands).ThenInclude(demand => demand.Product)
        .Include(order => order.Demands).ThenInclude(demand => demand.ProductPacking)
        .Include(order => order.Demands).ThenInclude(demand => demand.ProductionOrder).ThenInclude(item => item.Customer)
        .Include(order => order.Demands).ThenInclude(demand => demand.ProductionOrder).ThenInclude(item => item.SourceCustomerQuotation)
        .Include(order => order.Demands).ThenInclude(demand => demand.ProductionOrder).ThenInclude(item => item.Products);

    /// <summary>
    /// A user of a production department is kept to that department's orders by the server, whatever the request
    /// asks. Anyone else (management, the finished goods warehouse, a user with no department recorded) sees every
    /// department's.
    /// </summary>
    private async Task<Guid?> DepartmentScope()
    {
        var id = context.CurrentDepartmentId;
        if (id is null) return null;
        var type = await context.Departments.AsNoTracking().Where(item => item.Id == id).Select(item => (DepartmentType?)item.Type).FirstOrDefaultAsync();
        return type == DepartmentType.Production ? id : null;
    }

    private static List<DemandSeed> SeedsOf(DepartmentProductionOrder order) => [.. order.Demands.Select(demand => new DemandSeed(
        order.Department, demand.ProductionOrder, demand.ProductionOrder?.SourceCustomerQuotation, demand.ProductionOrder?.Customer,
        demand.ProductId, demand.ProductPackingId, demand.Product, demand.ProductPacking))];

    /// <summary>Checks the chosen sources and lists every customer demand they hold, with the customer orders still to make.</summary>
    private async Task<Result<(List<DemandSeed> seeds, List<CustomerQuotation> quotations)>> PlanDemands(GenerateDepartmentProductionOrdersRequest request, Guid userId)
    {
        var quotationIds = (request?.QuotationIds ?? []).Distinct().ToList();
        var orderIds = (request?.CustomerOrderIds ?? []).Distinct().ToList();
        if (quotationIds.Count + orderIds.Count == 0)
            return Error.Validation("DepartmentProductionOrder.Sources", "Choose at least one approved quotation or customer order.");
        if (quotationIds.Count + orderIds.Count > MaxGenerationSources)
            return Error.Validation("DepartmentProductionOrder.Sources", $"Choose at most {MaxGenerationSources} quotations and orders at a time.");

        var quotations = await context.CustomerQuotations.AsSplitQuery()
            .Include(item => item.Customer)
            .Include(item => item.Items).ThenInclude(item => item.Product).ThenInclude(item => item.Department)
            .Include(item => item.Items).ThenInclude(item => item.ProductPacking)
            .Where(item => quotationIds.Contains(item.Id)).ToListAsync();
        if (quotations.Count != quotationIds.Count)
            return Error.NotFound("CustomerQuotation.NotFound", "A chosen quotation was not found.");
        foreach (var quotation in quotations)
            if (QuotationOrders.Refuse(quotation) is { } refused) return refused;
        var converted = await context.ProductionOrders.Where(order => order.SourceCustomerQuotationId != null && quotationIds.Contains(order.SourceCustomerQuotationId.Value))
            .Select(order => order.Code).FirstOrDefaultAsync();
        if (converted is not null)
            return Error.Conflict("CustomerQuotation.Converted", $"A chosen quotation already has customer order {converted}.");
        var deletedProduct = await DeletedProductGuard.Refuse(context, quotations.SelectMany(item => item.Items).Select(item => item.ProductId));
        if (deletedProduct is not null) return deletedProduct;

        var orders = await OpenCustomerOrders(orderIds);
        if (orders.Count != orderIds.Count)
            return Error.Conflict("ProductionOrder.NotOpen", "A chosen customer order was not found, was rejected or is fully packed.");
        var taken = await TakenDemands(orderIds);

        var seeds = new List<DemandSeed>();
        foreach (var quotation in quotations.OrderBy(item => item.Customer?.Name).ThenBy(item => item.Code))
        {
            var order = QuotationOrders.Build(quotation, userId);
            foreach (var item in quotation.Items)
                seeds.Add(new DemandSeed(item.Product?.Department, order, quotation, quotation.Customer, item.ProductId, item.ProductPackingId, item.Product, item.ProductPacking));
        }
        foreach (var order in orders.OrderBy(item => item.Customer?.Name).ThenBy(item => item.Code))
        {
            var open = order.Products.Where(line => !taken.Contains((order.Id, line.ProductId, line.ProductPackingId))).ToList();
            if (open.Count == 0)
                return Error.Conflict("DepartmentProductionOrder.Taken", $"Every product of customer order {order.Code} is already on a department order.");
            foreach (var line in open)
                seeds.Add(new DemandSeed(line.Product?.Department, order, order.SourceCustomerQuotation, order.Customer, line.ProductId, line.ProductPackingId, line.Product, line.ProductPacking));
        }
        // One demand per customer order, product and packing style, even when an order repeats a line.
        seeds = [.. seeds.DistinctBy(seed => (seed.Order, seed.ProductId, seed.ProductPackingId))];
        var homeless = seeds.FirstOrDefault(seed => seed.Department is null);
        if (homeless is not null)
            return Error.Validation("DepartmentProductionOrder.Department", $"{homeless.Product?.Name ?? "A product"} has no production department. Set its department first.");
        return (seeds, quotations);
    }

    /// <summary>Customer orders that are not deleted, rejected or fully packed; all of them when no ids are given.</summary>
    private Task<List<ProductionOrder>> OpenCustomerOrders(List<Guid> ids)
    {
        var query = context.ProductionOrders.AsSplitQuery()
            .Include(order => order.Customer)
            .Include(order => order.SourceCustomerQuotation)
            .Include(order => order.Products).ThenInclude(line => line.Product).ThenInclude(product => product.Department)
            .Include(order => order.Products).ThenInclude(line => line.ProductPacking)
            .Where(order => order.ApprovalRejectedAt == null && order.Status != ProductionOrderStatus.FullPackingReady);
        if (ids is not null) query = query.Where(order => ids.Contains(order.Id));
        return query.OrderBy(order => order.Customer.Name).ThenBy(order => order.Code).ToListAsync();
    }

    private async Task<HashSet<(Guid, Guid, Guid?)>> TakenDemands(List<Guid> orderIds) =>
        [.. (await context.DepartmentProductionOrderDemands.AsNoTracking()
            .Where(demand => orderIds.Contains(demand.ProductionOrderId))
            .Select(demand => new { demand.ProductionOrderId, demand.ProductId, demand.ProductPackingId }).ToListAsync())
            .Select(demand => (demand.ProductionOrderId, demand.ProductId, demand.ProductPackingId))];

    /// <summary>A department order, product first: every customer's part read from their customer order line.</summary>
    private static DepartmentProductionOrderDto Describe(DepartmentProductionOrder order, List<DemandSeed> seeds)
    {
        var lines = seeds.GroupBy(seed => (seed.ProductId, seed.ProductPackingId)).Select(group =>
        {
            var first = group.First();
            var customers = group.Select(seed =>
            {
                var matching = seed.Order?.Products.Where(line => line.ProductId == seed.ProductId && line.ProductPackingId == seed.ProductPackingId).ToList() ?? [];
                var ordered = matching.Sum(line => (decimal)line.TotalOrderQuantity);
                var packed = matching.Sum(line => line.FulfilledQuantities.Sum(item => item.Quantity));
                var done = matching.Count > 0 && matching.All(line => line.Fulfilled);
                return new DepartmentOrderDemandDto
                {
                    Customer = CustomerOf(seed.Customer), CustomerOrderId = seed.Order?.Id is { } id && id != Guid.Empty ? id : null, CustomerOrderCode = seed.Order?.Code,
                    QuotationId = seed.Quotation?.Id, QuotationCode = seed.Quotation?.Code,
                    Ordered = ordered, Shippers = matching.Sum(line => line.Shippers), Loose = matching.Sum(line => line.Loose), Fulfilled = packed,
                    Remaining = done ? 0 : Math.Max(0, ordered - packed),
                    Approved = seed.Order?.Approved == true, Rejected = seed.Order?.ApprovalRejectedAt != null, PromisedDeliveryDate = seed.Order?.PromisedDeliveryDate,
                };
            }).OrderBy(item => item.Customer?.Name).ThenBy(item => item.CustomerOrderCode).ToList();
            return new DepartmentOrderLineDto
            {
                Product = ProductOf(first.Product, first.Packing), Customers = customers,
                // A rejected customer order is shown but not counted: nothing is made for it unless it is sent again.
                Ordered = customers.Where(item => !item.Rejected).Sum(item => item.Ordered), Fulfilled = customers.Where(item => !item.Rejected).Sum(item => item.Fulfilled),
                Remaining = customers.Where(item => !item.Rejected).Sum(item => item.Remaining),
            };
        }).OrderBy(line => line.Product?.Name).ThenBy(line => line.Product?.PackingName).ToList();
        return new DepartmentProductionOrderDto
        {
            Id = order.Id, Code = order.Code, GenerationId = order.GenerationId, GenerationCode = order.GenerationCode, Department = DepartmentOf(order.Department),
            CreatedAt = order.CreatedAt, CreatedBy = order.CreatedBy is null ? null : $"{order.CreatedBy.FirstName} {order.CreatedBy.LastName}".Trim(),
            Lines = lines, Products = lines.Count, Customers = seeds.Select(seed => seed.Customer?.Id).Distinct().Count(),
            Ordered = lines.Sum(line => line.Ordered), Remaining = lines.Sum(line => line.Remaining),
            Fulfilled = lines.Count > 0 && lines.All(line => line.Remaining <= 0),
        };
    }

    private static DepartmentProductionOrderListDto Summarise(DepartmentProductionOrderDto order) => new()
    {
        Id = order.Id, Code = order.Code, GenerationId = order.GenerationId, GenerationCode = order.GenerationCode, Department = order.Department,
        CreatedAt = order.CreatedAt, CreatedBy = order.CreatedBy, Products = order.Products, Customers = order.Customers,
        Ordered = order.Ordered, Remaining = order.Remaining, Fulfilled = order.Fulfilled,
    };

    private static string DepartmentTag(Department department)
    {
        var tag = string.IsNullOrWhiteSpace(department.Code) ? department.Name : department.Code;
        tag = new string((tag ?? "DEPT").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        return tag.Length > 12 ? tag[..12] : tag.Length == 0 ? "DEPT" : tag;
    }

    private static DepartmentOrderCustomerDto CustomerOf(Customer customer) => customer is null ? null
        : new DepartmentOrderCustomerDto { Id = customer.Id, Name = customer.Name, Address = customer.Address };

    private static DepartmentOrderNamedDto DepartmentOf(Department department) => department is null ? null
        : new DepartmentOrderNamedDto { Id = department.Id, Code = department.Code, Name = department.Name };

    private static DepartmentOrderProductDto ProductOf(DOMAIN.Entities.Products.Product product, DOMAIN.Entities.Products.ProductPacking packing) => product is null ? null
        : new DepartmentOrderProductDto { Id = product.Id, Code = product.Code, Name = product.Name, PackingId = packing?.Id, PackingName = packing?.Name, PackPerShipper = packing?.PackPerShipper ?? 0 };
}
