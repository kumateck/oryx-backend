using APP.Repository;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.ProductionOrders;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.CommercialTransactions;

public sealed partial class CommercialTransactionService
{
    /// <summary>A priced line and what saving it needs, kept apart from the display row.</summary>
    private sealed record PricedLine(CommercialLineDto Row, Guid? AgreementId, Guid? RevisionId);

    private async Task<Dictionary<Guid, List<CommercialLineDto>>> Price(IReadOnlyCollection<AllocateProductionOrder> lists, DateTime asOf) =>
        (await PriceLines(lists, asOf)).ToDictionary(item => item.Key, item => item.Value.Select(line => line.Row).ToList());

    private async Task<Dictionary<Guid, List<PricedLine>>> PriceLines(IReadOnlyCollection<AllocateProductionOrder> lists, DateTime asOf)
    {
        var baseCurrencyId = await CustomerPricingResolver.BaseCurrencyIdAsync(context);
        var currencies = await CustomerPricingResolver.CurrencyLabelsAsync(context);
        var revisions = new Dictionary<Guid, string>();
        var result = new Dictionary<Guid, List<PricedLine>>();
        foreach (var list in lists)
        {
            var rows = new List<PricedLine>();
            foreach (var line in list.Products.OrderBy(line => line.Product?.Name).ThenBy(line => line.ProductPacking?.Name))
            {
                var row = new CommercialLineDto
                {
                    PackingListId = list.Id, PackingListReference = Reference(list), ProductId = line.ProductId,
                    ProductCode = line.Product?.Code, ProductName = line.Product?.Name, ProductPackingId = line.ProductPackingId ?? Guid.Empty,
                    PackingStyle = line.ProductPacking?.Name, PacksPerShipper = PerShipper(line.ProductPacking), DepartmentName = line.Product?.Department?.Name,
                    Packs = line.FulfilledQuantities.Sum(quantity => quantity.Quantity),
                    Batches = line.FulfilledQuantities.GroupBy(quantity => quantity.FinishedGoodsTransferNote?.BatchManufacturingRecord?.BatchNumber)
                        .Select(group => new CommercialBatchDto
                        {
                            BatchNumber = group.Key, Packs = group.Sum(quantity => quantity.Quantity),
                            ManufacturingDate = group.First().FinishedGoodsTransferNote?.BatchManufacturingRecord?.ManufacturingDate,
                            ExpiryDate = group.First().FinishedGoodsTransferNote?.BatchManufacturingRecord?.ExpiryDate,
                        }).OrderBy(batch => batch.ExpiryDate).ThenBy(batch => batch.BatchNumber).ToList(),
                };
                Guid? agreementId = null, revisionId = null;
                var discount = list.ProductionOrder.Products
                    .FirstOrDefault(item => item.ProductId == line.ProductId && item.ProductPackingId == line.ProductPackingId)?.DiscountPercent ?? 0;
                if (!line.ProductPackingId.HasValue || line.Product is null || line.Product.DeletedAt.HasValue)
                    row.Problem = "The product or its packing style is no longer available.";
                else if (row.Packs <= 0)
                    row.Problem = "No packs are allocated for this product.";
                else if (discount is < 0 or > 100)
                    row.Problem = "The customer order has an invalid discount for this product.";
                else
                {
                    var resolution = await CustomerPricingResolver.ResolveAsync(context, list.ProductionOrder.CustomerId, line.ProductId,
                        line.ProductPackingId, line.Product.Price, CustomerPricingResolver.ListPriceCurrency(line.Product, baseCurrencyId), asOf);
                    if (resolution.Ambiguous) row.Problem = "Two customer pricing agreements match this packing style. Correct the agreements.";
                    else if (resolution.UnitPrice <= 0) row.Problem = "No price for this packing style on the Price List Master or a customer agreement.";
                    else if (!resolution.CurrencyId.HasValue || !currencies.ContainsKey(resolution.CurrencyId.Value))
                        row.Problem = "The price has no currency. Correct the price list or agreement.";
                    else
                    {
                        var currency = currencies[resolution.CurrencyId.Value];
                        row.UnitPrice = resolution.UnitPrice; row.DiscountPercent = discount;
                        row.Amount = row.Packs * resolution.UnitPrice * (1 - discount / 100m);
                        row.CurrencyId = currency.Id; row.CurrencySymbol = currency.Symbol; row.CurrencyName = currency.Name;
                        row.PriceSource = resolution.FromAgreement ? CommercialPriceSource.Agreement
                            : resolution.PriceListRevisionId.HasValue ? CommercialPriceSource.PriceList : CommercialPriceSource.ProductPrice;
                        agreementId = resolution.AgreementId; revisionId = resolution.PriceListRevisionId;
                        row.PriceSourceReference = await SourceReference(row.PriceSource.Value, revisionId, revisions);
                    }
                }
                rows.Add(new PricedLine(row, agreementId, revisionId));
            }
            result[list.Id] = rows;
        }
        return result;
    }

    private async Task<string> SourceReference(CommercialPriceSource source, Guid? revisionId, Dictionary<Guid, string> cache)
    {
        if (source == CommercialPriceSource.Agreement) return "Customer agreement";
        if (source == CommercialPriceSource.ProductPrice || !revisionId.HasValue) return "Product price";
        if (!cache.TryGetValue(revisionId.Value, out var label))
        {
            var revision = await context.CostingPriceLists.IgnoreQueryFilters().AsNoTracking().Where(list => list.Id == revisionId)
                .Select(list => new { list.DocumentNumber, list.RevisionNumber }).FirstOrDefaultAsync();
            label = revision is null ? "Price List Master" : $"{revision.DocumentNumber} rev. {revision.RevisionNumber}";
            cache[revisionId.Value] = label;
        }
        return label;
    }
}
