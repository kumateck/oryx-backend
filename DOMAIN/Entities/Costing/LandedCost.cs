using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Shipments;

namespace DOMAIN.Entities.Costing;

/// <summary>How the goods came. Local goods come on a waybill, with no port, clearing or billing sheet.</summary>
public enum ConsignmentMode { Sea = 0, Air = 1, Local = 2 }

/// <summary>
/// What a supplier invoice's materials cost once they reached the factory, in US dollars. Everything it was worked out from is
/// copied here when it is posted, so later changes to the invoice, the billing sheet or the rates never change a posted cost.
/// </summary>
public class LandedCost : BaseEntity
{
    public Guid ShipmentInvoiceId { get; set; }
    public ShipmentInvoice ShipmentInvoice { get; set; }
    [StringLength(255)] public string InvoiceCode { get; set; }
    public ConsignmentMode Mode { get; set; }
    /// <summary>Sea only: 20 and 40 foot containers count the same.</summary>
    public int Containers { get; set; }
    /// <summary>The day the shipment was cleared, or the day local goods arrived. Every rate is the one in force that day.</summary>
    public DateTime ClearedAt { get; set; }
    /// <summary>Base currency for one US dollar on the clearing date.</summary>
    public decimal DollarRate { get; set; }
    /// <summary>Freight and insurance in the invoice's currency.</summary>
    public decimal Freight { get; set; }
    public decimal Insurance { get; set; }
    public Guid InvoiceCurrencyId { get; set; }
    public Currency InvoiceCurrency { get; set; }
    /// <summary>US dollars for one unit of the invoice's currency.</summary>
    public decimal InvoiceRate { get; set; }
    public decimal FobUsd { get; set; }
    public decimal FreightInsuranceUsd { get; set; }
    public decimal BillingUsd { get; set; }
    public decimal FreeZonesUsd { get; set; }
    public decimal OtherChargesUsd { get; set; }
    public DateTime? CancelledAt { get; set; }
    public Guid? CancelledById { get; set; }
    [StringLength(1000)] public string CancelReason { get; set; }
    public int Version { get; set; }
    public List<LandedCostLine> Lines { get; set; } = [];
    public List<LandedCostCharge> Charges { get; set; } = [];
    public List<LandedCostTopUp> TopUps { get; set; } = [];
}

/// <summary>One invoice line: its own value, its share of the other charges and the cost of one unit.</summary>
public class LandedCostLine
{
    public Guid Id { get; set; }
    public Guid LandedCostId { get; set; }
    public LandedCost LandedCost { get; set; }
    public Guid ShipmentInvoiceItemId { get; set; }
    public Guid MaterialId { get; set; }
    public Guid ManufacturerId { get; set; }
    [StringLength(500)] public string MaterialName { get; set; }
    [StringLength(255)] public string MaterialCode { get; set; }
    /// <summary>In <see cref="Unit"/>, the unit the price was quoted in: kg for raw materials, a piece for most packaging.</summary>
    public decimal Quantity { get; set; }
    [StringLength(100)] public string Unit { get; set; }
    public decimal RateUsd { get; set; }
    public decimal AmountUsd { get; set; }
    public decimal AllocationUsd { get; set; }
    public decimal UnitCostUsd { get; set; }
}

/// <summary>A billing sheet charge or the sea free zones fee, as it was when it was shared out.</summary>
public class LandedCostCharge
{
    public Guid Id { get; set; }
    public Guid LandedCostId { get; set; }
    public LandedCost LandedCost { get; set; }
    public Guid? TopUpId { get; set; }
    public LandedCostTopUp TopUp { get; set; }
    /// <summary>Empty for the sea free zones fee, which is not on the billing sheet.</summary>
    public Guid? BillingSheetChargeId { get; set; }
    [StringLength(500)] public string Description { get; set; }
    public decimal Amount { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    /// <summary>US dollars for one unit of the charge's currency.</summary>
    public decimal Rate { get; set; }
    public decimal AmountUsd { get; set; }
}

/// <summary>
/// Charges added after the invoice was costed. The part for stock still on hand raises that stock's cost. The part for stock
/// already used is a cost of <see cref="Month"/>, the month it was posted; months before it do not change.
/// </summary>
public class LandedCostTopUp : BaseEntity
{
    public Guid LandedCostId { get; set; }
    public LandedCost LandedCost { get; set; }
    /// <summary>First day of the month that carries the part for stock already used.</summary>
    public DateTime Month { get; set; }
    public decimal AmountUsd { get; set; }
    public List<LandedCostTopUpBatch> Batches { get; set; } = [];
}

public class LandedCostTopUpBatch
{
    public Guid Id { get; set; }
    public Guid TopUpId { get; set; }
    public LandedCostTopUp TopUp { get; set; }
    public Guid LineId { get; set; }
    public LandedCostLine Line { get; set; }
    /// <summary>Empty when the line had no batch in stock records yet; the whole share then counts as on hand.</summary>
    public Guid? MaterialBatchId { get; set; }
    [StringLength(10000)] public string BatchNumber { get; set; }
    /// <summary>Both in the line's unit.</summary>
    public decimal OnHandQuantity { get; set; }
    public decimal UsedQuantity { get; set; }
    public decimal PerUnitUsd { get; set; }
    public decimal OnHandUsd { get; set; }
    public decimal UsedUsd { get; set; }
}

/// <summary>The free zones fee for one sea container from a date on. Costs posted earlier keep the fee they were posted with.</summary>
public class FreeZonesRate : BaseEntity
{
    public decimal AmountPerContainer { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    public DateTime EffectiveDate { get; set; }
}
