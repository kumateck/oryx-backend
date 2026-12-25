using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Attachments;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Charges;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Payments;
using DOMAIN.Entities.Procurement.Suppliers;
using DOMAIN.Entities.Shipments;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.PurchaseOrders;

public class BillingSheet : BaseEntity, IRequireApproval, IRejectable
{
    /// <summary>When its approval was rejected. Empty again once it is sent for approval.</summary>
    public DateTime? ApprovalRejectedAt { get; set; }
    [StringLength(1000)] public string Code { get; set; }
    [StringLength(1000)] public string BillOfLading { get; set; }
    public Guid? SupplierId { get; set; }
    public Supplier Supplier { get; set; }
    public Guid InvoiceId { get; set; }
    public ShipmentInvoice Invoice { get; set; }
    public DateTime ExpectedArrivalDate { get; set; }
    public DateTime FreeTimeExpiryDate { get; set; }
    [StringLength(100)] public string FreeTimeDuration { get; set; }
    public DateTime DemurrageStartDate { get; set; }
    public DateTime? DueDate { get; set; }
    public BillingSheetStatus Status { get; set; }

    //container information
    [StringLength(100)] public string ContainerNumber { get; set; }
    [StringLength(1000)] public string NumberOfPackages { get; set; }
    public Guid? ContainerPackageStyleId { get; set; }
    public PackageStyle ContainerPackageStyle { get; set; }
    [StringLength(1000)] public string PackageDescription { get; set; }
    public List<BillingSheetCharge> Charges { get; set; } = [];
    public List<BillingSheetApproval> Approvals { get; set; } = [];
    public bool Approved { get; set; }
}

public class BillingSheetCharge
{
    public Guid Id { get; set; }
    public Guid ChargeId { get; set; }
    public Charge Charge { get; set; }
    public Guid BillingSheetId { get; set; }
    public BillingSheet BillingSheet { get; set; }
    public bool Paid { get; set; }
    public Guid? CurrencyId { get; set; }
    public Currency Currency { get; set; }
    public decimal Amount { get; set; }
    public Guid? LastUpdatedById { get; set; }
    public User LastUpdatedBy { get; set; }
    public DateTime? LastUpdatedOn { get; set; }
    /// <summary>When it was added. Empty on charges older than this field.</summary>
    public DateTime? AddedAt { get; set; }
    /// <summary>Added after the billing sheet was approved: a top-up to the original consignment.</summary>
    public bool IsTopUp { get; set; }
    public List<Payment> Payments { get; set; } = [];
}

public class BillingSheetApproval : ResponsibleApprovalStage
{
    public Guid Id { get; set; }
    public Guid BillingSheetId { get; set; }
    public BillingSheet BillingSheet { get; set; }
    public Guid ApprovalId { get; set; }
    public Approval Approval { get; set; }
}


public enum BillingSheetStatus
{
    New,
    Pending,
    Paid
}

public class BillingSheetDto : WithAttachment
{
    public DateTime? ApprovalRejectedAt { get; set; }
    public string Code { get; set; }
    public string BillOfLading { get; set; }
    public SupplierDto Supplier { get; set; }
    public ShipmentInvoiceDto Invoice { get; set; }
    public DateTime ExpectedArrivalDate { get; set; }
    public BillingSheetStatus Status { get; set; }
    public DateTime FreeTimeExpiryDate { get; set; }
    public string FreeTimeDuration { get; set; }
    public DateTime DemurrageStartDate { get; set; }
    public DateTime? DueDate { get; set; }
    public bool Approved { get; set; }
    public List<PayableBalanceDto> Balances { get; set; } = [];
    public List<BillingSheetChargeDto> Charges { get; set; } = [];
    //container information
    public string ContainerNumber { get; set; }
    public string NumberOfPackages { get; set; }
    public string PackageDescription { get; set; }
    public PackageStyleDto ContainerPackageStyle { get; set; }
}

public class BillingSheetChargeDto
{
    public Guid Id { get; set; }
    public ChargeDto Charge { get; set; }
    public CurrencyDto Currency { get; set; }
    public decimal Amount { get; set; }
    public bool Paid { get; set; }
    public DateTime? AddedAt { get; set; }
    public bool IsTopUp { get; set; }
    public PaymentStatus? PaymentStatus { get; set; }
}
