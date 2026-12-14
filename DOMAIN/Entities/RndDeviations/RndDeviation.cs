using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndStabilityStudies;
using DOMAIN.Entities.RndTechnologyTransfers;
using DOMAIN.Entities.RndTrialBatches;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.RndDeviations;

/// <summary>Something that did not go to plan. The system raises one by itself when a recorded value misses its limit.</summary>
public class RndDeviation : BaseEntity
{
    public Guid RndProjectId { get; set; }
    public RndProject RndProject { get; set; }
    public Guid? RndTrialBatchId { get; set; }
    public RndTrialBatch RndTrialBatch { get; set; }
    public Guid? RndTrialStageId { get; set; }
    public RndTrialStage RndTrialStage { get; set; }
    public Guid? RndStabilityStudyId { get; set; }
    public RndStabilityStudy RndStabilityStudy { get; set; }
    public Guid? RndTechnologyTransferId { get; set; }
    public RndTechnologyTransfer RndTechnologyTransfer { get; set; }
    [StringLength(100)] public string Code { get; set; }
    public RndDeviationSource Source { get; set; }
    [StringLength(4000)] public string Description { get; set; }
    public RndDeviationStatus Status { get; set; }
    public RndDeviationSeverity? Severity { get; set; }
    public Guid RaisedById { get; set; }
    public User RaisedBy { get; set; }
    public DateTime RaisedAt { get; set; }
    [StringLength(4000)] public string RootCause { get; set; }
    [StringLength(4000)] public string Impact { get; set; }
    [StringLength(4000)] public string CorrectiveAction { get; set; }
    /// <summary>The batch can no longer support stability, registration or transfer.</summary>
    public bool LimitsToDevelopment { get; set; }
    public DateTime? AssessedAt { get; set; }
    public Guid? AssessedById { get; set; }
    public User AssessedBy { get; set; }
    public DateTime? ClosedAt { get; set; }
    public Guid? ClosedById { get; set; }
    public User ClosedBy { get; set; }
    [StringLength(2000)] public string ClosureNote { get; set; }
}

public enum RndDeviationSource { Manual = 0, LimitMissed = 1, WaitExceeded = 2, PullWindowMissed = 3, StabilityLimitMissed = 4, MaterialVariance = 5 }
public enum RndDeviationStatus { Open = 0, Assessed = 1, Closed = 2 }
public enum RndDeviationSeverity { Minor = 0, Major = 1, Critical = 2 }

public class RndDeviationDto
{
    public Guid Id { get; set; }
    public Guid RndProjectId { get; set; }
    public string ProjectCode { get; set; }
    public Guid? RndTrialBatchId { get; set; }
    public string BatchCode { get; set; }
    public Guid? RndTrialStageId { get; set; }
    public string StageName { get; set; }
    public Guid? RndStabilityStudyId { get; set; }
    public Guid? RndTechnologyTransferId { get; set; }
    public string Code { get; set; }
    public RndDeviationSource Source { get; set; }
    public string Description { get; set; }
    public RndDeviationStatus Status { get; set; }
    public RndDeviationSeverity? Severity { get; set; }
    public RndPersonDto RaisedBy { get; set; }
    public DateTime RaisedAt { get; set; }
    public string RootCause { get; set; }
    public string Impact { get; set; }
    public string CorrectiveAction { get; set; }
    public bool LimitsToDevelopment { get; set; }
    public DateTime? AssessedAt { get; set; }
    public RndPersonDto AssessedBy { get; set; }
    public DateTime? ClosedAt { get; set; }
    public RndPersonDto ClosedBy { get; set; }
    public string ClosureNote { get; set; }
}

public class RaiseRndDeviationRequest
{
    [Required] public Guid RndProjectId { get; set; }
    public Guid? RndTrialBatchId { get; set; }
    public Guid? RndTrialStageId { get; set; }
    public Guid? RndStabilityStudyId { get; set; }
    public Guid? RndTechnologyTransferId { get; set; }
    [Required, StringLength(4000)] public string Description { get; set; }
}

public class AssessRndDeviationRequest
{
    [Required] public RndDeviationSeverity? Severity { get; set; }
    [Required, StringLength(4000)] public string RootCause { get; set; }
    [Required, StringLength(4000)] public string Impact { get; set; }
    [Required, StringLength(4000)] public string CorrectiveAction { get; set; }
    public bool LimitsToDevelopment { get; set; }
}

public class CloseRndDeviationRequest
{
    [Required, StringLength(2000)] public string ClosureNote { get; set; }
    [Required] public string Password { get; set; }
}
