using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.RndTrialBatches;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.Requisitions;

public class Requisition : BaseEntity, IRequireApproval, IRejectable
{
    /// <summary>When its approval was rejected. Empty again once it is sent for approval.</summary>
    public DateTime? ApprovalRejectedAt { get; set; }
    [StringLength(255)] public string Code { get; set; }
    public Guid RequestedById { get; set; }
    public User RequestedBy { get; set; }
    public Guid DepartmentId { get; set; }
    public Department Department { get; set; }
    public RequisitionType RequisitionType { get; set; }
    public RequestStatus Status { get; set; }
    [StringLength(1000)] public string Comments { get; set; }
    public DateTime? ExpectedDelivery { get; set; }
    public Guid? ProductionScheduleProductId { get; set; }
    public ProductionScheduleProduct ProductionScheduleProduct { get; set; }
    public Guid? ProductionActivityStepId { get; set; }
    public ProductionActivityStep ProductionActivityStep { get; set; }
    public Guid? RndTrialBatchId { get; set; }
    public RndTrialBatch RndTrialBatch { get; set; }
    public List<RequisitionApproval> Approvals { get; set; }
    public List<RequisitionItem> Items { get; set; }
    public bool Approved { get; set; }
    public int ContentRevision { get; set; }
}

public class RequisitionItem : BaseEntity
{
    public Guid? RetiredByRepairId { get; set; }
    public Guid RequisitionId { get; set; }
    public Requisition Requisition { get; set; }
    public Guid MaterialId { get; set; }
    public Material Material { get; set; }
    public Guid? UoMId { get; set; }
    public UnitOfMeasure UoM { get; set; }
    public decimal Quantity { get; set; }
    public decimal QuantityReceived { get; set; }
    public RequestStatus Status { get; set; }
    /// <summary>
    /// What the store will hand over for a packaging line when it differs from <see cref="Quantity"/>: packs are
    /// issued whole, so a line may be issued over or under the requirement. Null means exactly as requested.
    /// </summary>
    public decimal? IssuedQuantity { get; set; }
    /// <summary>Why the issued quantity differs from the requirement. Required whenever <see cref="IssuedQuantity"/> is set.</summary>
    [StringLength(500)] public string IssueAdjustmentReason { get; set; }
    public Guid? IssueAdjustedById { get; set; }
    public User IssueAdjustedBy { get; set; }
    public DateTime? IssueAdjustedAt { get; set; }
}

public class RequisitionApproval : ResponsibleApprovalStage
{
    /// <summary>Decisions authorize this document revision only. Earlier rows remain as history.</summary>
    public int ContentRevision { get; set; }
    public Guid Id { get; set; }
    public Guid RequisitionId { get; set; }
    public Requisition Requisition { get; set; }
    public Guid ApprovalId { get; set; }
    public Approval Approval { get; set; }
}

public enum RequestStatus
{
    New,
    Pending,
    Sourced,
    Completed,
    Rejected
}

public enum RequisitionType
{
    Stock,
    Purchase,
    Trial
}
