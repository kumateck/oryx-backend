using APP.Repository;
using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.Products;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Crm;

/// <summary>
/// CRM quotations as the Final Finished Goods Processes document describes them. A quotation is drafted, then
/// "Submit & generate production orders" makes its customer order and one Customer Production Order (CPO-001) per
/// department, each holding the quotation's products of that department. A submitted quotation can still be edited:
/// its customer order and production orders change with it until packing lists cover every product. Holding and
/// releasing each take a note; a held quotation allows no other action.
/// </summary>
public sealed class CrmQuotationService(ApplicationDbContext context, TimeProvider clock = null)
{
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    // ---------------------------------------------------------------- reading

    /// <summary>Customer Quotations & Orders, newest first; filtered to one customer in Customer Management.</summary>
    public async Task<Paginateable<IEnumerable<CrmQuotationRowDto>>> List(Guid? customerId, int page, int pageSize, string search)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var query = Quotations().AsNoTracking();
        if (customerId is { } customer) query = query.Where(item => item.CustomerId == customer);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim().ToLower();
            query = query.Where(item => item.Code.ToLower().Contains(text) || item.Customer.Name.ToLower().Contains(text));
        }
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var total = await query.CountAsync();
        var ids = await query.OrderByDescending(item => item.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize).Select(item => item.Id).ToListAsync();
        var rows = await Rows(ids);
        return new Paginateable<IEnumerable<CrmQuotationRowDto>>
        {
            Data = ids.Select(id => rows[id]).ToList(), PageIndex = page, PageCount = (int)Math.Ceiling(total / (double)pageSize), TotalRecordCount = total,
        };
    }

    /// <summary>One quotation with its lines, its production orders and its holds.</summary>
    public async Task<Result<CrmQuotationDto>> Get(Guid id)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var quotation = await Quotations().AsNoTracking().AsSplitQuery()
            .Include(item => item.Items).ThenInclude(item => item.Product).ThenInclude(product => product.Department)
            .Include(item => item.Items).ThenInclude(item => item.ProductPacking)
            .Include(item => item.Holds)
            .FirstOrDefaultAsync(item => item.Id == id);
        if (quotation is null) return NotFound;
        var row = (await Rows([id]))[id];
        var cpos = await context.DepartmentProductionOrders.AsNoTracking().Where(order => order.CustomerQuotationId == id)
            .OrderBy(order => order.Code).Select(order => new CrmProductionOrderRefDto
                { Id = order.Id, Code = order.Code, DepartmentName = order.Department.Name, Products = order.Demands.Count }).ToListAsync();
        var people = await People(quotation.Holds.Select(hold => (Guid?)hold.ById));
        return new CrmQuotationDto
        {
            Id = row.Id, Code = row.Code, CustomerId = row.CustomerId, CustomerName = row.CustomerName, QuotationDate = row.QuotationDate,
            RequiredDeliveryDate = row.RequiredDeliveryDate, Products = row.Products, TotalPacks = row.TotalPacks, Status = row.Status, HoldNote = row.HoldNote,
            Notes = quotation.Notes, ProductionOrders = cpos,
            Lines = quotation.Items.OrderBy(item => item.CreatedAt).Select(item =>
            {
                var perShipper = item.ProductPacking?.PackPerShipper ?? 0;
                var (shippers, loose) = Entered(item, perShipper);
                return new CrmQuotationLineDto
                {
                    ProductId = item.ProductId, ProductName = item.Product?.Name, ProductCode = item.Product?.Code, ProductPackingId = item.ProductPackingId,
                    PackingStyle = item.ProductPacking?.Name, PackPerShipper = perShipper, Shippers = shippers, Loose = loose, TotalPacks = item.Quantity,
                    DepartmentName = item.Product?.Department?.Name,
                };
            }).ToList(),
            Holds = quotation.Holds.OrderByDescending(hold => hold.At).Select(hold => new CrmQuotationHoldDto
                { Held = hold.Held, Note = hold.Note, By = people.GetValueOrDefault(hold.ById), At = hold.At }).ToList(),
        };
    }

    // ---------------------------------------------------------------- writing

    /// <summary>Create Quotation: saved as a draft, or submitted to generate its production orders.</summary>
    public Task<Result<CrmQuotationRowDto>> Create(SaveCrmQuotationRequest request) =>
        FinishedGoodsStock.Write<CrmQuotationRowDto>(context, PermissionKeys.CanCreateCustomerQuotation, null, async () =>
        {
            if (request?.Submit == true && await FinishedGoodsStock.Require(context, PermissionKeys.CanConvertCustomerQuotation) is { } refused) return refused;
            var checkedLines = await CheckRequest(request, null);
            if (checkedLines.IsFailure) return checkedLines.Error;
            var quotation = new CustomerQuotation
            {
                CustomerId = request.CustomerId, Code = await NextCode("QT-", Quotations().IgnoreQueryFilters().Select(item => item.Code)),
                CurrencyId = await CustomerPricingResolver.BaseCurrencyIdAsync(context) ?? Guid.Empty,
                Status = CustomerQuotationStatus.Draft, CreatedById = context.CurrentActorId, CreatedAt = Now,
            };
            if (quotation.CurrencyId == Guid.Empty) return Error.Validation("CustomerQuotation.Currency", "No base currency is set, so the quotation cannot be priced. Set one in Finance > Cashflow > Currency setup (Reporting base currency), then save the quotation again.");
            Fill(quotation, request, checkedLines.Value);
            await context.CustomerQuotations.AddAsync(quotation);
            if (request.Submit)
            {
                var submitted = await Submit(quotation);
                if (submitted.IsFailure) return submitted.Error;
            }
            await context.SaveChangesAsync();
            return (await Rows([quotation.Id]))[quotation.Id];
        });

    /// <summary>
    /// Edit: a draft is changed and saved again, or submitted. A submitted quotation changes its customer order and production
    /// orders with it: products can be added and quantities raised, lowered or removed, never below what is already on packing lists.
    /// </summary>
    public async Task<Result<CrmQuotationRowDto>> Update(Guid id, SaveCrmQuotationRequest request)
    {
        var status = await context.CustomerQuotations.Where(item => item.Id == id).Select(item => (CustomerQuotationStatus?)item.Status).FirstOrDefaultAsync();
        var key = status == CustomerQuotationStatus.ConvertedToOrder ? PermissionKeys.CanAmendCustomerQuotation : PermissionKeys.CanCreateCustomerQuotation;
        return await FinishedGoodsStock.Write<CrmQuotationRowDto>(context, key, null, async () =>
        {
            var quotation = await Tracked(id);
            if (quotation is null) return NotFound;
            if (quotation.OnHold) return OnHold(quotation);
            var checkedLines = await CheckRequest(request, quotation);
            if (checkedLines.IsFailure) return checkedLines.Error;
            if (quotation.Status == CustomerQuotationStatus.ConvertedToOrder)
            {
                if (request.CustomerId != quotation.CustomerId)
                    return Error.Validation("CustomerQuotation.Customer", "A submitted quotation keeps its customer.");
                var changed = await ChangeOrder(quotation, checkedLines.Value);
                if (changed.IsFailure) return changed.Error;
                ReplaceItems(quotation, request, checkedLines.Value);
            }
            else
            {
                if (request.Submit && await FinishedGoodsStock.Require(context, PermissionKeys.CanConvertCustomerQuotation) is { } refused) return refused;
                ReplaceItems(quotation, request, checkedLines.Value);
                if (request.Submit)
                {
                    var submitted = await Submit(quotation);
                    if (submitted.IsFailure) return submitted.Error;
                }
            }
            quotation.UpdatedAt = Now; quotation.LastUpdatedById = context.CurrentActorId;
            await context.SaveChangesAsync();
            return (await Rows([quotation.Id]))[quotation.Id];
        });
    }

    /// <summary>Copy / Duplicate to draft: a new draft with the same customer, delivery date, lines and notes, dated today.</summary>
    public Task<Result<CrmQuotationRowDto>> Copy(Guid id) =>
        FinishedGoodsStock.Write<CrmQuotationRowDto>(context, PermissionKeys.CanCreateCustomerQuotation, null, async () =>
        {
            var source = await Tracked(id);
            if (source is null) return NotFound;
            if (source.OnHold) return OnHold(source);
            var copy = new CustomerQuotation
            {
                CustomerId = source.CustomerId, CurrencyId = source.CurrencyId, Status = CustomerQuotationStatus.Draft,
                Code = await NextCode("QT-", Quotations().IgnoreQueryFilters().Select(item => item.Code)),
                QuotationDate = Now.Date, RequiredDeliveryDate = source.RequiredDeliveryDate, ValidUntil = source.ValidUntil, Notes = source.Notes,
                CreatedById = context.CurrentActorId, CreatedAt = Now,
                Items = source.Items.Select(item => new CustomerQuotationItem
                {
                    ProductId = item.ProductId, ProductPackingId = item.ProductPackingId, Quantity = item.Quantity, Shippers = item.Shippers, Loose = item.Loose,
                    CreatedAt = Now, CreatedById = context.CurrentActorId,
                }).ToList(),
            };
            await context.CustomerQuotations.AddAsync(copy);
            await context.SaveChangesAsync();
            return (await Rows([copy.Id]))[copy.Id];
        });

    /// <summary>Delete: only a draft, which has no customer or production order behind it.</summary>
    public Task<Result> Delete(Guid id) =>
        FinishedGoodsStock.Write(context, PermissionKeys.CanDeleteCustomerQuotation, null, async () =>
        {
            var quotation = await Tracked(id);
            if (quotation is null) return NotFound;
            if (quotation.OnHold) return OnHold(quotation);
            if (quotation.Status != CustomerQuotationStatus.Draft)
                return Error.Conflict("CustomerQuotation.Submitted", $"Quotation {quotation.Code} is submitted; only a draft can be deleted.");
            (quotation.DeletedAt, quotation.LastDeletedById) = (Now, context.CurrentActorId);
            await context.SaveChangesAsync();
            return Result.Success();
        });

    /// <summary>Hold: the quotation allows no action until it is released. The note says why.</summary>
    public Task<Result> Hold(Guid id, CrmQuotationNoteRequest request) => SetHold(id, request, true);

    /// <summary>Release: the quotation can be used again. The note says why.</summary>
    public Task<Result> Release(Guid id, CrmQuotationNoteRequest request) => SetHold(id, request, false);

    private Task<Result> SetHold(Guid id, CrmQuotationNoteRequest request, bool hold) =>
        FinishedGoodsStock.Write(context, PermissionKeys.CanHoldCustomerQuotation, null, async () =>
        {
            var note = request?.Note?.Trim();
            if (string.IsNullOrEmpty(note))
                return Error.Validation("CustomerQuotation.HoldNote", hold ? "Write a note for holding this quotation." : "Write a note for releasing this quotation.");
            if (note.Length > 1000) return Error.Validation("CustomerQuotation.HoldNote", "Keep the note within 1,000 characters.");
            var quotation = await Tracked(id);
            if (quotation is null) return NotFound;
            if (quotation.OnHold == hold)
                return Error.Conflict("CustomerQuotation.Hold", hold ? $"Quotation {quotation.Code} is already on hold." : $"Quotation {quotation.Code} is not on hold.");
            if (hold && await OrderStatus(quotation.Id) == ProductionOrderStatus.FullPackingReady)
                return Error.Conflict("CustomerQuotation.Fulfilled", $"Quotation {quotation.Code} is fully fulfilled.");
            quotation.OnHold = hold;
            quotation.Holds.Add(new CustomerQuotationHold { Held = hold, Note = note, ById = context.CurrentActorId ?? Guid.Empty, At = Now });
            (quotation.UpdatedAt, quotation.LastUpdatedById) = (Now, context.CurrentActorId);
            await context.SaveChangesAsync();
            return Result.Success();
        });

    // ---------------------------------------------------------------- submitting and changing the orders

    /// <summary>Makes the customer order and one Customer Production Order per department.</summary>
    private async Task<Result> Submit(CustomerQuotation quotation)
    {
        var lines = quotation.Items;
        var products = await Products(lines.Select(item => item.ProductId));
        if (lines.Select(item => products[item.ProductId]).FirstOrDefault(product => product.DepartmentId is null) is { } homeless)
            return Error.Validation("CustomerQuotation.Department", $"{homeless.Name} has no department, so no production order can be made for it.");
        var order = new ProductionOrder
        {
            CustomerId = quotation.CustomerId, Code = $"PO-{quotation.Code}", Status = ProductionOrderStatus.Pending, SourceCustomerQuotationId = quotation.Id,
            SourceCustomerQuotation = quotation, CreatedById = context.CurrentActorId, CreatedAt = Now, PromisedDeliveryDate = quotation.RequiredDeliveryDate,
            // The process document has no approval of the customer order: submitting the quotation generates it.
            Approved = true,
        };
        foreach (var item in lines) order.Products.Add(OrderLine(item, products[item.ProductId], quotation.CurrencyId));
        await context.ProductionOrders.AddAsync(order);
        quotation.Status = CustomerQuotationStatus.ConvertedToOrder;
        quotation.Approved = true;
        (quotation.SubmittedAt, quotation.SubmittedById) = (Now, context.CurrentActorId);
        await SyncProductionOrders(quotation, order, products);
        return Result.Success();
    }

    private async Task<Result> ChangeOrder(CustomerQuotation quotation, IReadOnlyList<Line> lines)
    {
        var order = await context.ProductionOrders.AsSplitQuery().Include(item => item.Products).ThenInclude(line => line.FulfilledQuantities)
            .FirstOrDefaultAsync(item => item.SourceCustomerQuotationId == quotation.Id);
        if (order is null) return Error.NotFound("CustomerQuotation.Order", $"The customer order of quotation {quotation.Code} was not found.");
        if (order.Status == ProductionOrderStatus.FullPackingReady)
            return Error.Conflict("CustomerQuotation.Fulfilled", $"Packing lists cover every product of quotation {quotation.Code}; it can no longer change.");
        var products = await Products(lines.Select(line => line.ProductId));
        if (lines.Select(line => products[line.ProductId]).FirstOrDefault(product => product.DepartmentId is null) is { } homeless)
            return Error.Validation("CustomerQuotation.Department", $"{homeless.Name} has no department, so no production order can be made for it.");
        foreach (var existing in order.Products)
        {
            var packed = (int)existing.FulfilledQuantities.Sum(item => item.Quantity);
            var asked = lines.FirstOrDefault(line => line.ProductId == existing.ProductId && line.PackingId == existing.ProductPackingId)?.Total ?? 0;
            // A packing list can hold more than was ordered; an unchanged or increased quantity is then still fine.
            if (asked < packed && asked < existing.TotalOrderQuantity)
                return Error.Validation("CustomerQuotation.Packed",
                    $"{existing.Product?.Name ?? products.GetValueOrDefault(existing.ProductId)?.Name ?? "A product"}: {packed} packs are already on packing lists; the quotation cannot go below that.");
        }
        foreach (var line in lines)
        {
            var target = order.Products.FirstOrDefault(existing => existing.ProductId == line.ProductId && existing.ProductPackingId == line.PackingId);
            if (target is null) order.Products.Add(OrderLine(line, products[line.ProductId], quotation.CurrencyId));
            else (target.TotalOrderQuantity, target.Shippers, target.Loose) = (line.Total, line.Shippers, line.Loose);
        }
        foreach (var dropped in order.Products.Where(existing => !lines.Any(line => line.ProductId == existing.ProductId && line.PackingId == existing.ProductPackingId)).ToList())
            order.Products.Remove(dropped);
        foreach (var line in order.Products) line.Fulfilled = line.RemainingQuantity <= 0;
        order.Status = order.Products.All(line => line.Fulfilled) ? ProductionOrderStatus.FullPackingReady
            : order.Products.Any(line => line.Fulfilled || line.FulfilledQuantities.Count > 0) ? ProductionOrderStatus.PartialPackingReady : ProductionOrderStatus.Pending;
        order.PromisedDeliveryDate = quotation.RequiredDeliveryDate;
        (order.UpdatedAt, order.LastUpdatedById) = (Now, context.CurrentActorId);
        await SyncProductionOrders(quotation, order, products);
        return Result.Success();
    }

    /// <summary>
    /// Keeps one Customer Production Order per department for the quotation, holding exactly its products of that department.
    /// A department with no products left keeps its order empty rather than losing its number.
    /// </summary>
    private async Task SyncProductionOrders(CustomerQuotation quotation, ProductionOrder order, IReadOnlyDictionary<Guid, Product> products)
    {
        var cpos = await context.DepartmentProductionOrders.Include(item => item.Demands).Where(item => item.CustomerQuotationId == quotation.Id).ToListAsync();
        foreach (var cpo in cpos)
            foreach (var demand in cpo.Demands.Where(demand => !order.Products.Any(line => line.ProductId == demand.ProductId && line.ProductPackingId == demand.ProductPackingId
                         && products.GetValueOrDefault(line.ProductId)?.DepartmentId == cpo.DepartmentId)).ToList())
                context.DepartmentProductionOrderDemands.Remove(demand);
        var nextNumber = (int?)null;
        foreach (var group in order.Products.GroupBy(line => products[line.ProductId].DepartmentId!.Value))
        {
            var cpo = cpos.FirstOrDefault(item => item.DepartmentId == group.Key);
            if (cpo is null)
            {
                nextNumber ??= await LastNumber("CPO-", context.DepartmentProductionOrders.IgnoreQueryFilters().Select(item => item.Code));
                nextNumber++;
                cpo = new DepartmentProductionOrder
                {
                    Code = $"CPO-{nextNumber:000}", DepartmentId = group.Key, CustomerQuotationId = quotation.Id, GenerationId = quotation.Id,
                    GenerationCode = quotation.Code, CreatedById = context.CurrentActorId, CreatedAt = Now,
                };
                await context.DepartmentProductionOrders.AddAsync(cpo);
                cpos.Add(cpo);
            }
            foreach (var line in group.Where(line => !cpo.Demands.Any(demand => demand.ProductId == line.ProductId && demand.ProductPackingId == line.ProductPackingId)))
                cpo.Demands.Add(new DepartmentProductionOrderDemand { ProductionOrder = order, ProductId = line.ProductId, ProductPackingId = line.ProductPackingId });
        }
    }

    // ---------------------------------------------------------------- checks and helpers

    private sealed record Line(Guid ProductId, Guid PackingId, int Shippers, int Loose, int Total);

    private async Task<Result<List<Line>>> CheckRequest(SaveCrmQuotationRequest request, CustomerQuotation existing)
    {
        if (request is null) return Error.Validation("CustomerQuotation.Request", "Fill in the quotation.");
        if (!await context.Customers.AnyAsync(customer => customer.Id == request.CustomerId))
            return Error.Validation("CustomerQuotation.Customer", "Select the customer.");
        if (request.QuotationDate == default) return Error.Validation("CustomerQuotation.Date", "Enter the quotation date.");
        if (request.RequiredDeliveryDate == default) return Error.Validation("CustomerQuotation.Delivery", "Enter the required delivery date.");
        if (request.RequiredDeliveryDate.Date < request.QuotationDate.Date)
            return Error.Validation("CustomerQuotation.Delivery", "The required delivery date cannot be before the quotation date.");
        if (request.Notes?.Length > 2000) return Error.Validation("CustomerQuotation.Notes", "Keep the order notes within 2,000 characters.");
        if (request.Lines is not { Count: > 0 }) return Error.Validation("CustomerQuotation.Items", "Add at least one product line.");
        if (request.Lines.GroupBy(line => (line.ProductId, line.ProductPackingId)).Any(group => group.Count() > 1))
            return Error.Validation("CustomerQuotation.DuplicateItem", "Each product and packing style can appear once.");
        var packingIds = request.Lines.Select(line => line.ProductPackingId).ToList();
        using var allProducts = context.SeeProductsOfAllDepartments();
        var packings = await context.ProductPackings.AsNoTracking().Where(packing => packingIds.Contains(packing.Id)).ToDictionaryAsync(packing => packing.Id);
        var lines = new List<Line>();
        foreach (var line in request.Lines)
        {
            if (!packings.TryGetValue(line.ProductPackingId, out var packing) || packing.ProductId != line.ProductId)
                return Error.Validation("CustomerQuotation.Packing", "Select a packing style of the product.");
            if (line.Shippers < 0 || line.Loose < 0) return Error.Validation("CustomerQuotation.Item", "Shippers and loose packs cannot be negative.");
            if (line.Shippers > 0 && packing.PackPerShipper <= 0)
                return Error.Validation("CustomerQuotation.Item", $"The packing style {packing.Name} has no packs per shipper; enter loose packs.");
            var total = line.Shippers * Math.Max(0, packing.PackPerShipper) + line.Loose;
            if (total <= 0) return Error.Validation("CustomerQuotation.Item", "Each line needs shippers or loose packs.");
            lines.Add(new Line(line.ProductId, line.ProductPackingId, line.Shippers, line.Loose, total));
        }
        return lines;
    }

    private void Fill(CustomerQuotation quotation, SaveCrmQuotationRequest request, IReadOnlyList<Line> lines)
    {
        quotation.CustomerId = request.CustomerId;
        quotation.QuotationDate = DateTime.SpecifyKind(request.QuotationDate.Date, DateTimeKind.Utc);
        quotation.RequiredDeliveryDate = DateTime.SpecifyKind(request.RequiredDeliveryDate.Date, DateTimeKind.Utc);
        // The earlier "valid until" has no place in the document; it follows the delivery date.
        quotation.ValidUntil = quotation.RequiredDeliveryDate.Value.AddDays(1).AddTicks(-1);
        quotation.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
        foreach (var line in lines)
            quotation.Items.Add(new CustomerQuotationItem
            {
                ProductId = line.ProductId, ProductPackingId = line.PackingId, Quantity = line.Total, Shippers = line.Shippers, Loose = line.Loose,
                CreatedAt = Now, CreatedById = context.CurrentActorId,
            });
    }

    private void ReplaceItems(CustomerQuotation quotation, SaveCrmQuotationRequest request, IReadOnlyList<Line> lines)
    {
        context.RemoveRange(quotation.Items);
        quotation.Items.Clear();
        Fill(quotation, request, lines);
    }

    private static ProductionOrderProducts OrderLine(CustomerQuotationItem item, Product product, Guid currencyId) =>
        OrderLine(new Line(item.ProductId, item.ProductPackingId, item.Shippers ?? 0, item.Loose ?? item.Quantity, item.Quantity), product, currencyId);

    private static ProductionOrderProducts OrderLine(Line line, Product product, Guid currencyId) => new()
    {
        ProductId = line.ProductId, ProductPackingId = line.PackingId, TotalOrderQuantity = line.Total, Shippers = line.Shippers, Loose = line.Loose,
        VolumePerPiece = product.BaseQuantity > 0 ? product.BaseQuantity : 1m, PriceCurrencyId = currencyId,
    };

    /// <summary>The shippers and loose packs as entered; earlier quotations stored only the total.</summary>
    private static (int Shippers, int Loose) Entered(CustomerQuotationItem item, int perShipper) =>
        item.Shippers is { } shippers ? (shippers, item.Loose ?? 0)
        : perShipper > 0 ? (item.Quantity / perShipper, item.Quantity % perShipper) : (0, item.Quantity);

    private async Task<Dictionary<Guid, CrmQuotationRowDto>> Rows(IReadOnlyCollection<Guid> ids)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var rows = await context.CustomerQuotations.IgnoreQueryFilters().AsNoTracking().Where(item => ids.Contains(item.Id))
            .Select(item => new
            {
                item.Id, item.Code, item.CustomerId, CustomerName = item.Customer.Name, item.QuotationDate, item.RequiredDeliveryDate, item.CreatedAt,
                item.Status, item.OnHold, Products = item.Items.Count, Packs = item.Items.Sum(line => line.Quantity),
                HoldNote = item.Holds.OrderByDescending(hold => hold.At).Select(hold => hold.Note).FirstOrDefault(),
                OrderStatus = context.ProductionOrders.Where(order => order.SourceCustomerQuotationId == item.Id).Select(order => (ProductionOrderStatus?)order.Status).FirstOrDefault(),
            }).ToListAsync();
        return rows.ToDictionary(row => row.Id, row => new CrmQuotationRowDto
        {
            Id = row.Id, Code = row.Code, CustomerId = row.CustomerId, CustomerName = row.CustomerName, QuotationDate = row.QuotationDate ?? row.CreatedAt.Date,
            RequiredDeliveryDate = row.RequiredDeliveryDate, Products = row.Products, TotalPacks = row.Packs, HoldNote = row.HoldNote,
            Status = Status(row.Status, row.OnHold, row.OrderStatus),
        });
    }

    internal static CrmQuotationStatus Status(CustomerQuotationStatus status, bool onHold, ProductionOrderStatus? order) =>
        onHold ? CrmQuotationStatus.Hold
        : status != CustomerQuotationStatus.ConvertedToOrder ? CrmQuotationStatus.Draft
        : order switch
        {
            ProductionOrderStatus.FullPackingReady => CrmQuotationStatus.FullyFulfillment,
            ProductionOrderStatus.PartialPackingReady => CrmQuotationStatus.PartialFulfillment,
            _ => CrmQuotationStatus.Submitted,
        };

    /// <summary>Quotations of the CRM list: originals only, not the amendments of the earlier amendment flow.</summary>
    private IQueryable<CustomerQuotation> Quotations() => context.CustomerQuotations.Where(item => item.AmendsQuotationId == null);

    private Task<CustomerQuotation> Tracked(Guid id) => Quotations().AsSplitQuery().Include(item => item.Items).Include(item => item.Holds)
        .FirstOrDefaultAsync(item => item.Id == id);

    private Task<ProductionOrderStatus?> OrderStatus(Guid quotationId) => context.ProductionOrders
        .Where(order => order.SourceCustomerQuotationId == quotationId).Select(order => (ProductionOrderStatus?)order.Status).FirstOrDefaultAsync();

    private async Task<Dictionary<Guid, Product>> Products(IEnumerable<Guid> ids)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var wanted = ids.Distinct().ToList();
        return await context.Products.IgnoreQueryFilters().Where(product => wanted.Contains(product.Id)).ToDictionaryAsync(product => product.Id);
    }

    private async Task<Dictionary<Guid, string>> People(IEnumerable<Guid?> ids)
    {
        var wanted = ids.OfType<Guid>().Distinct().ToList();
        return await context.Users.AsNoTracking().IgnoreQueryFilters().Where(user => wanted.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => (user.FirstName + " " + user.LastName).Trim());
    }

    private static async Task<int> LastNumber(string prefix, IQueryable<string> codes)
    {
        var existing = await codes.Where(code => code != null && code.StartsWith(prefix)).ToListAsync();
        return existing.Select(code => int.TryParse(code[prefix.Length..], out var number) ? number : 0).DefaultIfEmpty(0).Max();
    }

    private static async Task<string> NextCode(string prefix, IQueryable<string> codes) => $"{prefix}{await LastNumber(prefix, codes) + 1:0000}";

    private static Error OnHold(CustomerQuotation quotation) =>
        Error.Conflict("CustomerQuotation.OnHold", $"Quotation {quotation.Code} is on hold. Release it first.");

    private static readonly Error NotFound = Error.NotFound("CustomerQuotation.NotFound", "Quotation not found.");
}
