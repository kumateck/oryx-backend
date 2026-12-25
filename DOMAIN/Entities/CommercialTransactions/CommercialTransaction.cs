using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.ProductionOrders;

namespace DOMAIN.Entities.CommercialTransactions;

/// <summary>
/// Costing's consolidation of one customer's packing lists, from any department or division, into one
/// priced commercial document. Each line keeps the price, currency and price source chosen when it was
/// consolidated: the customer's agreement first, otherwise the Price List Master on that date. Prices are
/// never converted between currencies; totals are kept per currency.
/// </summary>
public class CommercialTransaction : BaseEntity
{
    [StringLength(50)] public string Code { get; set; }
    public Guid CustomerId { get; set; }
    public Customer Customer { get; set; }
    public CommercialTransactionStatus Status { get; set; }
    /// <summary>The date the lines were priced at.</summary>
    public DateTime PricedAt { get; set; }
    [StringLength(2000)] public string Notes { get; set; }
    public DateTime? CancelledAt { get; set; }
    public Guid? CancelledById { get; set; }
    [StringLength(500)] public string CancellationReason { get; set; }
    public int Version { get; set; }

    // The PFI and the invoice are produced from the transaction, before the customer's purchase order.
    [StringLength(50)] public string PfiCode { get; set; }
    public DateTime? PfiGeneratedAt { get; set; }
    public Guid? PfiGeneratedById { get; set; }
    [StringLength(50)] public string InvoiceCode { get; set; }
    public DateTime? InvoiceGeneratedAt { get; set; }
    public Guid? InvoiceGeneratedById { get; set; }
    public DateTime? PfiSentAt { get; set; }
    public Guid? PfiSentById { get; set; }
    /// <summary>The address the PFI and packing lists were emailed to, or how they were handed over instead.</summary>
    [StringLength(500)] public string PfiSentTo { get; set; }
    /// <summary>When the PFI, invoice and packing lists were approved, before anything goes to the customer. Empty on earlier transactions, which were approved with the PO.</summary>
    public DateTime? DocumentsApprovedAt { get; set; }
    /// <summary>How many times the documents were costed again after a packing list changed.</summary>
    public int RevisionNumber { get; set; }
    public List<CommercialTransactionRevision> Revisions { get; set; } = [];

    // The customer's purchase order. It must match the approved PFI, which moves the transaction to customer orders.
    [StringLength(100)] public string CustomerPoNumber { get; set; }
    public DateTime? CustomerPoDate { get; set; }
    public Guid? CustomerPoAttachmentId { get; set; }
    [StringLength(2000)] public string CustomerPoNotes { get; set; }
    public DateTime? CustomerPoReconciledAt { get; set; }
    public Guid? CustomerPoReconciledById { get; set; }
    public DateTime? ApprovedAt { get; set; }
    /// <summary>The last rejection of the documents.</summary>
    public DateTime? RejectedAt { get; set; }
    [StringLength(1000)] public string RejectionReason { get; set; }

    public List<CommercialTransactionPackingList> PackingLists { get; set; } = [];
    public List<CommercialTransactionLine> Lines { get; set; } = [];
}

public enum CommercialTransactionStatus
{
    Priced = 0,
    Cancelled = 1,
    /// <summary>PFI, invoice and packing lists approved: yet to send the PFI and packing lists to the customer.</summary>
    Documented = 2,
    /// <summary>PFI sent to the customer: waiting for their purchase order.</summary>
    PfiSent = 3,
    /// <summary>PFI and invoice generated: waiting for the approval of PFI, invoice and packing lists.</summary>
    AwaitingApproval = 4,
    /// <summary>The customer's PO matches the approved PFI: a customer order, ready for loading.</summary>
    Approved = 5,
    /// <summary>The documents were rejected: cost again or cancel.</summary>
    Rejected = 6,
    /// <summary>A packing list was edited after costing: it must be costed again before anything else happens.</summary>
    RecostRequired = 7,
}

/// <summary>The PFI and invoice that a recost replaced, with the prices they carried.</summary>
public class CommercialTransactionRevision
{
    public Guid Id { get; set; }
    public Guid CommercialTransactionId { get; set; }
    public CommercialTransaction CommercialTransaction { get; set; }
    public int RevisionNumber { get; set; }
    [StringLength(50)] public string PfiCode { get; set; }
    public DateTime? PfiGeneratedAt { get; set; }
    [StringLength(50)] public string InvoiceCode { get; set; }
    public DateTime? InvoiceGeneratedAt { get; set; }
    public DateTime? DocumentsApprovedAt { get; set; }
    public DateTime? PfiSentAt { get; set; }
    [StringLength(500)] public string PfiSentTo { get; set; }
    public DateTime PricedAt { get; set; }
    /// <summary>The replaced lines, as they were priced.</summary>
    public string LinesJson { get; set; }
    public DateTime SupersededAt { get; set; }
    public Guid? SupersededById { get; set; }
}

public class CommercialTransactionRevisionDto
{
    public int RevisionNumber { get; set; }
    public string PfiCode { get; set; }
    public string InvoiceCode { get; set; }
    public DateTime PricedAt { get; set; }
    public DateTime? PfiSentAt { get; set; }
    public string PfiSentTo { get; set; }
    public DateTime SupersededAt { get; set; }
    public string SupersededBy { get; set; }
    public decimal TotalPacks { get; set; }
    public List<CommercialCurrencyTotalDto> Totals { get; set; } = [];
}

/// <summary>A packing list consolidated into a transaction. It is released when the transaction is cancelled.</summary>
public class CommercialTransactionPackingList
{
    public Guid Id { get; set; }
    public Guid CommercialTransactionId { get; set; }
    public CommercialTransaction CommercialTransaction { get; set; }
    public Guid AllocateProductionOrderId { get; set; }
    public AllocateProductionOrder AllocateProductionOrder { get; set; }
    public DateTime? ReleasedAt { get; set; }
}

public enum CommercialPriceSource
{
    /// <summary>The customer's active pricing agreement for the product packing style.</summary>
    Agreement = 0,
    /// <summary>The Price List Master revision in force on the pricing date.</summary>
    PriceList = 1,
    /// <summary>The product's own list price, used only where no price-list revision applies yet.</summary>
    ProductPrice = 2,
}

/// <summary>One product packing style of one packing list, priced per complete pack.</summary>
public class CommercialTransactionLine
{
    public Guid Id { get; set; }
    public Guid CommercialTransactionId { get; set; }
    public CommercialTransaction CommercialTransaction { get; set; }
    public Guid AllocateProductionOrderId { get; set; }
    public Guid ProductId { get; set; }
    public Guid ProductPackingId { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal Amount { get; set; }
    public Guid CurrencyId { get; set; }
    public CommercialPriceSource PriceSource { get; set; }
    public Guid? CustomerPricingAgreementId { get; set; }
    public Guid? PriceListRevisionId { get; set; }
}

public class CreateCommercialTransactionRequest
{
    public List<Guid> PackingListIds { get; set; } = [];
    [StringLength(2000)] public string Notes { get; set; }
}

public class CancelCommercialTransactionRequest
{
    public int Version { get; set; }
    [StringLength(500)] public string Reason { get; set; }
}

public class CommercialTransactionCreatedDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
}

public class CommercialBatchDto
{
    public string BatchNumber { get; set; }
    public DateTime? ManufacturingDate { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public decimal Packs { get; set; }
}

/// <summary>A packing list line with the price it would take (pending) or took (consolidated).</summary>
public class CommercialLineDto
{
    /// <summary>The stored line of a commercial transaction; empty in the pending queue and the cost-list preview.</summary>
    public Guid? LineId { get; set; }
    public Guid PackingListId { get; set; }
    public string PackingListReference { get; set; }
    public Guid ProductId { get; set; }
    public string ProductCode { get; set; }
    public string ProductName { get; set; }
    public Guid ProductPackingId { get; set; }
    public string PackingStyle { get; set; }
    /// <summary>Packs in a full shipper of this style; empty when the style does not say.</summary>
    public decimal? PacksPerShipper { get; set; }
    public string DepartmentName { get; set; }
    public decimal Packs { get; set; }
    public List<CommercialBatchDto> Batches { get; set; } = [];
    public decimal? UnitPrice { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal? Amount { get; set; }
    public Guid? CurrencyId { get; set; }
    public string CurrencySymbol { get; set; }
    public string CurrencyName { get; set; }
    public CommercialPriceSource? PriceSource { get; set; }
    public string PriceSourceReference { get; set; }
    /// <summary>Why the line cannot be priced; empty when it can.</summary>
    public string Problem { get; set; }
}

public class CommercialCurrencyTotalDto
{
    public Guid CurrencyId { get; set; }
    public string CurrencySymbol { get; set; }
    public string CurrencyName { get; set; }
    public decimal Amount { get; set; }
}

public class PendingPackingListDto
{
    public Guid Id { get; set; }
    public string Reference { get; set; }
    public Guid CustomerId { get; set; }
    public string CustomerName { get; set; }
    public string OrderCode { get; set; }
    public List<string> Departments { get; set; } = [];
    public DateTime CreatedAt { get; set; }
    public decimal TotalPacks { get; set; }
    public List<CommercialLineDto> Lines { get; set; } = [];
}

public class PendingCustomerDto
{
    public Guid CustomerId { get; set; }
    public string CustomerName { get; set; }
    public int PackingLists { get; set; }
}

/// <summary>The priced summary shown before consolidation ("Cost list").</summary>
public class CommercialTransactionPreviewDto
{
    public Guid CustomerId { get; set; }
    public string CustomerName { get; set; }
    public DateTime PricedAt { get; set; }
    public decimal TotalPacks { get; set; }
    public List<CommercialLineDto> Lines { get; set; } = [];
    public List<CommercialCurrencyTotalDto> Totals { get; set; } = [];
    public bool CanConsolidate { get; set; }
    public List<string> Problems { get; set; } = [];
}

public class CommercialTransactionSummaryDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public CommercialTransactionStatus Status { get; set; }
    public Guid CustomerId { get; set; }
    public string CustomerName { get; set; }
    /// <summary>The customer's address in Customer Management, where the PFI is sent.</summary>
    public string CustomerEmail { get; set; }
    public DateTime CreatedAt { get; set; }
    public string CreatedBy { get; set; }
    public DateTime PricedAt { get; set; }
    public int PackingListCount { get; set; }
    public decimal TotalPacks { get; set; }
    public List<CommercialCurrencyTotalDto> Totals { get; set; } = [];
    public int Version { get; set; }
    public string PfiCode { get; set; }
    public string InvoiceCode { get; set; }
    public DateTime? PfiSentAt { get; set; }
    public DateTime? DocumentsApprovedAt { get; set; }
    public int RevisionNumber { get; set; }
    public string CustomerPoNumber { get; set; }
    public DateTime? CustomerPoDate { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? RejectedAt { get; set; }
    public string RejectionReason { get; set; }
}

public class CommercialTransactionPackingListDto
{
    public Guid Id { get; set; }
    public string Reference { get; set; }
    public List<string> Departments { get; set; } = [];
    public decimal TotalPacks { get; set; }
    /// <summary>The list was cancelled or must be revised after consolidation; the transaction must be cancelled and redone.</summary>
    public bool Changed { get; set; }
    /// <summary>The list was edited and is not yet submitted and approved again, so it cannot be costed again.</summary>
    public bool AwaitingApproval { get; set; }
    /// <summary>Who prepared, checked and approved the packing list so far.</summary>
    public List<DOMAIN.Entities.Reviews.DocumentSignerDto> Signers { get; set; } = [];
}

public class CommercialTransactionDetailDto : CommercialTransactionSummaryDto
{
    public string Notes { get; set; }
    public string CustomerAddress { get; set; }
    public string CustomerPhone { get; set; }
    public DateTime? PfiGeneratedAt { get; set; }
    public string PfiGeneratedBy { get; set; }
    public DateTime? InvoiceGeneratedAt { get; set; }
    public string InvoiceGeneratedBy { get; set; }
    /// <summary>Who signed the PFI and the invoice so far: the person who made each, and the last to approve the documents.</summary>
    /// <summary>The customer's terms of payment, as the PFI and invoice print them.</summary>
    public string PaymentTerms { get; set; }
    public List<DOMAIN.Entities.Reviews.DocumentSignerDto> PfiSigners { get; set; } = [];
    public List<DOMAIN.Entities.Reviews.DocumentSignerDto> InvoiceSigners { get; set; } = [];
    public string PfiSentBy { get; set; }
    public string PfiSentTo { get; set; }
    /// <summary>The PFIs and invoices earlier recosts replaced, newest first.</summary>
    public List<CommercialTransactionRevisionDto> Revisions { get; set; } = [];
    public Guid? CustomerPoAttachmentId { get; set; }
    public string CustomerPoAttachmentName { get; set; }
    public string CustomerPoAttachmentLink { get; set; }
    public string CustomerPoNotes { get; set; }
    /// <summary>Files attached to the transaction, newest first: the PO to reconcile is chosen from these.</summary>
    public List<DOMAIN.Entities.Attachments.AttachmentDto> Attachments { get; set; } = [];
    public DateTime? CustomerPoReconciledAt { get; set; }
    public string CustomerPoReconciledBy { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string CancellationReason { get; set; }
    public List<CommercialTransactionPackingListDto> PackingLists { get; set; } = [];
    public List<CommercialLineDto> Lines { get; set; } = [];
}

/// <summary>Sending the approved PFI and packing lists to the customer. The invoice is never sent with them.</summary>
public class SendCommercialTransactionPfiRequest
{
    public int Version { get; set; }
    /// <summary>True emails both documents as PDFs to <see cref="Email"/>; false records that they were sent another way.</summary>
    public bool ByEmail { get; set; }
    public string Email { get; set; }
    /// <summary>A message for the email, or how the documents were sent.</summary>
    public string Message { get; set; }
}

/// <summary>Generating the PFI or the invoice, or costing again, against the version the user saw.</summary>
public class CommercialTransactionStepRequest
{
    public int Version { get; set; }
}

/// <summary>"Record PO": the customer's purchase order, reconciled line by line against the PFI.</summary>
public class RecordCustomerPoRequest
{
    public int Version { get; set; }
    public string CustomerPoNumber { get; set; }
    public DateTime CustomerPoDate { get; set; }
    /// <summary>The PO file, already attached to this transaction.</summary>
    public Guid AttachmentId { get; set; }
    public string Notes { get; set; }
    public List<CustomerPoLineRequest> Lines { get; set; } = [];
}

public class CustomerPoLineRequest
{
    public Guid LineId { get; set; }
    public decimal Packs { get; set; }
    public decimal UnitPrice { get; set; }
    public Guid CurrencyId { get; set; }
}

public class DecideCommercialTransactionRequest
{
    public int Version { get; set; }
    public string Comments { get; set; }
}
