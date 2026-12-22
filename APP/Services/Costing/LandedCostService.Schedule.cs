using APP.Utils;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Shipments;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Costing;

public sealed partial class LandedCostService
{
    /// <summary>The materials costed in a month, batch by batch, and the top-ups posted in it. See docs/material-cost-schedule.md.</summary>
    public async Task<Result<MaterialCostScheduleDto>> MaterialSchedule(int year, int month)
    {
        if (year is < 2000 or > 2999 || month is < 1 or > 12) return Error.Validation("MaterialCostSchedule.Month", "Choose a month.");
        var from = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc);
        var until = from.AddMonths(1);
        var costs = await db.LandedCosts.AsNoTracking().AsSplitQuery().IgnoreAutoIncludes().Include(item => item.Lines)
            .Include(item => item.TopUps.Where(topUp => topUp.Month == from)).ThenInclude(item => item.Batches)
            .Where(item => item.CancelledAt == null && (item.CreatedAt >= from && item.CreatedAt < until || item.TopUps.Any(topUp => topUp.Month == from)))
            .ToListAsync();
        var invoices = costs.Select(item => item.ShipmentInvoiceId).ToList();
        var suppliers = await db.ShipmentInvoices.IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => invoices.Contains(item.Id))
            .Select(item => new { item.Id, item.Supplier.Name }).ToDictionaryAsync(item => item.Id, item => item.Name);
        var materialIds = costs.SelectMany(item => item.Lines).Select(line => line.MaterialId).Distinct().ToList();
        var kinds = await db.Materials.IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => materialIds.Contains(item.Id))
            .Select(item => new { item.Id, item.Kind }).ToDictionaryAsync(item => item.Id, item => item.Kind);
        var batches = await ReceivedOn(invoices);

        var schedule = new MaterialCostScheduleDto { Year = year, Month = month, InvoicesToCost = await ToCostBy(until) };
        foreach (var cost in costs)
        {
            var supplier = suppliers.GetValueOrDefault(cost.ShipmentInvoiceId);
            if (cost.CreatedAt >= from && cost.CreatedAt < until)
                foreach (var group in cost.Lines.GroupBy(line => (line.MaterialId, line.ManufacturerId, line.Unit)))
                    schedule.Lines.AddRange(Rows(cost, supplier, kinds.GetValueOrDefault(group.Key.MaterialId), group.ToList(),
                        batches.Where(batch => batch.InvoiceId == cost.ShipmentInvoiceId && batch.MaterialId == group.Key.MaterialId
                            && (batch.ManufacturerId == null || batch.ManufacturerId == group.Key.ManufacturerId)).ToList()));
            var lines = cost.Lines.ToDictionary(line => line.Id);
            schedule.TopUps.AddRange(cost.TopUps.SelectMany(topUp => topUp.Batches.Where(batch => batch.OnHandUsd != 0 || batch.UsedUsd != 0).Select(batch => new MaterialCostScheduleTopUpDto
            {
                LandedCostId = cost.Id, InvoiceCode = cost.InvoiceCode, SupplierName = supplier, PostedAt = topUp.CreatedAt, MaterialName = lines[batch.LineId].MaterialName,
                MaterialCode = lines[batch.LineId].MaterialCode, Kind = kinds.GetValueOrDefault(lines[batch.LineId].MaterialId), BatchNumber = batch.BatchNumber, Unit = lines[batch.LineId].Unit,
                OnHandQuantity = batch.OnHandQuantity, UsedQuantity = batch.UsedQuantity, PerUnitUsd = batch.PerUnitUsd, OnHandUsd = batch.OnHandUsd, UsedUsd = batch.UsedUsd,
                TotalUsd = batch.OnHandUsd + batch.UsedUsd,
            })));
        }
        schedule.Lines = schedule.Lines.OrderBy(line => line.Kind).ThenBy(line => line.MaterialName).ThenBy(line => line.InvoiceCode).ThenBy(line => line.BatchNumber is null).ThenBy(line => line.BatchNumber).ToList();
        schedule.TopUps = schedule.TopUps.OrderBy(line => line.Kind).ThenBy(line => line.MaterialName).ThenBy(line => line.PostedAt).ThenBy(line => line.BatchNumber).ToList();
        (schedule.AmountUsd, schedule.AllocationUsd) = (schedule.Lines.Sum(line => line.AmountUsd), schedule.Lines.Sum(line => line.AllocationUsd));
        (schedule.TotalUsd, schedule.TopUpUsd) = (schedule.AmountUsd + schedule.AllocationUsd, schedule.TopUps.Sum(line => line.TotalUsd));
        return schedule;
    }

    /// <summary>
    /// Splits an invoice line over its batches by quantity. Whatever has no batch yet is its own row, so the rows always add up to
    /// the posted cost, whatever happens to the stock afterwards.
    /// </summary>
    private static IEnumerable<MaterialCostScheduleLineDto> Rows(LandedCost cost, string supplier, MaterialKind kind, List<LandedCostLine> lines, List<ReceivedBatch> received)
    {
        var (quantity, amount, allocation) = (lines.Sum(line => line.Quantity), lines.Sum(line => line.AmountUsd), lines.Sum(line => line.AllocationUsd));
        var parts = received.Select(batch => (batch.Number, Quantity: UomConverter.Convert(batch.Quantity, batch.Unit, lines[0].Unit) ?? -1)).ToList();
        // Batches counted in a unit the price cannot be converted to are named together on one row.
        if (parts.Any(part => part.Quantity < 0)) parts = [(string.Join(", ", parts.Select(part => part.Number).Order()), quantity)];
        parts = parts.Where(part => part.Quantity > 0).ToList();
        if (quantity - parts.Sum(part => part.Quantity) is > 0 and var rest) parts.Add((null, rest));
        var weights = parts.Select(part => part.Quantity).ToList();
        var amounts = LandedCostCalculator.Share(weights, amount);
        var allocations = LandedCostCalculator.Share(weights, allocation);
        return parts.Select((part, index) => new MaterialCostScheduleLineDto
        {
            LandedCostId = cost.Id, InvoiceCode = cost.InvoiceCode, SupplierName = supplier, Mode = cost.Mode, CostedAt = cost.CreatedAt, MaterialId = lines[0].MaterialId,
            MaterialName = lines[0].MaterialName, MaterialCode = lines[0].MaterialCode, Kind = kind, BatchNumber = part.Number, Quantity = part.Quantity, Unit = lines[0].Unit,
            RateUsd = amount / quantity, AmountUsd = amounts[index], AllocationUsd = allocations[index], AllocationPerUnitUsd = allocation / quantity,
            UnitCostUsd = (amount + allocation) / quantity, TotalUsd = amounts[index] + allocations[index],
        });
    }

    private sealed record ReceivedBatch(Guid InvoiceId, Guid MaterialId, Guid? ManufacturerId, string Number, decimal Quantity, string Unit);

    private async Task<List<ReceivedBatch>> ReceivedOn(List<Guid> invoices)
    {
        var checklists = await Checklists().Where(item => item.ShipmentInvoiceId != null && invoices.Contains(item.ShipmentInvoiceId.Value))
            .Select(item => new { item.Id, item.ManufacturerId, InvoiceId = item.ShipmentInvoiceId.Value }).ToDictionaryAsync(item => item.Id);
        var ids = checklists.Keys.ToList();
        var batches = await db.MaterialBatches.AsNoTracking().IgnoreAutoIncludes().Where(batch => batch.ChecklistId != null && ids.Contains(batch.ChecklistId.Value))
            .Select(batch => new { batch.MaterialId, batch.ChecklistId, batch.BatchNumber, batch.TotalQuantity, Unit = batch.UoM.Symbol }).ToListAsync();
        return batches.Select(batch => new ReceivedBatch(checklists[batch.ChecklistId!.Value].InvoiceId, batch.MaterialId, checklists[batch.ChecklistId.Value].ManufacturerId,
            batch.BatchNumber, batch.TotalQuantity, batch.Unit)).ToList();
    }

    private Task<int> ToCostBy(DateTime until) => Ready().CountAsync(item =>
        db.ShipmentDocuments.Any(document => document.ShipmentInvoiceId == item.Id && (document.Type == DocType.Shipment ? document.ClearedAt < until
            : document.ArrivedAt < until && !db.ShipmentDocuments.Any(other => other.ShipmentInvoiceId == item.Id && other.Type == DocType.Shipment))));
}
