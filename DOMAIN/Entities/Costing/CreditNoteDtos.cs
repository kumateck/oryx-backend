using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Reviews;

namespace DOMAIN.Entities.Costing;

public class CreateCreditNoteRequest
{
    public Guid CustomerId { get; set; }
    [StringLength(200)] public string WaybillNumbers { get; set; }
    public List<CreateCreditNoteLineRequest> Lines { get; set; } = [];
}

public class CreateCreditNoteLineRequest
{
    public Guid PackingListId { get; set; }
    public Guid TransferNoteId { get; set; }
    public CreditNoteType Type { get; set; }
    public CreditNoteUnit Unit { get; set; }
    public decimal Quantity { get; set; }
}

public class DecideCreditNoteRequest
{
    public int Version { get; set; }
    [StringLength(1000)] public string Comments { get; set; }
}

public class CancelCreditNoteRequest
{
    public int Version { get; set; }
    [StringLength(500)] public string Reason { get; set; }
}

/// <summary>A batch the customer was sent on one packing list, with the invoice that sold it.</summary>
public class SoldBatchDto
{
    public Guid PackingListId { get; set; }
    public Guid TransferNoteId { get; set; }
    public Guid ProductId { get; set; }
    public Guid? ProductPackingId { get; set; }
    public string BatchNumber { get; set; }
    public string ProductName { get; set; }
    public string PackingStyle { get; set; }
    public string InvoiceNumber { get; set; }
    public DateTime? InvoicedAt { get; set; }
    /// <summary>The price charged for one pack, after any discount. Empty when no invoice price was found.</summary>
    public decimal? UnitPrice { get; set; }
    public Guid? CurrencyId { get; set; }
    public string Currency { get; set; }
    /// <summary>Packs the customer received.</summary>
    public decimal SoldPacks { get; set; }
    /// <summary>Packs already credited, or on a credit note waiting for approval.</summary>
    public decimal CreditedPacks { get; set; }
}

public class CreditNoteSummaryDto
{
    public Guid Id { get; set; }
    public string Number { get; set; }
    public Guid CustomerId { get; set; }
    public string CustomerName { get; set; }
    public string WaybillNumbers { get; set; }
    public CreditNoteStatus Status { get; set; }
    public string Currency { get; set; }
    public decimal TotalQuantity { get; set; }
    public decimal TotalAmount { get; set; }
    public DateTime CreatedAt { get; set; }
    public string CreatedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public int Version { get; set; }
}

public class CreditNoteDetailDto : CreditNoteSummaryDto
{
    public string CustomerAddress { get; set; }
    public DateTime? RejectedAt { get; set; }
    public string RejectionReason { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string CancellationReason { get; set; }
    public List<CreditNoteLineDto> Lines { get; set; } = [];
    /// <summary>Who prepared it, and the manager who approved it.</summary>
    public List<DocumentSignerDto> Signers { get; set; } = [];
}

public class CreditNoteLineDto
{
    public Guid Id { get; set; }
    public CreditNoteType Type { get; set; }
    public CreditNoteUnit Unit { get; set; }
    public Guid ProductId { get; set; }
    public Guid? ProductPackingId { get; set; }
    public string BatchNumber { get; set; }
    public string ProductName { get; set; }
    public string PackingStyle { get; set; }
    public string InvoiceNumber { get; set; }
    public DateTime? InvoicedAt { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Amount { get; set; }
}
