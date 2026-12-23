using APP.Utils;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Shipments;
using DOMAIN.Entities.Warehouses;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Costing;

public sealed partial class LandedCostService
{
    /// <summary>The materials used in production in a month and what they cost, by product. See docs/product-costing-schedule.md.</summary>
    public async Task<Result<ProductCostingScheduleDto>> ProductSchedule(int year, int month)
    {
        if (year is < 2000 or > 2999 || month is < 1 or > 12) return Error.Validation("ProductCostingSchedule.Month", "Choose a month.");
        var from = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc);
        var until = from.AddMonths(1);
        var uses = await Used(from, until);
        uses.AddRange(await Returned(from, until));

        var ids = uses.Where(use => use.BatchId != null).Select(use => use.BatchId!.Value).Distinct().ToList();
        var batches = await db.MaterialBatches.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Where(batch => ids.Contains(batch.Id)).Select(batch => new BatchRow
        {
            Id = batch.Id, BatchNumber = batch.BatchNumber, MaterialId = batch.MaterialId, MaterialName = batch.Material.Name, MaterialCode = batch.Material.Code,
            DateReceived = batch.DateReceived, ChecklistId = batch.ChecklistId,
        }).ToListAsync();
        var costs = await Costed(batches);
        var rows = batches.ToDictionary(batch => batch.Id);
        var products = await Products(uses.Where(use => use.RunId != null).Select(use => use.RunId!.Value).Distinct().ToList());

        var schedule = new ProductCostingScheduleDto { Year = year, Month = month };
        foreach (var group in uses.GroupBy(use => use.RunId is { } run ? products.GetValueOrDefault(run)?.ProductId : null))
        {
            var runs = group.Where(use => use.RunId != null).Select(use => products.GetValueOrDefault(use.RunId!.Value)).Where(run => run != null).Distinct().ToList();
            var product = new ProductCostingProductDto
            {
                ProductId = group.Key, ProductName = runs.FirstOrDefault()?.Name, ProductCode = runs.FirstOrDefault()?.Code,
                BatchNumbers = runs.Select(run => run.BatchNumber).Where(number => !string.IsNullOrWhiteSpace(number)).Distinct().Order().ToList(),
                Lines = group.GroupBy(use => (use.BatchId, use.MaterialId, use.Unit)).SelectMany(line =>
                {
                    var row = line.Key.BatchId is { } batch ? rows.GetValueOrDefault(batch) : null;
                    var cost = row?.InvoiceId is { } invoice ? costs.GetValueOrDefault(invoice) : null;
                    // Each use takes the cost its batch had at that moment, because a later top-up is a cost of the month it was
                    // posted. A batch whose cost changed during the month has a line for each cost.
                    return line.Select(use => (Use: use, Price: row is null ? null : Cost(row, cost, use.At))).GroupBy(use => use.Price?.UnitCostUsd)
                        .Select(price => ProductLine(price.Select(use => use.Use).ToList(), row, price.First().Price));
                }).OrderBy(line => line.Kind).ThenBy(line => line.MaterialName).ThenBy(line => line.BatchNumber).ThenBy(line => line.UnitCostUsd).ToList(),
            };
            (product.RawUsd, product.PackagingUsd) = (Sum(product, MaterialKind.Raw), Sum(product, MaterialKind.Package));
            product.TotalUsd = product.RawUsd + product.PackagingUsd;
            schedule.Products.Add(product);
        }
        schedule.Products = schedule.Products.OrderBy(product => product.ProductId is null).ThenBy(product => product.ProductName).ToList();
        schedule.TopUps = await TopUpsOnUsed(from);
        (schedule.RawUsd, schedule.PackagingUsd) = (schedule.Products.Sum(product => product.RawUsd), schedule.Products.Sum(product => product.PackagingUsd));
        (schedule.TotalUsd, schedule.TopUpUsd) = (schedule.RawUsd + schedule.PackagingUsd, schedule.TopUps.Sum(topUp => topUp.UsedUsd));
        schedule.LinesToCost = schedule.Products.Sum(product => product.Lines.Count(line => line.NeedsCost));
        return schedule;
    }

    private static decimal Sum(ProductCostingProductDto product, MaterialKind kind) => product.Lines.Where(line => line.Kind == kind).Sum(line => line.TotalUsd ?? 0);

    /// <summary>One consumption, or a returned leftover as a quantity below zero, in the material batch's own unit.</summary>
    private sealed record Use(Guid? RunId, Guid? BatchId, Guid MaterialId, string MaterialName, string MaterialCode, MaterialKind Kind, bool Unlimited, decimal Quantity, string Unit, DateTime At);

    private sealed record Run(Guid ProductId, string Name, string Code, string BatchNumber);

    /// <summary>
    /// Materials consumed on a production floor. Old records did not keep the production batch, so the floor tells them from what
    /// R&amp;D trials and white placebo took straight from a store. A quantity below zero is a leftover the store shelved, which
    /// <see cref="Returned"/> already takes off from its return note.
    /// </summary>
    private async Task<List<Use>> Used(DateTime from, DateTime until) => (await db.MaterialBatchEvents.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
        .Where(item => item.DeletedAt == null && item.Type == EventType.Consumed && item.Quantity > 0 && (item.ConsumedAt ?? item.CreatedAt) >= from && (item.ConsumedAt ?? item.CreatedAt) < until
            && (item.ProductionScheduleProductId != null || item.ConsumptionWarehouse.Type == WarehouseType.Production))
        .Select(item => new
        {
            item.ProductionScheduleProductId, item.BatchId, item.Batch.MaterialId, item.Batch.Material.Name, item.Batch.Material.Code, item.Batch.Material.Kind,
            item.Batch.Material.IsUnlimited, item.Quantity, Unit = item.Batch.UoM.Symbol, At = item.ConsumedAt ?? item.CreatedAt,
        }).ToListAsync())
        .Select(item => new Use(item.ProductionScheduleProductId, item.BatchId, item.MaterialId, item.Name, item.Code, item.Kind, item.IsUnlimited, item.Quantity, item.Unit, item.At)).ToList();

    /// <summary>
    /// Leftovers production sent back after a batch. They were counted as used, and count again if another batch uses them, so they
    /// are taken off in the month production returned them. A full return is made before anything is used, so it is not one of these.
    /// </summary>
    private async Task<List<Use>> Returned(DateTime from, DateTime until) => (await db.MaterialReturnNotePartialReturns.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
        .Where(item => item.DeletedAt == null && item.MaterialReturnNote.DeletedAt == null && item.MaterialReturnNote.ReturnDate >= from && item.MaterialReturnNote.ReturnDate < until)
        .Select(item => new
        {
            item.MaterialReturnNote.ProductionScheduleProductId, item.MaterialBatchId, item.MaterialId, item.Material.Name, item.Material.Code, item.Material.Kind,
            item.Material.IsUnlimited, item.Quantity, Unit = item.UoM.Symbol, BatchUnit = item.MaterialBatch.UoM.Symbol, item.MaterialReturnNote.ReturnDate,
        }).ToListAsync())
        .Select(item =>
        {
            var unit = item.Unit ?? item.BatchUnit;
            var own = item.BatchUnit is null ? null : UomConverter.Convert(item.Quantity, unit, item.BatchUnit);
            return new Use(item.ProductionScheduleProductId, item.MaterialBatchId, item.MaterialId, item.Name, item.Code, item.Kind, item.IsUnlimited,
                -(own ?? item.Quantity), own is null ? unit : item.BatchUnit, item.ReturnDate);
        }).ToList();

    private async Task<Dictionary<Guid, Run>> Products(List<Guid> runs)
    {
        var numbers = (await db.BatchManufacturingRecords.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
            .Where(item => item.DeletedAt == null && runs.Contains(item.ProductionScheduleProductId)).Select(item => new { item.ProductionScheduleProductId, item.BatchNumber }).ToListAsync())
            .ToLookup(item => item.ProductionScheduleProductId, item => item.BatchNumber);
        return (await db.ProductionScheduleProducts.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Where(item => runs.Contains(item.Id))
            .Select(item => new { item.Id, item.ProductId, item.Product.Name, item.Product.Code, item.BatchNumber }).ToListAsync())
            .ToDictionary(item => item.Id, item => new Run(item.ProductId, item.Name, item.Code, string.IsNullOrWhiteSpace(item.BatchNumber) ? numbers[item.Id].FirstOrDefault() : item.BatchNumber));
    }

    private static ProductCostingLineDto ProductLine(List<Use> uses, BatchRow row, MaterialBatchCostDto price)
    {
        var material = uses[0];
        var line = new ProductCostingLineDto
        {
            MaterialBatchId = row?.Id, MaterialId = material.MaterialId, MaterialName = material.MaterialName, MaterialCode = material.MaterialCode, Kind = material.Kind,
            BatchNumber = row?.BatchNumber, Unit = material.Unit, UsedQuantity = uses.Where(use => use.Quantity > 0).Sum(use => use.Quantity),
            ReturnedQuantity = -uses.Where(use => use.Quantity < 0).Sum(use => use.Quantity), Quantity = uses.Sum(use => use.Quantity),
        };
        if (material.Unlimited) { line.NotCosted = "Supplied without limit, so it has no purchase cost."; return line; }
        if (price?.UnitCostUsd is null)
        {
            line.NotCosted = price?.NotCosted ?? "The material batch was not recorded.";
            line.NeedsCost = row?.InvoiceKind != ShipmentInvoiceKind.NoChargeShortageMakeUp;
            return line;
        }
        if (UomConverter.Convert(1, material.Unit, price.Unit) is not { } factor)
        {
            (line.NotCosted, line.NeedsCost) = ($"Used in {material.Unit} but costed per {price.Unit}.", true);
            return line;
        }
        (line.Unit, line.UsedQuantity, line.ReturnedQuantity, line.Quantity) = (price.Unit, line.UsedQuantity * factor, line.ReturnedQuantity * factor, line.Quantity * factor);
        (line.UnitCostUsd, line.TotalUsd) = (price.UnitCostUsd, line.Quantity * price.UnitCostUsd);
        return line;
    }

    /// <summary>The part of this month's top-ups for material used before they were posted.</summary>
    private async Task<List<ProductCostingTopUpDto>> TopUpsOnUsed(DateTime month) => await db.LandedCosts.IgnoreAutoIncludes().AsNoTracking().Where(cost => cost.CancelledAt == null)
        .SelectMany(cost => cost.TopUps).Where(topUp => topUp.Month == month).SelectMany(topUp => topUp.Batches).Where(batch => batch.UsedUsd != 0)
        .OrderBy(batch => batch.Line.MaterialName).ThenBy(batch => batch.BatchNumber)
        .Select(batch => new ProductCostingTopUpDto
        {
            LandedCostId = batch.TopUp.LandedCostId, InvoiceCode = batch.TopUp.LandedCost.InvoiceCode, MaterialName = batch.Line.MaterialName, MaterialCode = batch.Line.MaterialCode,
            Kind = db.Materials.IgnoreQueryFilters().Where(material => material.Id == batch.Line.MaterialId).Select(material => material.Kind).FirstOrDefault(),
            BatchNumber = batch.BatchNumber, UsedQuantity = batch.UsedQuantity, Unit = batch.Line.Unit, PerUnitUsd = batch.PerUnitUsd, UsedUsd = batch.UsedUsd,
        }).ToListAsync();
}
