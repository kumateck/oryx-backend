using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Customers;

namespace DOMAIN.Entities.Costing;

/// <summary>
/// Goods a customer sent back, by batch. A sales return credits the price of the invoice that sold the batch; goods returned
/// for re-work are repaired and sent back, so they credit nothing. Names, prices and invoice details are copied when it is prepared.
/// </summary>
public class CreditNote : BaseEntity
{
    /// <summary>Number, month and year of approval, as in 001/12/26. Empty until it is approved, so a rejected note uses no number.</summary>
    [StringLength(30)] public string Number { get; set; }
    public int? Serial { get; set; }
    /// <summary>The year the serial belongs to: the count starts again from 001 each January.</summary>
    public int? SerialYear { get; set; }
    public Guid CustomerId { get; set; }
    public Customer Customer { get; set; }
    [StringLength(500)] public string CustomerName { get; set; }
    [StringLength(2000)] public string CustomerAddress { get; set; }
    /// <summary>The numbers of the waybills the customer returned the goods on.</summary>
    [StringLength(200)] public string WaybillNumbers { get; set; }
    /// <summary>The currency of the money credited; empty when every line is re-work.</summary>
    public Guid? CurrencyId { get; set; }
    public Currency Currency { get; set; }
    public decimal TotalAmount { get; set; }
    public CreditNoteStatus Status { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public Guid? ApprovedById { get; set; }
    public DateTime? RejectedAt { get; set; }
    public Guid? RejectedById { get; set; }
    [StringLength(1000)] public string RejectionReason { get; set; }
    public DateTime? CancelledAt { get; set; }
    public Guid? CancelledById { get; set; }
    [StringLength(500)] public string CancellationReason { get; set; }
    public int Version { get; set; }
    public List<CreditNoteLine> Lines { get; set; } = [];
}

/// <summary>Packs of one batch returned from one packing list.</summary>
public class CreditNoteLine
{
    public Guid Id { get; set; }
    public Guid CreditNoteId { get; set; }
    public CreditNote CreditNote { get; set; }
    public int Order { get; set; }
    public CreditNoteType Type { get; set; }
    public CreditNoteUnit Unit { get; set; }
    public Guid AllocateProductionOrderId { get; set; }
    public Guid FinishedGoodsTransferNoteId { get; set; }
    public Guid ProductId { get; set; }
    public Guid? ProductPackingId { get; set; }
    [StringLength(200)] public string BatchNumber { get; set; }
    [StringLength(1000)] public string ProductName { get; set; }
    [StringLength(1000)] public string PackingStyle { get; set; }
    [StringLength(50)] public string InvoiceNumber { get; set; }
    public DateTime? InvoicedAt { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Amount { get; set; }
}

public enum CreditNoteStatus { AwaitingApproval = 0, Approved = 1, Rejected = 2, Cancelled = 3 }

public enum CreditNoteType { SalesReturn = 0, Rework = 1 }

public enum CreditNoteUnit { Packs = 0, Bottles = 1 }
