using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndTechnologyTransfers;
using DOMAIN.Entities.Users;
using SHARED;

namespace DOMAIN.Entities.RndTrialBatches;

public class RndTrialBatch : BaseEntity
{
    public Guid RndProjectId { get; set; }
    public RndProject RndProject { get; set; }
    public Guid RndFormulationId { get; set; }
    public RndFormulation RndFormulation { get; set; }
    [StringLength(100)] public string BatchCode { get; set; }
    public RndTrialBatchScaleType ScaleType { get; set; }
    public decimal BatchSize { get; set; }
    public Guid? BatchSizeUoMId { get; set; }
    public UnitOfMeasure BatchSizeUoM { get; set; }
    public DateTime? ManufacturingDate { get; set; }
    public Guid? PerformedById { get; set; }
    public User PerformedBy { get; set; }
    public Guid? ProtocolFormId { get; set; }
    public Form ProtocolForm { get; set; }
    public RndTrialBatchStatus Status { get; set; }
    [StringLength(4000)] public string Observations { get; set; }
    public RndTrialPurpose Purpose { get; set; }
    /// <summary>The procedure version the stages came from. Empty when a lab trial was planned by hand.</summary>
    public Guid? ProcedureId { get; set; }
    public RndDocument Procedure { get; set; }
    /// <summary>Set for a batch made to show that Production can make the product.</summary>
    public Guid? RndTechnologyTransferId { get; set; }
    public RndTechnologyTransfer RndTechnologyTransfer { get; set; }

    /// <summary>The department whose warehouse supplies the trial. Its store answers the trial's stock requisitions.</summary>
    public Guid? DepartmentId { get; set; }
    public Department Department { get; set; }

    public DateTime? StartedAt { get; set; }
    public Guid? StartedById { get; set; }
    public User StartedBy { get; set; }
    /// <summary>The formulation version copied into <see cref="FormulaLines"/> when the trial started.</summary>
    public int? FormulaVersion { get; set; }
    [StringLength(2000)] public string HoldReason { get; set; }

    /// <summary>
    /// A sample missed a limit. The trial still teaches something, but it cannot support stability, registration or
    /// transfer. Set by a QC decision and never cleared.
    /// </summary>
    public bool DevelopmentUseOnly { get; set; }
    [StringLength(2000)] public string DevelopmentUseReason { get; set; }

    public RndTrialOutcome? Outcome { get; set; }
    [StringLength(4000)] public string Conclusion { get; set; }
    /// <summary>In the batch size unit.</summary>
    public decimal? ActualYield { get; set; }
    public RndProductDisposition? ProductDisposition { get; set; }
    [StringLength(2000)] public string ProductDispositionNote { get; set; }
    /// <summary>When R&amp;D ended the trial, or aborted it.</summary>
    public DateTime? EndedAt { get; set; }
    public Guid? EndedById { get; set; }
    public User EndedBy { get; set; }
    [StringLength(2000)] public string AbortReason { get; set; }

    public DateTime? RecordReviewedAt { get; set; }
    public Guid? RecordReviewedById { get; set; }
    public User RecordReviewedBy { get; set; }
    [StringLength(2000)] public string RecordReviewComment { get; set; }

    /// <summary>Only a lab-scale trial made to learn may use drafts and go without full material records.</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public bool IsStrict => ScaleType != RndTrialBatchScaleType.LabScale || Purpose != RndTrialPurpose.Trial;

    public List<RndTrialStage> Stages { get; set; } = [];
    public List<RndTrialFormulaLine> FormulaLines { get; set; } = [];
}

/// <summary>Why the batch is made. Scale-up and validation batches follow the strict rules whatever their size.</summary>
public enum RndTrialPurpose
{
    Trial = 0,
    ScaleUp = 1,
    Validation = 2,
}

public enum RndTrialOutcome
{
    MetObjective = 0,
    PartlyMetObjective = 1,
    DidNotMeetObjective = 2,
    Inconclusive = 3,
}

/// <summary>What happens to the product the trial made.</summary>
public enum RndProductDisposition
{
    Retained = 0,
    SentToStability = 1,
    UsedInTesting = 2,
    Destroyed = 3,
    NothingMade = 4,
    Other = 5,
}

public enum RndTrialBatchScaleType
{
    LabScale = 0,
    PilotScale = 1,
    ExhibitScale = 2,
}

public enum RndTrialBatchStatus
{
    Planned = 0,
    InProgress = 1,
    /// <summary>R&amp;D signed the end of the trial.</summary>
    Ended = 2,
    Aborted = 3,
    /// <summary>A sample that holds the trial has no QC decision yet.</summary>
    WaitingForQc = 4,
    OnHold = 5,
}

public class RndTrialBatchDto : BaseDto
{
    public Guid RndProjectId { get; set; }
    public Guid RndFormulationId { get; set; }
    public string BatchCode { get; set; }
    public RndTrialBatchScaleType ScaleType { get; set; }
    public decimal BatchSize { get; set; }
    public CollectionItemDto BatchSizeUoM { get; set; }
    public CollectionItemDto Department { get; set; }
    public DateTime? ManufacturingDate { get; set; }
    public UserDto PerformedBy { get; set; }
    public Guid? ProtocolFormId { get; set; }
    public RndTrialBatchStatus Status { get; set; }
    public string Observations { get; set; }
    public RndTrialPurpose Purpose { get; set; }
    public Guid? ProcedureId { get; set; }
    public Guid? RndTechnologyTransferId { get; set; }
    public bool DevelopmentUseOnly { get; set; }
    public RndTrialOutcome? Outcome { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public DateTime? RecordReviewedAt { get; set; }
}

public class RndTrialSummaryDto
{
    public Guid Id { get; set; }
    public string BatchCode { get; set; }
    public RndTrialBatchScaleType ScaleType { get; set; }
    public RndTrialPurpose Purpose { get; set; }
    public RndTrialBatchStatus Status { get; set; }
    public RndTrialOutcome? Outcome { get; set; }
    public bool DevelopmentUseOnly { get; set; }
    public DateTime? RecordReviewedAt { get; set; }
}

public class CreateRndTrialBatchRequest
{
    public Guid RndFormulationId { get; set; }
    public RndTrialBatchScaleType ScaleType { get; set; }
    public decimal BatchSize { get; set; }
    public Guid? BatchSizeUoMId { get; set; }
    public DateTime? ManufacturingDate { get; set; }
    public Guid? PerformedById { get; set; }
    public Guid? ProtocolFormId { get; set; }
    [StringLength(4000)] public string Observations { get; set; }
    public RndTrialPurpose Purpose { get; set; }
    public Guid? RndTechnologyTransferId { get; set; }
    /// <summary>The department whose warehouse supplies the trial.</summary>
    public Guid? DepartmentId { get; set; }
}

public class ChangeRndTrialDepartmentRequest
{
    [Required] public Guid DepartmentId { get; set; }
    /// <summary>Needed once the trial has started.</summary>
    [StringLength(2000)] public string Reason { get; set; }
}

/// <summary>A department with a store that can supply a trial.</summary>
public class RndTrialDepartmentDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public bool HasRawStore { get; set; }
    public bool HasPackagingStore { get; set; }
    /// <summary>This department makes the project's product.</summary>
    public bool MakesProduct { get; set; }
}
