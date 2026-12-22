using APP.Repository;
using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.ProductionOrders;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.CommercialTransactions;

/// <summary>
/// Costing's Pending Packing Lists and Commercial Transactions. A packing list is pending once it is submitted to Costing and approved,
/// not cancelled or awaiting revision, not dispatched, has no proforma of its own and is in no live transaction.
/// Consolidation prices each line at the consolidation date: the customer's agreement first, otherwise the
/// Price List Master in force; a line with no price, or with two matching agreements, blocks consolidation.
/// </summary>
public sealed partial class CommercialTransactionService(ApplicationDbContext context, TimeProvider clock = null,
    APP.Services.Email.IEmailService email = null, APP.Services.Pdf.IPdfService pdf = null, Microsoft.Extensions.Logging.ILogger<CommercialTransactionService> log = null,
    APP.Services.Storage.IBlobStorageService files = null)
{
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;
    private static Error Missing => Error.NotFound("CommercialTransaction.NotFound", "Commercial transaction not found.");

    private IQueryable<AllocateProductionOrder> Pending => context.AllocateProductionOrders.IgnoreAutoIncludes().AsNoTracking()
        .Where(list => list.DeletedAt == null && list.SubmittedAt != null && list.Approved && list.CancelledAt == null && list.RevisionRequiredAt == null
            && list.DispatchedAt == null && list.Products.Any()
            && !context.ProformaInvoices.Any(proforma => proforma.DeletedAt == null && proforma.AllocateProductionOrderId == list.Id)
            && !context.CommercialTransactionPackingLists.Any(item => item.ReleasedAt == null && item.AllocateProductionOrderId == list.Id));

    /// <summary>How many packing lists wait for Costing, for the finished goods dashboard.</summary>
    internal Task<int> PendingPackingListCount(CancellationToken cancellationToken) => Pending.CountAsync(cancellationToken);

    /// <summary>Customers with packing lists waiting for Costing, for the customer filter.</summary>
    public async Task<List<PendingCustomerDto>> PendingCustomers()
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        return await Pending.GroupBy(list => new { list.ProductionOrder.CustomerId, list.ProductionOrder.Customer.Name })
            .Select(group => new PendingCustomerDto { CustomerId = group.Key.CustomerId, CustomerName = group.Key.Name, PackingLists = group.Count() })
            .OrderBy(item => item.CustomerName).ToListAsync();
    }

    public async Task<Paginateable<IEnumerable<PendingPackingListDto>>> PendingPackingLists(Guid? customerId, Guid? departmentId,
        int page, int pageSize, string search)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var query = Pending;
        if (customerId.HasValue) query = query.Where(list => list.ProductionOrder.CustomerId == customerId);
        if (departmentId.HasValue) query = query.Where(list => list.Products.Any(line => line.Product.DepartmentId == departmentId));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(list => (list.Code != null && list.Code.ToLower().Contains(term)) || list.ProductionOrder.Code.ToLower().Contains(term)
                || list.ProductionOrder.Customer.Name.ToLower().Contains(term));
        }
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100);
        var total = await query.CountAsync();
        var ids = await query.OrderBy(list => list.CreatedAt).ThenBy(list => list.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(list => list.Id).ToListAsync();
        var lists = await Load(ids);
        var priced = await Price(lists, Now);
        var rows = ids.Select(id => lists.Single(list => list.Id == id)).Select(list => PendingRow(list, priced)).ToList();
        return new Paginateable<IEnumerable<PendingPackingListDto>>
        {
            Data = rows, PageIndex = page, PageCount = (int)Math.Ceiling(total / (double)pageSize), TotalRecordCount = total,
            NumberOfPagesToShow = pageSize, StartPageIndex = 1, StopPageIndex = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize)),
        };
    }

    /// <summary>The priced summary of the chosen packing lists ("Cost list"), without saving anything.</summary>
    public async Task<Result<CommercialTransactionPreviewDto>> Preview(IReadOnlyCollection<Guid> packingListIds)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var chosen = await Chosen(packingListIds);
        if (chosen.IsFailure) return chosen.Error;
        var lists = chosen.Value;
        var priced = await Price(lists, Now);
        var lines = lists.SelectMany(list => priced[list.Id]).ToList();
        var problems = lines.Where(line => line.Problem != null)
            .Select(line => $"{line.PackingListReference}: {line.ProductName} ({line.PackingStyle}) — {line.Problem}").ToList();
        var customer = lists[0].ProductionOrder;
        return new CommercialTransactionPreviewDto
        {
            CustomerId = customer.CustomerId, CustomerName = customer.Customer?.Name, PricedAt = Now, Lines = lines,
            TotalPacks = lines.Sum(line => line.Packs), Totals = Totals(lines), CanConsolidate = problems.Count == 0, Problems = problems,
        };
    }

    private async Task<Result<List<AllocateProductionOrder>>> Chosen(IReadOnlyCollection<Guid> packingListIds)
    {
        var ids = (packingListIds ?? []).Distinct().ToList();
        if (ids.Count == 0 || ids.Count > 100)
            return Error.Validation("CommercialTransaction.PackingLists", "Choose between one and 100 pending packing lists.");
        var pending = await Pending.Where(list => ids.Contains(list.Id)).Select(list => list.Id).ToListAsync();
        if (pending.Count != ids.Count)
            return Error.Validation("CommercialTransaction.NotPending",
                "One or more packing lists are no longer waiting for Costing. Refresh the list and choose again.");
        var lists = await Load(ids);
        if (lists.Select(list => list.ProductionOrder.CustomerId).Distinct().Count() != 1)
            return Error.Validation("CommercialTransaction.Customer", "A commercial transaction is for one customer. Choose packing lists of one customer.");
        if (lists.SelectMany(list => list.Products).Select(line => line.Product?.DepartmentId).Distinct().Count() > 1)
            return Error.Validation("CommercialTransaction.OneDepartment",
                $"Each department has its own PFI and invoice. Consolidate these separately: {string.Join(", ", lists.SelectMany(Departments).Distinct().OrderBy(name => name))}.");
        return lists;
    }

    private Task<List<AllocateProductionOrder>> Load(IReadOnlyCollection<Guid> ids) =>
        context.AllocateProductionOrders.IgnoreAutoIncludes().IgnoreQueryFilters().AsNoTracking().AsSplitQuery()
            .Where(list => ids.Contains(list.Id))
            .Include(list => list.ProductionOrder).ThenInclude(order => order.Customer)
            .Include(list => list.ProductionOrder).ThenInclude(order => order.Products)
            .Include(list => list.Products).ThenInclude(line => line.Product).ThenInclude(product => product.Department)
            .Include(list => list.Products).ThenInclude(line => line.ProductPacking)
            .Include(list => list.Products).ThenInclude(line => line.FulfilledQuantities)
                .ThenInclude(quantity => quantity.FinishedGoodsTransferNote).ThenInclude(note => note.BatchManufacturingRecord)
            .ToListAsync();

    internal static string Reference(AllocateProductionOrder list) =>
        !string.IsNullOrEmpty(list.Code) ? list.Code
            : list.RevisionNumber > 0 ? $"{list.ProductionOrder?.Code} rev. {list.RevisionNumber}" : list.ProductionOrder?.Code;

    private static PendingPackingListDto PendingRow(AllocateProductionOrder list, IReadOnlyDictionary<Guid, List<CommercialLineDto>> priced) => new()
    {
        Id = list.Id, Reference = Reference(list), CustomerId = list.ProductionOrder.CustomerId, CustomerName = list.ProductionOrder.Customer?.Name,
        OrderCode = list.ProductionOrder.Code, CreatedAt = list.CreatedAt, Lines = priced[list.Id],
        Departments = Departments(list), TotalPacks = priced[list.Id].Sum(line => line.Packs),
    };

    internal static List<string> Departments(AllocateProductionOrder list) =>
        list.Products.Select(line => line.Product?.Department?.Name).Where(name => !string.IsNullOrEmpty(name)).Distinct().OrderBy(name => name).ToList();

    internal static List<CommercialCurrencyTotalDto> Totals(IEnumerable<CommercialLineDto> lines) =>
        lines.Where(line => line.Amount.HasValue && line.CurrencyId.HasValue)
            .GroupBy(line => new { CurrencyId = line.CurrencyId.Value, line.CurrencySymbol, line.CurrencyName })
            .Select(group => new CommercialCurrencyTotalDto
            {
                CurrencyId = group.Key.CurrencyId, CurrencySymbol = group.Key.CurrencySymbol, CurrencyName = group.Key.CurrencyName,
                Amount = group.Sum(line => line.Amount.Value),
            })
            .OrderBy(total => total.CurrencyName).ToList();
}
