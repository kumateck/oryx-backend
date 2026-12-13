using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using SHARED;

namespace DOMAIN.Entities.Approvals;

public class Approval : BaseEntity
{
    [StringLength(100)] public string ItemType { get; set; }
    public TimeSpan EscalationDuration { get; set; }
    public List<ApprovalStage> ApprovalStages { get; set; }
}

public class ApprovalStage : CurrentApprovalStage
{
    public Guid Id { get; set; }
    public Guid ApprovalId { get; set; }
    public Approval Approval { get; set; }
    public int Order { get; set; }
    public bool Required { get; set; }
}

public class CurrentApprovalStage
{
    public Guid? UserId { get; set; }
    public User User { get; set; }
    public Guid? RoleId { get; set; }
    public Role Role { get; set; }
}

public class ResponsibleApprovalStage : CurrentApprovalStage
{
    public bool Required { get; set; }
    public int Order { get; set; }
    public DateTime? StageStartTime { get; set; }
    public ApprovalStatus Status { get; set; }
    public DateTime? ApprovalTime { get; set; }
    public Guid? ApprovedById { get; set; }
    public User ApprovedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ActivatedAt { get; set; }
    [StringLength(1000)] public string Comments { get; set; }
}

public enum ApprovalStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2
}
public class ApprovalEntity
{
    public int? ContentRevision { get; set; }
    public Guid Id { get; set; }
    /// <summary>The record whose page shows this one, when it has no page of its own.</summary>
    public Guid? ParentId { get; set; }
    public Guid? SupplierId { get; set; }
    public string Code { get; set; }
    public string ModelType { get; set; }
    public DepartmentDto Department { get; set; }
    public List<ApprovalLog> ApprovalLogs { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? MaterialBatchId { get; set; }
    public Guid? BatchManufacturingRecordId { get; set; }
    public Guid? ProductionActivityStepId { get; set; }
    /// <summary>The production batch a stock requisition was raised for, so approvers see it in the queue.</summary>
    public string BatchNumber { get; set; }
    /// <summary>The product of that production batch.</summary>
    public string ProductName { get; set; }
    public string ProductCode { get; set; }
    public int? ProductStage { get; set; }
    public string MaterialName { get; set; }
    public string MaterialCode { get; set; }
    public UserDto RequestedBy { get; set; }
    /// <summary>Set when the caller sees this only because its approver delegated to them: whose approval it is.</summary>
    public CollectionItemDto OnBehalfOf { get; set; }
}

/// <summary>Why a document is marked rejected. Everything is empty when it is not.</summary>
public class ApprovalRejectionDto
{
    public DateTime? RejectedAt { get; set; }
    public string RejectedBy { get; set; }
    public string Reason { get; set; }
    /// <summary>Whether the caller may send it for approval again.</summary>
    public bool CanResubmit { get; set; }
}

public class ResubmitForApprovalRequest
{
    [StringLength(900)] public string Comments { get; set; }
}

public class ApprovalRequestBody
{
    public int? ContentRevision { get; set; }
    public string Comments { get; set; }
    public DOMAIN.Entities.Forms.ResponseRejectionOutcome? ResponseRejectionOutcome { get; set; }
}


public class ApprovalLog
{
    public CollectionItemDto User { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public ApprovalStatus Status { get; set; }
    public string Comments { get; set; }
}

public class CreateApprovalLog
{
    public string Comments { get; set; }
    public Guid ModelId { get; set; }
    public ApprovalStatus Status { get; set; }
    public Guid UserId { get; set; }
}
public class ApprovalActionLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ModelId { get; set; }
    public Guid? UserId { get; set; }
    public User User { get; set; }
    public ApprovalStatus Status { get; set; }
    [StringLength(1000)] public string Comments { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
