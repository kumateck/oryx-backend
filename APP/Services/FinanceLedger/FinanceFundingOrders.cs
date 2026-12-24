using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>Reads purchase orders and shipments for the credits that pay them. It never changes them.</summary>
internal static class FinanceFundingOrders
{
    internal sealed record Order(Guid Id, string Code, Guid SupplierId, string Supplier, decimal? Total, Guid? CurrencyId, string Currency, decimal Quantity, DateOnly? DeliverBy, bool Cancelled);

    private static DateOnly? Date(DateTime? value) => value is { } known ? DateOnly.FromDateTime(known) : null;

    /// <summary>The orders as they are now. The total is empty when the lines are in different currencies or units ORYX cannot convert.</summary>
    public static async Task<List<Order>> Read(ApplicationDbContext db, IReadOnlyCollection<Guid> ids) =>
        (await db.PurchaseOrders.AsNoTracking().IgnoreAutoIncludes().Where(item => ids.Contains(item.Id)).Select(item => new
        {
            item.Id, item.Code, item.SupplierId, Supplier = item.Supplier.Name, item.SeaFreight, item.Insurance, item.ExpectedDeliveryDate, item.Status,
            Lines = item.Items.Select(line => new { line.Quantity, line.Price, line.PriceUoM, Unit = line.UoM.Symbol, line.CurrencyId, Currency = line.Currency.Symbol }).ToList(),
        }).ToListAsync()).Select(item =>
        {
            var one = item.Lines.Select(line => line.CurrencyId).Distinct().Count() == 1;
            var values = item.Lines.Select(line => UomConverter.LineValue(line.Price, line.Quantity, line.Unit, string.IsNullOrWhiteSpace(line.PriceUoM) ? line.Unit : line.PriceUoM)).ToList();
            return new Order(item.Id, item.Code, item.SupplierId, item.Supplier, one && values.All(value => value is not null) ? FinanceLoanMath.Cents(values.Sum(value => value!.Value) + item.SeaFreight + item.Insurance) : null,
                one ? item.Lines[0].CurrencyId : null, one ? item.Lines[0].Currency : null, item.Lines.Sum(line => line.Quantity), Date(item.ExpectedDeliveryDate), item.Status == DOMAIN.Entities.PurchaseOrders.PurchaseOrderStatus.Cancelled);
        }).ToList();

    public static FinanceFundingOrder Snapshot(Guid funding, Order order) => Take(new() { Id = Guid.NewGuid(), FundingId = funding, PurchaseOrderId = order.Id }, order);

    public static FinanceFundingOrder Take(FinanceFundingOrder saved, Order order)
    {
        (saved.Code, saved.Total, saved.CurrencyId, saved.Quantity, saved.DeliverBy, saved.TakenAt) = (order.Code, order.Total ?? 0, order.CurrencyId, order.Quantity, order.DeliverBy, DateTime.UtcNow);
        return saved;
    }

    /// <summary>What is different on the order now. An amendment is needed for any of it, and the old terms stay until the bank confirms.</summary>
    public static List<string> Changes(FinanceFundingOrder then, Order now)
    {
        if (now is null) return ["The order no longer exists."];
        var changes = new List<string>();
        if (now.Cancelled) changes.Add("The order was cancelled.");
        if ((now.Total ?? 0) != then.Total) changes.Add($"The total was {then.Total:#,##0.00} and is now {now.Total ?? 0:#,##0.00}.");
        if (now.CurrencyId != then.CurrencyId) changes.Add("The currency changed.");
        if (now.Quantity != then.Quantity) changes.Add($"The quantity was {then.Quantity:#,##0.####} and is now {now.Quantity:#,##0.####}.");
        if (now.DeliverBy != then.DeliverBy) changes.Add($"Delivery was expected {(then.DeliverBy is { } old ? $"on {old:d MMMM yyyy}" : "on no given day")} and is now {(now.DeliverBy is { } day ? $"on {day:d MMMM yyyy}" : "on no given day")}.");
        return changes;
    }

    public static async Task<Dictionary<Guid, FinanceShipmentLinkDto>> Shipments(ApplicationDbContext db, IReadOnlyCollection<Guid> ids) =>
        (await db.ShipmentDocuments.AsNoTracking().IgnoreAutoIncludes().Where(item => ids.Contains(item.Id))
            .Select(item => new { item.Id, item.Code, Invoice = item.ShipmentInvoice.Code, item.AtPortAt, item.ClearedAt, item.ArrivedAt }).ToListAsync())
        .ToDictionary(item => item.Id, item => new FinanceShipmentLinkDto { Id = item.Id, Code = item.Code, Invoice = item.Invoice, AtPortOn = Date(item.AtPortAt), ClearedOn = Date(item.ClearedAt), ArrivedOn = Date(item.ArrivedAt) });

    /// <summary>Orders to choose from, newest first.</summary>
    public static async Task<List<FinanceFundingSourceDto>> OrderOptions(ApplicationDbContext db, string search)
    {
        var term = search?.Trim().ToLower();
        var ids = await db.PurchaseOrders.AsNoTracking().IgnoreAutoIncludes().Where(item => item.Status != DOMAIN.Entities.PurchaseOrders.PurchaseOrderStatus.Cancelled
                && (string.IsNullOrEmpty(term) || item.Code.ToLower().Contains(term) || item.Supplier.Name.ToLower().Contains(term)))
            .OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Select(item => item.Id).Take(50).ToListAsync();
        var rows = (await Read(db, ids)).ToDictionary(item => item.Id);
        return ids.Where(rows.ContainsKey).Select(id => rows[id]).Select(item => new FinanceFundingSourceDto { Id = item.Id, Code = item.Code, Supplier = item.Supplier, Total = item.Total, CurrencyId = item.CurrencyId, Currency = item.Currency }).ToList();
    }

    /// <summary>Shipments of the credit's orders first, or the ones that match the search.</summary>
    public static async Task<List<FinanceFundingSourceDto>> ShipmentOptions(ApplicationDbContext db, Guid fundingId, string search)
    {
        var term = search?.Trim().ToLower();
        var orders = db.FinanceFundingOrders.Where(item => item.FundingId == fundingId).Select(item => item.PurchaseOrderId);
        return await db.ShipmentDocuments.AsNoTracking().IgnoreAutoIncludes().Where(item => item.ShipmentInvoice != null
                && (string.IsNullOrEmpty(term) ? item.ShipmentInvoice.Items.Any(line => orders.Contains(line.PurchaseOrderId)) : item.Code.ToLower().Contains(term) || item.ShipmentInvoice.Code.ToLower().Contains(term)))
            .OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Take(50)
            .Select(item => new FinanceFundingSourceDto { Id = item.Id, Code = item.Code, Supplier = item.ShipmentInvoice.Supplier.Name, Total = item.ShipmentInvoice.TotalCost, CurrencyId = item.ShipmentInvoice.CurrencyId, Currency = item.ShipmentInvoice.Currency.Symbol }).ToListAsync();
    }
}
