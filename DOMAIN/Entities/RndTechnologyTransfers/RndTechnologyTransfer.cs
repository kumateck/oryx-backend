using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.BillOfMaterials;
using DOMAIN.Entities.BillOfMaterials.Request;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndTrialBatches;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.RndTechnologyTransfers;

/// <summary>
/// Moving a formula and its procedure from R&amp;D to Production. It is judged on an approved protocol and an approved
/// report, and ends in drafts. It never changes live production data itself.
/// </summary>
public class RndTechnologyTransfer : BaseEntity
{
    public Guid RndProjectId { get; set; }
    public RndProject RndProject { get; set; }
    public Guid RndFormulationId { get; set; }
    public RndFormulation RndFormulation { get; set; }
    public Guid ProcedureId { get; set; }
    public RndDocument Procedure { get; set; }
    [StringLength(100)] public string Code { get; set; }
    public RndTechnologyTransferStatus Status { get; set; }
    public DateTime? ExecutionStartedAt { get; set; }
    public Guid? ExecutionStartedById { get; set; }
    public User ExecutionStartedBy { get; set; }
    public DateTime? CompletedAt { get; set; }
    public Guid? CompletedById { get; set; }
    public User CompletedBy { get; set; }
    [StringLength(2000)] public string CancelReason { get; set; }
    public List<RndProductionDraft> Drafts { get; set; } = [];
}

public enum RndTechnologyTransferStatus
{
    /// <summary>The protocol, with its gap and risk assessment, is being written and approved.</summary>
    Preparing = 0,
    /// <summary>Transfer batches are being made.</summary>
    InProgress = 1,
    Completed = 2,
    Cancelled = 3,
}

/// <summary>What a completed transfer hands over. Nothing changes in Production until Production and Quality have signed.</summary>
public class RndProductionDraft : BaseEntity
{
    public Guid RndTechnologyTransferId { get; set; }
    public RndTechnologyTransfer RndTechnologyTransfer { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; }
    public RndProductionDraftKind Kind { get; set; }
    public RndProductionDraftStatus Status { get; set; }
    public string ContentJson { get; set; }
    [StringLength(64)] public string ContentHash { get; set; }
    public DateTime? ProductionApprovedAt { get; set; }
    public Guid? ProductionApprovedById { get; set; }
    public User ProductionApprovedBy { get; set; }
    public DateTime? QualityApprovedAt { get; set; }
    public Guid? QualityApprovedById { get; set; }
    public User QualityApprovedBy { get; set; }
    public DateTime? RejectedAt { get; set; }
    public Guid? RejectedById { get; set; }
    public User RejectedBy { get; set; }
    [StringLength(2000)] public string RejectReason { get; set; }
    /// <summary>The live bill of materials made from this draft.</summary>
    public Guid? BillOfMaterialId { get; set; }
    public BillOfMaterial BillOfMaterial { get; set; }
}

public enum RndProductionDraftKind { BillOfMaterials = 0, Procedure = 1 }

public enum RndProductionDraftStatus
{
    WaitingForProduction = 0,
    WaitingForQuality = 1,
    Released = 2,
    Rejected = 3,
    /// <summary>A later transfer released a newer one.</summary>
    Superseded = 4,
}

public class RndTechnologyTransferSummaryDto
{
    public Guid Id { get; set; }
    public Guid RndProjectId { get; set; }
    public string Code { get; set; }
    public RndTechnologyTransferStatus Status { get; set; }
    public Guid RndFormulationId { get; set; }
    public int FormulaVersion { get; set; }
    public Guid ProcedureId { get; set; }
    public string ProcedureTitle { get; set; }
    public int ProcedureVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ExecutionStartedAt { get; set; }
    public RndPersonDto ExecutionStartedBy { get; set; }
    public DateTime? CompletedAt { get; set; }
    public RndPersonDto CompletedBy { get; set; }
    public string CancelReason { get; set; }
}

public class RndTechnologyTransferDto : RndTechnologyTransferSummaryDto
{
    public List<RndDocumentSummaryDto> Documents { get; set; } = [];
    public List<RndTrialSummaryDto> Trials { get; set; } = [];
    public List<RndProductionDraftSummaryDto> Drafts { get; set; } = [];
    /// <summary>What still has to be done before the next step is allowed.</summary>
    public List<string> Outstanding { get; set; } = [];
    public List<RndSignatureDto> Signatures { get; set; } = [];
    public List<RndEventDto> Events { get; set; } = [];
}

public class RndProductionDraftSummaryDto
{
    public Guid Id { get; set; }
    public Guid RndTechnologyTransferId { get; set; }
    public string TransferCode { get; set; }
    public string ProjectTitle { get; set; }
    public Guid ProductId { get; set; }
    public string ProductName { get; set; }
    public string ProductCode { get; set; }
    public RndProductionDraftKind Kind { get; set; }
    public RndProductionDraftStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ProductionApprovedAt { get; set; }
    public RndPersonDto ProductionApprovedBy { get; set; }
    public DateTime? QualityApprovedAt { get; set; }
    public RndPersonDto QualityApprovedBy { get; set; }
    public DateTime? RejectedAt { get; set; }
    public RndPersonDto RejectedBy { get; set; }
    public string RejectReason { get; set; }
    public Guid? BillOfMaterialId { get; set; }
}

public class RndProductionDraftDto : RndProductionDraftSummaryDto
{
    public List<RndDraftBomLineDto> BillOfMaterials { get; set; } = [];
    /// <summary>The lines of the product's present bill of materials, to compare with.</summary>
    public List<RndDraftBomLineDto> CurrentBillOfMaterials { get; set; } = [];
    public RndProcedureContent Procedure { get; set; }
    public List<RndSignatureDto> Signatures { get; set; } = [];
}

public class RndDraftBomLineDto
{
    public int Order { get; set; }
    public Guid MaterialId { get; set; }
    public string MaterialCode { get; set; }
    public string MaterialName { get; set; }
    public string Grade { get; set; }
    public decimal BaseQuantity { get; set; }
    public decimal PrescribedQuantity { get; set; }
    public string Unit { get; set; }
    /// <summary>Packaging is shown to the approvers but is not released with the bill of materials. It belongs to the product's packaging.</summary>
    public bool IsPackaging { get; set; }
}

/// <summary>What a bill of materials draft stores and Production signs.</summary>
public class RndDraftBomContent
{
    public List<RndDraftBomLineDto> Lines { get; set; } = [];
    public CreateBillOfMaterialRequest Request { get; set; }
    public string MasterFormulaNumber { get; set; }
    public int FormulaVersion { get; set; }
}

public class CreateRndTechnologyTransferRequest
{
    [Required] public Guid RndFormulationId { get; set; }
    [Required] public Guid ProcedureId { get; set; }
}

public class RejectRndProductionDraftRequest
{
    [Required, StringLength(2000)] public string Reason { get; set; }
    [Required] public string Password { get; set; }
}
