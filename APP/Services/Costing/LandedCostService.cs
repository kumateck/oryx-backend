using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.PurchaseOrders;
using DOMAIN.Entities.Shipments;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Costing;

/// <summary>Works out, posts and corrects the landed cost of supplier invoices. See docs/landed-cost.md.</summary>
public sealed partial class LandedCostService(ApplicationDbContext db)
{
    /// <summary>Works a landed cost out without saving it, so it can be checked first.</summary>
    public async Task<Result<LandedCostDetailDto>> Preview(LandedCostRequest request)
    {
        var built = await Build(request);
        if (built.IsFailure) return built.Error;
        var names = await db.Currencies.AsNoTracking().ToDictionaryAsync(item => item.Id, item => item.Symbol ?? item.Name);
        return Detail(built.Value, names, null, null, 0);
    }

    public Task<Result<Guid>> Post(LandedCostRequest request, Guid actor) =>
        FinishedGoodsStock.Write<Guid>(db, PermissionKeys.CanPostLandedCost, actor, async () =>
        {
            var built = await Build(request);
            if (built.IsFailure) return built.Error;
            var cost = built.Value;
            cost.CreatedById = actor;
            db.LandedCosts.Add(cost);
            await db.SaveChangesAsync();
            return cost.Id;
        });

    private async Task<Result<LandedCost>> Build(LandedCostRequest request)
    {
        if (request.Freight < 0 || request.Insurance < 0)
            return Error.Validation("LandedCost.Freight", "Freight and insurance cannot be negative.");
        if (!Enum.IsDefined(request.Mode)) return Error.Validation("LandedCost.Mode", "Choose sea, air or local.");
        if (request.Mode == ConsignmentMode.Sea && request.Containers < 1)
            return Error.Validation("LandedCost.Containers", "Enter the number of containers for a sea consignment.");
        var invoice = await db.ShipmentInvoices.AsNoTracking().IgnoreAutoIncludes().AsSplitQuery()
            .Include(item => item.Items).ThenInclude(item => item.Material).Include(item => item.Items).ThenInclude(item => item.UoM)
            .FirstOrDefaultAsync(item => item.Id == request.ShipmentInvoiceId);
        if (invoice is null) return Error.NotFound("LandedCost.Invoice", "The supplier invoice was not found.");
        if (invoice.Kind != ShipmentInvoiceKind.Standard)
            return Error.Validation("LandedCost.NoCharge", "A free replacement for a shortage has no cost of its own.");
        if (await db.LandedCosts.AnyAsync(item => item.ShipmentInvoiceId == invoice.Id && item.CancelledAt == null))
            return Error.Conflict("LandedCost.Posted", $"Invoice {invoice.Code} is already costed.");
        var documents = await db.ShipmentDocuments.AsNoTracking().Where(item => item.ShipmentInvoiceId == invoice.Id)
            .Select(item => new { item.Type, item.ClearedAt, item.ArrivedAt }).ToListAsync();
        var local = documents.Count > 0 && documents.All(item => item.Type == DocType.Waybill);
        if (local != (request.Mode == ConsignmentMode.Local))
            return Error.Validation("LandedCost.Mode", local ? "These goods were bought locally. Cost the invoice as local." : "Only goods that came on a waybill are costed as local.");
        if (local && (request.Freight != 0 || request.Insurance != 0))
            return Error.Validation("LandedCost.LocalCharges", "A local invoice is costed at its price alone, without freight or insurance.");
        var cleared = local ? documents.Min(item => item.ArrivedAt) : documents.Where(item => item.Type == DocType.Shipment).Min(item => item.ClearedAt);
        if (cleared is null)
            return local ? Error.Validation("LandedCost.NotArrived", "The goods have not arrived. The arrival date sets the exchange rate.")
                : Error.Validation("LandedCost.NotCleared", "The shipment has not been cleared. The clearing date sets the exchange rate.");
        var sheet = local ? null : await db.BillingSheets.AsNoTracking().IgnoreAutoIncludes().Include(item => item.Charges).ThenInclude(item => item.Charge)
            .FirstOrDefaultAsync(item => item.InvoiceId == invoice.Id);
        if (!local && sheet is not { Approved: true })
            return Error.Validation("LandedCost.BillingSheet", "The invoice needs an approved billing sheet before it can be costed.");

        var loaded = await DatedRates.Load(db, cleared.Value);
        if (loaded.IsFailure) return loaded.Error;
        var rates = loaded.Value;
        var items = invoice.Items.Where(item => item.DeletedAt == null && item.ReceivedQuantity > 0).ToList();
        var currencies = items.Select(item => item.CurrencyId ?? invoice.CurrencyId).Distinct().ToList();
        if (currencies.Count != 1 || currencies[0] is not { } currencyId)
            return Error.Validation("LandedCost.InvoiceCurrency", "Every line of the invoice must be priced in the same currency.");
        var invoiceRate = rates.ToDollar(currencyId);
        if (invoiceRate.IsFailure) return invoiceRate.Error;

        var cost = new LandedCost
        {
            Id = Guid.NewGuid(), CreatedAt = DateTime.UtcNow, ShipmentInvoiceId = invoice.Id, InvoiceCode = invoice.Code, Mode = request.Mode,
            Containers = request.Mode == ConsignmentMode.Sea ? request.Containers : 0, ClearedAt = cleared.Value, DollarRate = rates.DollarToBase,
            Freight = request.Freight, Insurance = request.Insurance, InvoiceCurrencyId = currencyId, InvoiceRate = LandedCostCalculator.Round(invoiceRate.Value),
            FreightInsuranceUsd = LandedCostCalculator.Round((request.Freight + request.Insurance) * invoiceRate.Value), Version = 1,
        };
        foreach (var item in items)
        {
            // Costed in the unit the price was quoted in, so 200,000 g priced per kg is 200 kg.
            var unit = string.IsNullOrWhiteSpace(item.PriceUoM) ? item.UoM?.Symbol : item.PriceUoM.Trim();
            if (UomConverter.Convert(item.ReceivedQuantity, item.UoM?.Symbol, unit) is not { } quantity || quantity <= 0)
                return Error.Validation("LandedCost.Unit", $"{item.Material?.Name} is counted in {item.UoM?.Symbol} but priced per {item.PriceUoM}. Correct the price unit first.");
            cost.Lines.Add(new LandedCostLine
            {
                Id = Guid.NewGuid(), ShipmentInvoiceItemId = item.Id, MaterialId = item.MaterialId, ManufacturerId = item.ManufacturerId,
                MaterialName = item.Material?.Name, MaterialCode = item.Material?.Code, Quantity = quantity, Unit = unit,
                RateUsd = LandedCostCalculator.Round(item.Price * invoiceRate.Value),
            });
        }
        var charges = Charges(sheet?.Charges ?? [], rates);
        if (charges.IsFailure) return charges.Error;
        cost.Charges.AddRange(charges.Value);
        cost.BillingUsd = cost.Charges.Sum(item => item.AmountUsd);
        if (request.Mode == ConsignmentMode.Sea)
        {
            var fee = await FreeZonesFee(request.Containers, rates);
            if (fee.IsFailure) return fee.Error;
            cost.Charges.Add(fee.Value);
            cost.FreeZonesUsd = fee.Value.AmountUsd;
        }
        cost.OtherChargesUsd = cost.BillingUsd + cost.FreeZonesUsd + cost.FreightInsuranceUsd;
        var lines = cost.Lines.Select(line => new LandedCostCalculator.Line(line.Quantity, line.RateUsd)).ToList();
        if (lines.Sum(line => line.Quantity * line.Rate) <= 0)
            return Error.Validation("LandedCost.Value", "The invoice has no value to share the charges by.");
        foreach (var (line, costed) in cost.Lines.Zip(LandedCostCalculator.Allocate(lines, cost.OtherChargesUsd)))
            (line.AmountUsd, line.AllocationUsd, line.UnitCostUsd) = (costed.Amount, costed.Allocation, costed.UnitCost);
        cost.FobUsd = cost.Lines.Sum(line => line.AmountUsd);
        return cost;
    }

    private static Result<List<LandedCostCharge>> Charges(IEnumerable<BillingSheetCharge> source, DatedRates rates)
    {
        var charges = new List<LandedCostCharge>();
        foreach (var charge in source)
        {
            if (charge.CurrencyId is not { } currencyId)
                return Error.Validation("LandedCost.ChargeCurrency", $"The billing sheet charge {charge.Charge?.Name} has no currency.");
            var rate = rates.ToDollar(currencyId);
            if (rate.IsFailure) return rate.Error;
            charges.Add(new LandedCostCharge
            {
                Id = Guid.NewGuid(), BillingSheetChargeId = charge.Id, Description = charge.Charge?.Name, Amount = charge.Amount, CurrencyId = currencyId,
                Rate = LandedCostCalculator.Round(rate.Value), AmountUsd = LandedCostCalculator.Round(charge.Amount * rate.Value),
            });
        }
        return charges;
    }

    /// <summary>Sea only. An air consignment's free zones fee is a charge on its billing sheet.</summary>
    private async Task<Result<LandedCostCharge>> FreeZonesFee(int containers, DatedRates rates)
    {
        var until = rates.Date.Date.AddDays(1);
        var fee = await db.FreeZonesRates.AsNoTracking().Where(item => item.EffectiveDate < until)
            .OrderByDescending(item => item.EffectiveDate).FirstOrDefaultAsync();
        if (fee is null)
            return Error.Validation("LandedCost.FreeZonesRate", $"No free zones fee per container is set for {rates.Date:dd MMM yyyy}. Set it first.");
        var rate = rates.ToDollar(fee.CurrencyId);
        if (rate.IsFailure) return rate.Error;
        var amount = containers * fee.AmountPerContainer;
        return new LandedCostCharge
        {
            Id = Guid.NewGuid(), Description = $"Free zones fee, {containers} container{(containers == 1 ? "" : "s")}", Amount = amount,
            CurrencyId = fee.CurrencyId, Rate = LandedCostCalculator.Round(rate.Value), AmountUsd = LandedCostCalculator.Round(amount * rate.Value),
        };
    }

    /// <summary>Shares the charges added to the billing sheet since the invoice was costed over the whole original invoice.</summary>
    public Task<Result<Guid>> PostTopUp(Guid id, PostLandedCostTopUpRequest request, Guid actor) =>
        FinishedGoodsStock.Write<Guid>(db, PermissionKeys.CanPostLandedCostTopUp, actor, async () =>
        {
            var cost = await db.LandedCosts.Include(item => item.Lines).FirstOrDefaultAsync(item => item.Id == id);
            var refused = Open(cost, request.Version);
            if (refused is not null) return refused;
            if (cost.Mode == ConsignmentMode.Local) return Error.Validation("LandedCost.LocalCharges", "A local invoice is costed at its price alone, so it takes no top-up.");
            var sheet = await db.BillingSheets.AsNoTracking().IgnoreAutoIncludes().Where(item => item.InvoiceId == cost.ShipmentInvoiceId)
                .Select(item => new { item.Id, item.Approved }).FirstOrDefaultAsync();
            if (sheet is null || !sheet.Approved)
                return Error.Validation("LandedCost.BillingSheet", "The billing sheet must be approved before its new charges are shared out.");
            var added = await db.BillingSheetCharges.AsNoTracking().Include(item => item.Charge).Where(item => item.BillingSheetId == sheet.Id
                && !db.LandedCostCharges.Any(charge => charge.LandedCostId == id && charge.BillingSheetChargeId == item.Id)).ToListAsync();
            if (added.Count == 0) return Error.Validation("LandedCost.NoTopUp", "The billing sheet has no new charges to share out.");
            var rates = await DatedRates.Load(db, cost.ClearedAt);
            if (rates.IsFailure) return rates.Error;
            var charges = Charges(added, rates.Value);
            if (charges.IsFailure) return charges.Error;

            var now = DateTime.UtcNow;
            var topUp = new LandedCostTopUp
            {
                Id = Guid.NewGuid(), LandedCostId = id, CreatedAt = now, CreatedById = actor, AmountUsd = charges.Value.Sum(item => item.AmountUsd),
                Month = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc),
            };
            foreach (var charge in charges.Value) (charge.LandedCostId, charge.TopUpId) = (id, topUp.Id);
            var checklists = await Checklists().Where(item => item.ShipmentInvoiceId == cost.ShipmentInvoiceId).Select(item => new { item.Id, item.ManufacturerId })
                .ToDictionaryAsync(item => item.Id, item => item.ManufacturerId);
            var batches = (await db.MaterialBatches.AsNoTracking().IgnoreAutoIncludes()
                .Where(batch => batch.ChecklistId != null && checklists.Keys.Contains(batch.ChecklistId.Value))
                .Select(batch => new { batch.Id, batch.BatchNumber, batch.MaterialId, batch.ChecklistId, batch.TotalQuantity, batch.ConsumedQuantity, Unit = batch.UoM.Symbol })
                .ToListAsync()).Select(batch => new { batch.Id, batch.BatchNumber, batch.MaterialId, ManufacturerId = checklists[batch.ChecklistId!.Value], batch.TotalQuantity, batch.ConsumedQuantity, batch.Unit }).ToList();
            var groups = cost.Lines.GroupBy(line => (line.MaterialId, line.ManufacturerId, line.Unit)).ToList();
            var shares = LandedCostCalculator.Share(groups.Select(group => group.Sum(line => line.AmountUsd)).ToList(), topUp.AmountUsd);
            foreach (var (group, share) in groups.Zip(shares))
            {
                var own = batches.Where(batch => batch.MaterialId == group.Key.MaterialId
                    && (batch.ManufacturerId == null || batch.ManufacturerId == group.Key.ManufacturerId)).ToList();
                var inUnit = own.Select(batch => (Total: UomConverter.Convert(batch.TotalQuantity, batch.Unit, group.Key.Unit),
                    Used: UomConverter.Convert(batch.ConsumedQuantity, batch.Unit, group.Key.Unit))).ToList();
                if (inUnit.Any(batch => batch.Total is null || batch.Used is null))
                    return Error.Validation("LandedCost.Unit", $"{group.First().MaterialName} is priced per {group.Key.Unit}, but a batch is counted in another kind of unit.");
                var quantity = group.Sum(line => line.Quantity);
                var received = inUnit.Select(batch => new LandedCostCalculator.Batch(batch.Total!.Value, batch.Used!.Value)).ToList();
                var rows = LandedCostCalculator.TopUp(share, quantity, received);
                for (var index = 0; index < rows.Count; index++)
                {
                    var batch = index < own.Count ? own[index] : null;
                    var used = batch is null ? 0 : Math.Clamp(received[index].Used, 0, received[index].Total);
                    topUp.Batches.Add(new LandedCostTopUpBatch
                    {
                        Id = Guid.NewGuid(), LineId = group.First().Id, MaterialBatchId = batch?.Id, BatchNumber = batch?.BatchNumber, PerUnitUsd = rows[index].PerUnit,
                        OnHandQuantity = batch is null ? Math.Max(0, quantity - received.Sum(item => item.Total)) : received[index].Total - used,
                        UsedQuantity = used, OnHandUsd = rows[index].OnHand, UsedUsd = rows[index].Used,
                    });
                }
            }
            cost.Version++;
            (cost.UpdatedAt, cost.LastUpdatedById) = (now, actor);
            db.LandedCostTopUps.Add(topUp);
            db.LandedCostCharges.AddRange(charges.Value);
            await db.SaveChangesAsync();
            return topUp.Id;
        });

    /// <summary>Withdraws a cost posted with a mistake, so the invoice can be costed again. Only in the month it was posted: closed months never change.</summary>
    public Task<Result> Cancel(Guid id, CancelLandedCostRequest request, Guid actor) =>
        FinishedGoodsStock.Write(db, PermissionKeys.CanCancelLandedCost, actor, async () =>
        {
            if (string.IsNullOrWhiteSpace(request.Reason)) return Error.Validation("LandedCost.Reason", "Say why the cost is cancelled.");
            var cost = await db.LandedCosts.FirstOrDefaultAsync(item => item.Id == id);
            var refused = Open(cost, request.Version);
            if (refused is not null) return refused;
            var now = DateTime.UtcNow;
            if ((cost.CreatedAt.Year, cost.CreatedAt.Month) != (now.Year, now.Month))
                return Error.Validation("LandedCost.Closed", $"This cost belongs to {cost.CreatedAt:MMMM yyyy}, which is closed. Add the difference to the billing sheet as a top-up.");
            (cost.CancelledAt, cost.CancelledById, cost.CancelReason, cost.UpdatedAt, cost.LastUpdatedById) = (now, actor, request.Reason.Trim(), now, actor);
            cost.Version++;
            await db.SaveChangesAsync();
            return Result.Success();
        });

    private static Error Open(LandedCost cost, int version) =>
        cost is null ? Error.NotFound("LandedCost.NotFound", "The landed cost was not found.")
        : cost.CancelledAt is not null ? Error.Conflict("LandedCost.Cancelled", "This landed cost was cancelled.")
        : cost.Version != version ? Error.Conflict("LandedCost.Changed", "This landed cost changed. Refresh and try again.") : null;

    /// <summary>Adds a free zones fee per container from a date on. Costs already posted keep the fee they used.</summary>
    public Task<Result<Guid>> SetFreeZonesRate(SetFreeZonesRateRequest request, Guid actor) =>
        FinishedGoodsStock.Write<Guid>(db, PermissionKeys.CanSetFreeZonesRate, actor, async () =>
        {
            if (request.AmountPerContainer <= 0) return Error.Validation("FreeZonesRate.Amount", "Enter the fee for one container.");
            if (request.EffectiveDate == default) return Error.Validation("FreeZonesRate.Date", "Choose the date the fee starts.");
            if (!await db.Currencies.AnyAsync(item => item.Id == request.CurrencyId)) return Error.Validation("FreeZonesRate.Currency", "Choose a currency.");
            var date = DateTime.SpecifyKind(request.EffectiveDate.Date, DateTimeKind.Utc);
            if (await db.FreeZonesRates.AnyAsync(item => item.EffectiveDate == date))
                return Error.Conflict("FreeZonesRate.Duplicate", $"A fee starting on {date:dd MMM yyyy} already exists.");
            var rate = new FreeZonesRate
            {
                Id = Guid.NewGuid(), AmountPerContainer = request.AmountPerContainer, CurrencyId = request.CurrencyId, EffectiveDate = date,
                CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FreeZonesRates.Add(rate);
            await db.SaveChangesAsync();
            return rate.Id;
        });
}
