using System.ComponentModel.DataAnnotations;

namespace DOMAIN.Entities.Costing;

public class LandedCostRequest
{
    public Guid ShipmentInvoiceId { get; set; }
    public ConsignmentMode Mode { get; set; }
    public int Containers { get; set; }
    public decimal Freight { get; set; }
    public decimal Insurance { get; set; }
}

public class CancelLandedCostRequest
{
    public int Version { get; set; }
    [StringLength(1000)] public string Reason { get; set; }
}

public class PostLandedCostTopUpRequest { public int Version { get; set; } }

public class SetFreeZonesRateRequest
{
    public decimal AmountPerContainer { get; set; }
    public Guid CurrencyId { get; set; }
    public DateTime EffectiveDate { get; set; }
}

public class FreeZonesRateDto
{
    public Guid Id { get; set; }
    public decimal AmountPerContainer { get; set; }
    public string Currency { get; set; }
    public DateTime EffectiveDate { get; set; }
}

/// <summary>An invoice ready to be costed: cleared with an approved billing sheet, or local goods that have arrived.</summary>
public class LandedCostPendingDto
{
    public Guid ShipmentInvoiceId { get; set; }
    public string InvoiceCode { get; set; }
    public string SupplierName { get; set; }
    /// <summary>Costed at the invoice price alone, by mode Local.</summary>
    public bool Local { get; set; }
    /// <summary>The clearing date, or the arrival date of local goods.</summary>
    public DateTime ClearedAt { get; set; }
    public int Materials { get; set; }
    /// <summary>The purchase orders' freight and insurance for this invoice's share of their value, to be checked against the invoice.</summary>
    public decimal SuggestedFreight { get; set; }
    public decimal SuggestedInsurance { get; set; }
    public string Currency { get; set; }
}

public class LandedCostSummaryDto
{
    public Guid Id { get; set; }
    public string InvoiceCode { get; set; }
    public string SupplierName { get; set; }
    public ConsignmentMode Mode { get; set; }
    public DateTime ClearedAt { get; set; }
    public DateTime CostedAt { get; set; }
    public decimal FobUsd { get; set; }
    public decimal OtherChargesUsd { get; set; }
    /// <summary>Charges added to the billing sheet since, still to be shared out as a top-up.</summary>
    public int PendingCharges { get; set; }
}

public class LandedCostDetailDto : LandedCostSummaryDto
{
    public Guid ShipmentInvoiceId { get; set; }
    public int Containers { get; set; }
    public decimal DollarRate { get; set; }
    public string InvoiceCurrency { get; set; }
    public decimal InvoiceRate { get; set; }
    public decimal Freight { get; set; }
    public decimal Insurance { get; set; }
    public decimal FreightInsuranceUsd { get; set; }
    public decimal BillingUsd { get; set; }
    public decimal FreeZonesUsd { get; set; }
    public int Version { get; set; }
    public string CostedBy { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string CancelReason { get; set; }
    public List<LandedCostLineDto> Lines { get; set; } = [];
    public List<LandedCostChargeDto> Charges { get; set; } = [];
    public List<LandedCostTopUpDto> TopUps { get; set; } = [];
}

public class LandedCostLineDto
{
    public Guid Id { get; set; }
    public Guid MaterialId { get; set; }
    public string MaterialName { get; set; }
    public string MaterialCode { get; set; }
    public decimal Quantity { get; set; }
    public string Unit { get; set; }
    public decimal RateUsd { get; set; }
    public decimal AmountUsd { get; set; }
    public decimal AllocationUsd { get; set; }
    public decimal AllocationPerUnitUsd { get; set; }
    public decimal UnitCostUsd { get; set; }
}

public class LandedCostChargeDto
{
    public string Description { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; }
    public decimal Rate { get; set; }
    public decimal AmountUsd { get; set; }
    public bool TopUp { get; set; }
}

public class LandedCostTopUpDto
{
    public Guid Id { get; set; }
    public DateTime PostedAt { get; set; }
    public DateTime Month { get; set; }
    public decimal AmountUsd { get; set; }
    public decimal OnHandUsd { get; set; }
    public decimal UsedUsd { get; set; }
    public List<LandedCostTopUpBatchDto> Batches { get; set; } = [];
}

public class LandedCostTopUpBatchDto
{
    public string MaterialName { get; set; }
    public string BatchNumber { get; set; }
    public string Unit { get; set; }
    public decimal OnHandQuantity { get; set; }
    public decimal UsedQuantity { get; set; }
    public decimal PerUnitUsd { get; set; }
    public decimal OnHandUsd { get; set; }
    public decimal UsedUsd { get; set; }
}

/// <summary>A material batch and what one unit of it cost. A batch without a landed cost says why and shows no cost, never zero.</summary>
public class MaterialBatchCostDto
{
    public Guid MaterialBatchId { get; set; }
    public string BatchNumber { get; set; }
    public Guid MaterialId { get; set; }
    public string MaterialName { get; set; }
    public string MaterialCode { get; set; }
    public DateTime DateReceived { get; set; }
    public Guid? LandedCostId { get; set; }
    public string InvoiceCode { get; set; }
    public string Unit { get; set; }
    public decimal? InvoicePriceUsd { get; set; }
    public decimal? UnitCostUsd { get; set; }
    public string NotCosted { get; set; }
}
