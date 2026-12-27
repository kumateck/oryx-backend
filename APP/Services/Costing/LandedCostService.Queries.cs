using APP.Utils;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.PurchaseOrders;
using DOMAIN.Entities.Shipments;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Costing;

public sealed partial class LandedCostService
{
    /// <summary>Supplier invoices ready to be costed and not costed yet, latest first.</summary>
    public async Task<Paginateable<IEnumerable<LandedCostPendingDto>>> Pending(int page, int pageSize, string search)
    {
        var term = search?.Trim().ToLower();
        var query = Ready()
            .Where(item => string.IsNullOrEmpty(term) || item.Code.ToLower().Contains(term) || item.Supplier.Name.ToLower().Contains(term))
            .Select(item => new LandedCostPendingDto
            {
                ShipmentInvoiceId = item.Id, InvoiceCode = item.Code, SupplierName = item.Supplier.Name, Materials = item.Items.Count,
                Currency = item.Currency.Symbol ?? item.Currency.Name,
                Local = !db.ShipmentDocuments.Any(document => document.ShipmentInvoiceId == item.Id && document.Type == DocType.Shipment),
                ClearedAt = db.ShipmentDocuments.Where(document => document.ShipmentInvoiceId == item.Id)
                    .Min(document => document.Type == DocType.Shipment ? document.ClearedAt : db.ShipmentDocuments.Any(other => other.ShipmentInvoiceId == item.Id && other.Type == DocType.Shipment) ? null : document.ArrivedAt)!.Value,
            }).OrderByDescending(item => item.ClearedAt).ThenBy(item => item.ShipmentInvoiceId);
        var result = await PaginationHelper.GetPaginatedResultAsync(query, Page(page), Size(pageSize), item => item);
        var rows = result.Data.ToList();
        await SuggestFreight(rows.Where(row => !row.Local).ToList());
        result.Data = rows;
        return result;
    }

    /// <summary>
    /// Imports need a clearing date and an approved billing sheet. Local goods come on a waybill and need only to have arrived.
    /// </summary>
    private IQueryable<ShipmentInvoice> Ready() => db.ShipmentInvoices.AsNoTracking().IgnoreAutoIncludes().Where(item => item.Kind == ShipmentInvoiceKind.Standard
        && !db.LandedCosts.Any(cost => cost.ShipmentInvoiceId == item.Id && cost.CancelledAt == null)
        && (db.ShipmentDocuments.Any(document => document.ShipmentInvoiceId == item.Id && document.Type == DocType.Shipment && document.ClearedAt != null)
                && db.BillingSheets.Any(sheet => sheet.InvoiceId == item.Id && sheet.Approved)
            || db.ShipmentDocuments.Any(document => document.ShipmentInvoiceId == item.Id && document.Type == DocType.Waybill && document.ArrivedAt != null)
                && !db.ShipmentDocuments.Any(document => document.ShipmentInvoiceId == item.Id && document.Type == DocType.Shipment)));

    /// <summary>A purchase order's freight and insurance cover the whole order, so an invoice for part of it is offered that part by value.</summary>
    private async Task SuggestFreight(List<LandedCostPendingDto> rows)
    {
        var ids = rows.Select(row => row.ShipmentInvoiceId).ToList();
        var lines = await db.ShipmentInvoiceItems.AsNoTracking().IgnoreAutoIncludes().Where(item => ids.Contains(item.ShipmentInvoiceId))
            .Select(item => new { item.ShipmentInvoiceId, item.PurchaseOrderId, item.ReceivedQuantity, item.Price, item.PriceUoM, Unit = item.UoM.Symbol }).ToListAsync();
        var orderIds = lines.Select(line => line.PurchaseOrderId).Distinct().ToList();
        var orders = await db.PurchaseOrders.AsNoTracking().IgnoreAutoIncludes().Where(order => orderIds.Contains(order.Id))
            .Select(order => new { order.Id, order.SeaFreight, order.Insurance, Items = order.Items.Select(item => new { item.Quantity, item.Price, item.PriceUoM, Unit = item.UoM.Symbol }).ToList() })
            .ToDictionaryAsync(order => order.Id);
        foreach (var row in rows)
            foreach (var part in lines.Where(line => line.ShipmentInvoiceId == row.ShipmentInvoiceId).GroupBy(line => line.PurchaseOrderId))
            {
                if (!orders.TryGetValue(part.Key, out var order)) continue;
                var total = order.Items.Sum(item => Value(item.Price, item.Quantity, item.Unit, item.PriceUoM));
                if (total <= 0) continue;
                var share = Math.Min(1, part.Sum(line => Value(line.Price, line.ReceivedQuantity, line.Unit, line.PriceUoM)) / total);
                row.SuggestedFreight += Math.Round(order.SeaFreight * share, 2);
                row.SuggestedInsurance += Math.Round(order.Insurance * share, 2);
            }
    }

    private static decimal Value(decimal price, decimal quantity, string unit, string priceUnit) =>
        UomConverter.LineValue(price, quantity, unit, string.IsNullOrWhiteSpace(priceUnit) ? unit : priceUnit) ?? 0;

    public Task<Paginateable<IEnumerable<LandedCostSummaryDto>>> List(int page, int pageSize, string search)
    {
        var term = search?.Trim().ToLower();
        var query = db.LandedCosts.AsNoTracking().Where(item => item.CancelledAt == null)
            .Where(item => string.IsNullOrEmpty(term) || item.InvoiceCode.ToLower().Contains(term) || item.ShipmentInvoice.Supplier.Name.ToLower().Contains(term)
                || item.Lines.Any(line => line.MaterialName.ToLower().Contains(term) || line.MaterialCode.ToLower().Contains(term)))
            .Select(item => new LandedCostSummaryDto
            {
                Id = item.Id, InvoiceCode = item.InvoiceCode, SupplierName = item.ShipmentInvoice.Supplier.Name, Mode = item.Mode, ClearedAt = item.ClearedAt,
                CostedAt = item.CreatedAt, FobUsd = item.FobUsd, OtherChargesUsd = item.OtherChargesUsd,
                PendingCharges = item.Mode == ConsignmentMode.Local ? 0 : db.BillingSheetCharges.Count(charge => charge.BillingSheet.InvoiceId == item.ShipmentInvoiceId && charge.BillingSheet.DeletedAt == null
                    && !item.Charges.Any(posted => posted.BillingSheetChargeId == charge.Id)),
            }).OrderByDescending(item => item.CostedAt).ThenBy(item => item.Id);
        return PaginationHelper.GetPaginatedResultAsync(query, Page(page), Size(pageSize), item => item);
    }

    public async Task<Result<LandedCostDetailDto>> Get(Guid id)
    {
        var cost = await db.LandedCosts.AsNoTracking().AsSplitQuery().IgnoreAutoIncludes().Include(item => item.Lines).Include(item => item.Charges)
            .Include(item => item.TopUps).ThenInclude(item => item.Batches).FirstOrDefaultAsync(item => item.Id == id);
        if (cost is null) return Error.NotFound("LandedCost.NotFound", "The landed cost was not found.");
        var names = await db.Currencies.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(item => item.Id, item => item.Symbol ?? item.Name);
        var supplier = await db.ShipmentInvoices.IgnoreAutoIncludes().Where(item => item.Id == cost.ShipmentInvoiceId).Select(item => item.Supplier.Name).FirstOrDefaultAsync();
        var by = await db.Users.IgnoreQueryFilters().Where(item => item.Id == cost.CreatedById).Select(item => item.FirstName + " " + item.LastName).FirstOrDefaultAsync();
        var posted = cost.Charges.Where(item => item.BillingSheetChargeId != null).Select(item => item.BillingSheetChargeId!.Value).ToList();
        var pending = cost.CancelledAt is not null || cost.Mode == ConsignmentMode.Local ? 0 : await db.BillingSheetCharges.CountAsync(charge => charge.BillingSheet.InvoiceId == cost.ShipmentInvoiceId
            && charge.BillingSheet.DeletedAt == null && !posted.Contains(charge.Id));
        return Detail(cost, names, supplier, by, pending);
    }

    private static LandedCostDetailDto Detail(LandedCost cost, Dictionary<Guid, string> names, string supplier, string by, int pending)
    {
        var lines = cost.Lines.ToDictionary(line => line.Id);
        return new LandedCostDetailDto
        {
            Id = cost.Id, ShipmentInvoiceId = cost.ShipmentInvoiceId, InvoiceCode = cost.InvoiceCode, SupplierName = supplier, Mode = cost.Mode, Containers = cost.Containers,
            ClearedAt = cost.ClearedAt, CostedAt = cost.CreatedAt, CostedBy = by, DollarRate = cost.DollarRate, InvoiceCurrency = names.GetValueOrDefault(cost.InvoiceCurrencyId),
            InvoiceRate = cost.InvoiceRate, Freight = cost.Freight, Insurance = cost.Insurance, FobUsd = cost.FobUsd, FreightInsuranceUsd = cost.FreightInsuranceUsd,
            BillingUsd = cost.BillingUsd, FreeZonesUsd = cost.FreeZonesUsd, OtherChargesUsd = cost.OtherChargesUsd, Version = cost.Version, PendingCharges = pending,
            CancelledAt = cost.CancelledAt, CancelReason = cost.CancelReason,
            Lines = cost.Lines.OrderBy(line => line.MaterialName).Select(line => new LandedCostLineDto
            {
                Id = line.Id, MaterialId = line.MaterialId, MaterialName = line.MaterialName, MaterialCode = line.MaterialCode, Quantity = line.Quantity, Unit = line.Unit,
                RateUsd = line.RateUsd, AmountUsd = line.AmountUsd, AllocationUsd = line.AllocationUsd, AllocationPerUnitUsd = line.UnitCostUsd - line.RateUsd, UnitCostUsd = line.UnitCostUsd,
            }).ToList(),
            Charges = cost.Charges.OrderBy(charge => charge.TopUpId != null).ThenBy(charge => charge.Description).Select(charge => new LandedCostChargeDto
            {
                Description = charge.Description, Amount = charge.Amount, Currency = names.GetValueOrDefault(charge.CurrencyId), Rate = charge.Rate,
                AmountUsd = charge.AmountUsd, TopUp = charge.TopUpId != null,
            }).ToList(),
            TopUps = cost.TopUps.OrderBy(topUp => topUp.CreatedAt).Select(topUp => new LandedCostTopUpDto
            {
                Id = topUp.Id, PostedAt = topUp.CreatedAt, Month = topUp.Month, AmountUsd = topUp.AmountUsd,
                OnHandUsd = topUp.Batches.Sum(batch => batch.OnHandUsd), UsedUsd = topUp.Batches.Sum(batch => batch.UsedUsd),
                Batches = topUp.Batches.Where(batch => batch.MaterialBatchId != null || batch.OnHandQuantity > 0).Select(batch => new LandedCostTopUpBatchDto
                {
                    MaterialName = lines[batch.LineId].MaterialName, Unit = lines[batch.LineId].Unit, BatchNumber = batch.BatchNumber, OnHandQuantity = batch.OnHandQuantity,
                    UsedQuantity = batch.UsedQuantity, PerUnitUsd = batch.PerUnitUsd, OnHandUsd = batch.OnHandUsd, UsedUsd = batch.UsedUsd,
                }).OrderBy(batch => batch.MaterialName).ThenBy(batch => batch.BatchNumber).ToList(),
            }).ToList(),
        };
    }

    public Task<List<FreeZonesRateDto>> FreeZonesRates() => db.FreeZonesRates.AsNoTracking().OrderByDescending(item => item.EffectiveDate)
        .Select(item => new FreeZonesRateDto { Id = item.Id, AmountPerContainer = item.AmountPerContainer, Currency = item.Currency.Symbol ?? item.Currency.Name, EffectiveDate = item.EffectiveDate })
        .ToListAsync();

    /// <summary>What a unit of each material batch cost, found by batch number or material.</summary>
    public async Task<Paginateable<IEnumerable<MaterialBatchCostDto>>> BatchCosts(int page, int pageSize, string search)
    {
        var term = search?.Trim().ToLower();
        var query = db.MaterialBatches.AsNoTracking().IgnoreAutoIncludes()
            .Where(batch => string.IsNullOrEmpty(term) || batch.BatchNumber.ToLower().Contains(term) || batch.Material.Name.ToLower().Contains(term) || batch.Material.Code.ToLower().Contains(term))
            .Select(batch => new BatchRow
            {
                Id = batch.Id, BatchNumber = batch.BatchNumber, MaterialId = batch.MaterialId, MaterialName = batch.Material.Name, MaterialCode = batch.Material.Code,
                DateReceived = batch.DateReceived, ChecklistId = batch.ChecklistId,
            }).OrderByDescending(batch => batch.DateReceived).ThenBy(batch => batch.Id);
        var rows = await PaginationHelper.GetPaginatedResultAsync(query, Page(page), Size(pageSize), item => item);
        var data = rows.Data.ToList();
        var costs = await Costed(data);
        return new Paginateable<IEnumerable<MaterialBatchCostDto>>
        {
            Data = data.Select(row => Cost(row, row.InvoiceId is { } invoice ? costs.GetValueOrDefault(invoice) : null)).ToList(), PageIndex = rows.PageIndex, PageCount = rows.PageCount,
            TotalRecordCount = rows.TotalRecordCount, NumberOfPagesToShow = rows.NumberOfPagesToShow, StartPageIndex = rows.StartPageIndex, StopPageIndex = rows.StopPageIndex,
        };
    }

    /// <summary>What a unit of each of these batches costs now, or why it has no cost.</summary>
    public async Task<Dictionary<Guid, MaterialBatchCostDto>> BatchCosts(IReadOnlyCollection<Guid> batchIds)
    {
        var rows = await db.MaterialBatches.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Where(batch => batchIds.Contains(batch.Id)).Select(batch => new BatchRow
        {
            Id = batch.Id, BatchNumber = batch.BatchNumber, MaterialId = batch.MaterialId, MaterialName = batch.Material.Name, MaterialCode = batch.Material.Code,
            DateReceived = batch.DateReceived, ChecklistId = batch.ChecklistId,
        }).ToListAsync();
        var costs = await Costed(rows);
        return rows.ToDictionary(row => row.Id, row => Cost(row, row.InvoiceId is { } invoice ? costs.GetValueOrDefault(invoice) : null));
    }

    /// <summary>Links the batches to their supplier invoices and reads the costs posted for those invoices, by invoice.</summary>
    private async Task<Dictionary<Guid, LandedCost>> Costed(List<BatchRow> data)
    {
        var checklistIds = data.Where(row => row.ChecklistId != null).Select(row => row.ChecklistId!.Value).ToList();
        var links = await Checklists().Where(item => checklistIds.Contains(item.Id) && item.ShipmentInvoiceId != null)
            .Select(item => new { item.Id, item.ManufacturerId, item.ShipmentInvoiceId, item.ShipmentInvoice.Code, item.ShipmentInvoice.Kind }).ToDictionaryAsync(item => item.Id);
        foreach (var row in data)
            if (row.ChecklistId is { } checklist && links.TryGetValue(checklist, out var link))
                (row.ManufacturerId, row.InvoiceId, row.InvoiceCode, row.InvoiceKind) = (link.ManufacturerId, link.ShipmentInvoiceId, link.Code, link.Kind);
        var invoices = data.Where(row => row.InvoiceId != null).Select(row => row.InvoiceId!.Value).Distinct().ToList();
        return await db.LandedCosts.AsNoTracking().AsSplitQuery().IgnoreAutoIncludes().Include(item => item.Lines).Include(item => item.TopUps).ThenInclude(item => item.Batches)
            .Where(item => item.CancelledAt == null && invoices.Contains(item.ShipmentInvoiceId)).ToDictionaryAsync(item => item.ShipmentInvoiceId);
    }

    /// <summary>
    /// The link from a batch to its supplier invoice. The usual filter hides a checklist when its distribution records are gone,
    /// which would make a costed batch look as if it never had an invoice.
    /// </summary>
    private IQueryable<DOMAIN.Entities.Checklists.Checklist> Checklists() =>
        db.Checklists.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Where(item => item.DeletedAt == null);

    private sealed class BatchRow
    {
        public Guid Id { get; init; }
        public string BatchNumber { get; init; }
        public Guid MaterialId { get; init; }
        public string MaterialName { get; init; }
        public string MaterialCode { get; init; }
        public DateTime DateReceived { get; init; }
        public Guid? ChecklistId { get; init; }
        public Guid? ManufacturerId { get; set; }
        public Guid? InvoiceId { get; set; }
        public string InvoiceCode { get; set; }
        public ShipmentInvoiceKind? InvoiceKind { get; set; }
    }

    /// <summary>What a unit of the batch costs, or cost at <paramref name="at"/>: a top-up posted after that moment is left out.</summary>
    private static MaterialBatchCostDto Cost(BatchRow row, LandedCost cost, DateTime? at = null)
    {
        var dto = new MaterialBatchCostDto
        {
            MaterialBatchId = row.Id, BatchNumber = row.BatchNumber, MaterialId = row.MaterialId, MaterialName = row.MaterialName, MaterialCode = row.MaterialCode,
            DateReceived = row.DateReceived, InvoiceCode = row.InvoiceCode, LandedCostId = cost?.Id,
        };
        var lines = cost?.Lines.Where(line => line.MaterialId == row.MaterialId && (row.ManufacturerId == null || line.ManufacturerId == row.ManufacturerId)).ToList() ?? [];
        if (lines.Count == 0 || lines.Select(line => line.Unit).Distinct().Count() > 1)
        {
            dto.NotCosted = row.InvoiceId is null ? "No supplier invoice is linked to this batch."
                : row.InvoiceKind == ShipmentInvoiceKind.NoChargeShortageMakeUp ? "Free replacement for a shortage. The original invoice carries the cost."
                : cost is null ? "Its invoice has not been costed." : "The costed invoice has no single line for this material.";
            return dto;
        }
        // One material can be on an invoice twice, from two purchase orders; the batch then takes the average by quantity.
        var quantity = lines.Sum(line => line.Quantity);
        var ids = lines.Select(line => line.Id).ToHashSet();
        dto.Unit = lines[0].Unit;
        dto.InvoicePriceUsd = lines.Sum(line => line.AmountUsd) / quantity;
        dto.UnitCostUsd = lines.Sum(line => line.AmountUsd + line.AllocationUsd) / quantity + cost!.TopUps.Where(topUp => at is null || topUp.CreatedAt <= at).Sum(topUp =>
        {
            // A batch already finished when the top-up came keeps its cost; its part went to the month of the top-up.
            var own = topUp.Batches.FirstOrDefault(batch => batch.MaterialBatchId == row.Id)
                ?? topUp.Batches.FirstOrDefault(batch => batch.MaterialBatchId == null && ids.Contains(batch.LineId));
            return own is null || own.MaterialBatchId != null && own.OnHandQuantity <= 0 ? 0 : own.PerUnitUsd;
        });
        return dto;
    }

    private static int Page(int page) => Math.Max(1, page);
    private static int Size(int size) => Math.Clamp(size, 1, 100);
}
