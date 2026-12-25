using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Products;

namespace DOMAIN.Entities.Customers;

public class CustomerQuotation : BaseEntity, IRequireApproval
{
    public Guid CustomerId { get; set; }
    public Customer Customer { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    [Required, StringLength(100)] public string Code { get; set; }
    public CustomerQuotationStatus Status { get; set; }
    public DateTime ValidUntil { get; set; }
    public bool Approved { get; set; }
    public List<CustomerQuotationItem> Items { get; set; } = [];
    public List<CustomerQuotationApproval> Approvals { get; set; } = [];

    /// <summary>For an amendment: the quotation made into the customer order it changes. Null on an ordinary quotation.</summary>
    public Guid? AmendsQuotationId { get; set; }
    public CustomerQuotation AmendsQuotation { get; set; }
    /// <summary>0 for the original quotation; 1, 2, ... for its amendments in order.</summary>
    public int Revision { get; set; }
    [StringLength(500)] public string AmendmentReason { get; set; }
    /// <summary>When the approved amendment changed the customer order.</summary>
    public DateTime? AmendmentAppliedAt { get; set; }
    /// <summary>When a later approved amendment replaced this revision on the customer order.</summary>
    public DateTime? SupersededAt { get; set; }

    // The CRM quotation of the Final Finished Goods Processes document.
    public DateTime? QuotationDate { get; set; }
    public DateTime? RequiredDeliveryDate { get; set; }
    [StringLength(2000)] public string Notes { get; set; }
    /// <summary>On hold: no action until it is released. Holding and releasing each take a note, kept in Holds.</summary>
    public bool OnHold { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public Guid? SubmittedById { get; set; }
    public List<CustomerQuotationHold> Holds { get; set; } = [];
}

/// <summary>One hold or release of a quotation, with its note.</summary>
public class CustomerQuotationHold
{
    public Guid Id { get; set; }
    public Guid CustomerQuotationId { get; set; }
    public bool Held { get; set; }
    [StringLength(1000)] public string Note { get; set; }
    public Guid ById { get; set; }
    public DateTime At { get; set; }
}

/// <summary>
/// The customer's changed order: every line it should now have, with quantities in packs. A product left out is
/// removed from the order. A price left empty keeps the order line's price, or resolves as on a new quotation.
/// </summary>
public class AmendCustomerQuotationRequest
{
    public string Reason { get; set; }
    public DateTime ValidUntil { get; set; }
    public List<CreateCustomerQuotationItemRequest> Items { get; set; } = [];
}

public class CustomerQuotationRevisionDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public int Revision { get; set; }
    public CustomerQuotationStatus Status { get; set; }
    public bool Approved { get; set; }
    public string AmendmentReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? AmendmentAppliedAt { get; set; }
    public DateTime? SupersededAt { get; set; }
}

public class CustomerQuotationItem : BaseEntity
{
    public Guid CustomerQuotationId { get; set; }
    public CustomerQuotation CustomerQuotation { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; }
    public int Quantity { get; set; }
    public Guid ProductPackingId { get; set; }
    public ProductPacking ProductPacking { get; set; }
    public decimal UnitPrice { get; set; }
    public Guid? PriceListRevisionId { get; set; }
    public decimal DiscountPercent { get; set; }
    /// <summary>Shippers and loose packs as entered; Quantity is their total in packs.</summary>
    public int? Shippers { get; set; }
    public int? Loose { get; set; }
    public decimal TotalValue => Quantity * UnitPrice * (1 - DiscountPercent / 100m);
}

public class CustomerQuotationApproval : ResponsibleApprovalStage
{
    public Guid Id { get; set; }
    public Guid CustomerQuotationId { get; set; }
    public CustomerQuotation CustomerQuotation { get; set; }
    public Guid ApprovalId { get; set; }
    public Approval Approval { get; set; }
}

public enum CustomerQuotationStatus
{
    Draft = 0,
    Sent = 1,
    Accepted = 2,
    Rejected = 3,
    Expired = 4,
    ConvertedToOrder = 5,
}
