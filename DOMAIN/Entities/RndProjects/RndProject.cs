using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Attachments;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.RndTechnologyTransfers;
using DOMAIN.Entities.Users;
using SHARED;

namespace DOMAIN.Entities.RndProjects;

public class RndProject : BaseEntity, IRequireApproval, IRejectable
{
    /// <summary>When its approval was rejected. Empty again once it is sent for approval.</summary>
    public DateTime? ApprovalRejectedAt { get; set; }
    [StringLength(100)] public string Code { get; set; }
    public Guid? ProductId { get; set; }
    public Product Product { get; set; }
    [StringLength(1000)] public string Title { get; set; }
    [StringLength(4000)] public string Objective { get; set; }
    /// <summary>The R&amp;D department, at a site that has one. Materials follow the department chosen on each trial, not this.</summary>
    public Guid? DepartmentId { get; set; }
    public Department Department { get; set; }
    public Guid RequestedById { get; set; }
    public User RequestedBy { get; set; }
    public RndProjectStatus Status { get; set; }
    public RndProjectPurpose Purpose { get; set; }
    /// <summary>The department that asked for the work.</summary>
    public Guid? RequestingDepartmentId { get; set; }
    public Department RequestingDepartment { get; set; }
    /// <summary>The product as it was when development began: what a redevelopment is compared with. Never changed.</summary>
    public string BaselineJson { get; set; }
    public DateTime? BaselineAt { get; set; }
    /// <summary>Where an on-hold project goes back to.</summary>
    public RndProjectStatus? StatusBeforeHold { get; set; }
    [StringLength(2000)] public string StatusReason { get; set; }
    public DateTime? TargetLaunchDate { get; set; }
    public Guid? QtppFormId { get; set; }
    public Form QtppForm { get; set; }
    public Guid? AttachmentId { get; set; }
    public Attachment Attachment { get; set; }
    public bool Approved { get; set; }
    public List<RndProjectApprovals> Approvals { get; set; } = [];
}

public enum RndProjectStatus
{
    Intake = 0,
    FeasibilityReview = 1,
    InDevelopment = 2,
    TechnologyTransfer = 3,
    Completed = 4,
    OnHold = 5,
    Cancelled = 6,
}

public enum RndProjectPurpose
{
    NewProduct = 0,
    Redevelopment = 1,
}

public class RndProjectBaseline
{
    public string ProductCode { get; set; }
    public string ProductName { get; set; }
    public string GenericName { get; set; }
    public string MasterFormulaNumber { get; set; }
    public int? BillOfMaterialsVersion { get; set; }
    public List<RndDraftBomLineDto> Lines { get; set; } = [];
}

public class RndProjectApprovals : ResponsibleApprovalStage
{
    public Guid Id { get; set; }
    public Guid RndProjectId { get; set; }
    public RndProject RndProject { get; set; }
    public Guid ApprovalId { get; set; }
    public Approval Approval { get; set; }
}

public class RndProjectDto : BaseDto
{
    public DateTime? ApprovalRejectedAt { get; set; }
    public string Code { get; set; }
    public CollectionItemDto Product { get; set; }
    public string Title { get; set; }
    public string Objective { get; set; }
    public CollectionItemDto Department { get; set; }
    public UserDto RequestedBy { get; set; }
    public RndProjectStatus Status { get; set; }
    public DateTime? TargetLaunchDate { get; set; }
    public Guid? QtppFormId { get; set; }
    public Guid? AttachmentId { get; set; }
    public bool Approved { get; set; }
    public RndProjectPurpose Purpose { get; set; }
    public CollectionItemDto RequestingDepartment { get; set; }
    public RndProjectBaseline Baseline { get; set; }
    public DateTime? BaselineAt { get; set; }
    public RndProjectStatus? StatusBeforeHold { get; set; }
    public string StatusReason { get; set; }
}

public class LinkRndProjectProductRequest
{
    [Required] public Guid ProductId { get; set; }
}

public class CreateRndProjectRequest
{
    public Guid? ProductId { get; set; }
    [StringLength(1000)] public string Title { get; set; }
    [StringLength(4000)] public string Objective { get; set; }
    public DateTime? TargetLaunchDate { get; set; }
    public Guid? QtppFormId { get; set; }
    public Guid? AttachmentId { get; set; }
    public RndProjectPurpose Purpose { get; set; }
    public Guid? RequestingDepartmentId { get; set; }
}

public class UpdateRndProjectRequest
{
    public Guid? ProductId { get; set; }
    [StringLength(1000)] public string Title { get; set; }
    [StringLength(4000)] public string Objective { get; set; }
    public DateTime? TargetLaunchDate { get; set; }
    public Guid? QtppFormId { get; set; }
    public Guid? AttachmentId { get; set; }
    public RndProjectPurpose Purpose { get; set; }
    public Guid? RequestingDepartmentId { get; set; }
}

public class UpdateRndProjectStatusRequest
{
    public RndProjectStatus Status { get; set; }
    public string Comments { get; set; }
}
