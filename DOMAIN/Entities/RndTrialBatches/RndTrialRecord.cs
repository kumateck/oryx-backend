using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.RndTrialBatches;

/// <summary>One line of the formula as it stood when the trial started. Never follows later changes.</summary>
public class RndTrialFormulaLine
{
    public Guid Id { get; set; }
    public Guid RndTrialBatchId { get; set; }
    public RndTrialBatch RndTrialBatch { get; set; }
    public int Order { get; set; }
    public Guid MaterialId { get; set; }
    public Material Material { get; set; }
    [StringLength(100)] public string MaterialCode { get; set; }
    [StringLength(1000)] public string MaterialName { get; set; }
    [StringLength(255)] public string MaterialType { get; set; }
    [StringLength(255)] public string Grade { get; set; }
    public decimal BaseQuantity { get; set; }
    /// <summary>What this batch needs, worked out when the trial started. Empty when it cannot be worked out from the batch size.</summary>
    public decimal? PrescribedQuantity { get; set; }
    [StringLength(100)] public string PrescribedUnit { get; set; }
    [StringLength(100)] public string Unit { get; set; }
    public decimal? Percentage { get; set; }
    [StringLength(255)] public string Function { get; set; }
    public decimal? OveragePercent { get; set; }
    [StringLength(2000)] public string OverageReason { get; set; }
}

public enum RndTrialStageStatus
{
    Planned = 0,
    Running = 1,
    Completed = 2,
    Skipped = 3,
    /// <summary>QC rejected the stage's sample. The trial cannot go past it until the stage is repeated.</summary>
    Rejected = 4,
    /// <summary>The trial was aborted while this stage was planned or running.</summary>
    Stopped = 5,
}

public class RndTrialStage : BaseEntity
{
    public Guid RndTrialBatchId { get; set; }
    public RndTrialBatch RndTrialBatch { get; set; }
    public int Number { get; set; }
    [StringLength(255)] public string Name { get; set; }
    [StringLength(4000)] public string Instructions { get; set; }
    /// <summary>The stage cannot be completed until QC releases a sample taken from it.</summary>
    public bool NeedsRelease { get; set; }
    /// <summary>The procedure stage this came from, fixed here as JSON. Empty for a stage planned by hand.</summary>
    public string DefinitionJson { get; set; }
    public List<RndStageEntry> Entries { get; set; } = [];
    public RndTrialStageStatus Status { get; set; }
    /// <summary>Why the stage was added after the trial started. Empty for a planned stage.</summary>
    [StringLength(2000)] public string AddedReason { get; set; }
    public Guid? RepeatsStageId { get; set; }
    public RndTrialStage RepeatsStage { get; set; }
    public DateTime? StartedAt { get; set; }
    public Guid? StartedById { get; set; }
    public User StartedBy { get; set; }
    /// <summary>When the stage was completed, skipped, rejected or stopped.</summary>
    public DateTime? FinishedAt { get; set; }
    public Guid? FinishedById { get; set; }
    public User FinishedBy { get; set; }
    /// <summary>What was done and seen. Written when the stage is completed.</summary>
    [StringLength(8000)] public string Notes { get; set; }
    [StringLength(2000)] public string SkipReason { get; set; }
}

/// <summary>Who did what in R&amp;D and when. Rows are only ever added; the database refuses updates and deletes.</summary>
public class RndEvent
{
    public Guid Id { get; set; }
    public Guid RndProjectId { get; set; }
    public RndProject RndProject { get; set; }
    public RndSubject Subject { get; set; }
    /// <summary>The document, study, deviation, transfer, method or draft it is about. Empty for a trial or project event.</summary>
    public Guid? SubjectId { get; set; }
    public Guid? RndTrialBatchId { get; set; }
    public RndTrialBatch RndTrialBatch { get; set; }
    public Guid? RndTrialStageId { get; set; }
    public Guid? RndTestRequestId { get; set; }
    public RndAction Action { get; set; }
    [StringLength(2000)] public string Detail { get; set; }
    [StringLength(2000)] public string Reason { get; set; }
    public Guid ActorId { get; set; }
    public User Actor { get; set; }
    [StringLength(500)] public string ActorName { get; set; }
    public DateTime OccurredAt { get; set; }
}

public enum RndAction
{
    Planned = 0,
    Started = 1,
    StageAdded = 2,
    StageStarted = 3,
    StageCompleted = 4,
    StageSkipped = 5,
    StageRejected = 6,
    Held = 7,
    Resumed = 8,
    Ended = 9,
    Aborted = 10,
    RecordReviewed = 11,
    TestRequested = 12,
    TestCancelled = 13,
    SampleCollected = 14,
    SampleReceived = 15,
    ResultRecorded = 16,
    ResultCorrected = 17,
    ResultsSubmitted = 18,
    ResultsSentBack = 19,
    TestReleased = 20,
    TestReleasedForDevelopment = 21,
    TestRejected = 22,
    StageEntryRecorded = 23,
    StageEntryCorrected = 24,
    StageChecked = 25,
    MaterialRequested = 26,
    MaterialIssued = 27,
    MaterialRefused = 28,
    MaterialCancelled = 29,
    MaterialWeighed = 30,
    MaterialWeighingChecked = 31,
    MaterialReconciled = 32,
    ProcedureChosen = 33,
    DeviationRaised = 34,
    DeviationAssessed = 35,
    DeviationClosed = 36,
    DocumentCreated = 37,
    DocumentSaved = 38,
    DocumentSubmitted = 39,
    DocumentSentBack = 40,
    DocumentReviewed = 41,
    DocumentApproved = 42,
    DocumentWithdrawn = 43,
    ProjectStatusChanged = 44,
    ProjectChanged = 45,
    StudyStarted = 46,
    SamplePulled = 47,
    PullMissed = 48,
    StudyClosed = 49,
    TransferCreated = 50,
    TransferStarted = 51,
    TransferCompleted = 52,
    TransferCancelled = 53,
    DraftProductionApproved = 54,
    DraftReleased = 55,
    DraftRejected = 56,
    MethodChanged = 57,
    MethodResultRecorded = 58,
    MethodValidated = 59,
    DepartmentChanged = 60,
}

public enum RndSubject
{
    Trial = 0,
    Project = 1,
    Document = 2,
    Deviation = 3,
    Study = 4,
    Transfer = 5,
    ProductionDraft = 6,
    Method = 7,
}

public enum RndSignatureMeaning
{
    TrialEnded = 0,
    TrialAborted = 1,
    TrialRecordReviewed = 2,
    TestReleased = 3,
    TestReleasedForDevelopment = 4,
    TestRejected = 5,
    StageChecked = 6,
    WeighingChecked = 7,
    DocumentReviewed = 8,
    DocumentApproved = 9,
    DeviationClosed = 10,
    StudyClosed = 11,
    TransferCompleted = 12,
    ProductionApproved = 13,
    QualityApproved = 14,
    DraftRejected = 15,
    MethodValidated = 16,
}

/// <summary>What was recorded at a stage. Rows are only ever added; a correction is a new row that names the old one.</summary>
public class RndStageEntry
{
    public Guid Id { get; set; }
    public Guid RndTrialStageId { get; set; }
    public RndTrialStage RndTrialStage { get; set; }
    public int Number { get; set; }
    public RndStageEntryKind Kind { get; set; }
    /// <summary>The equipment, parameter or calculation in the procedure stage.</summary>
    [StringLength(50)] public string Key { get; set; }
    [StringLength(255)] public string Name { get; set; }
    public decimal? Value { get; set; }
    [StringLength(50)] public string Unit { get; set; }
    [StringLength(4000)] public string Text { get; set; }
    public DateTime? ValidUntil { get; set; }
    /// <summary>Empty when the procedure sets no limit.</summary>
    public bool? WithinLimits { get; set; }
    public Guid? CorrectsId { get; set; }
    public RndStageEntry Corrects { get; set; }
    [StringLength(2000)] public string CorrectionReason { get; set; }
    public Guid RecordedById { get; set; }
    public User RecordedBy { get; set; }
    [StringLength(500)] public string RecordedByName { get; set; }
    public DateTime RecordedAt { get; set; }
}

public enum RndStageEntryKind
{
    LineClearance = 0,
    Equipment = 1,
    Parameter = 2,
    Yield = 3,
    /// <summary>Added by the server when the stage is completed.</summary>
    Calculation = 4,
    /// <summary>The second person's signed check of everything recorded before it.</summary>
    Check = 5,
    Note = 6,
}

/// <summary>
/// An electronic signature, given with the signer's password. It keeps a copy of exactly what was signed, so the
/// signature cannot be read against later content. Rows are only ever added; the database refuses updates and deletes.
/// </summary>
public class RndSignature
{
    public Guid Id { get; set; }
    public Guid RndProjectId { get; set; }
    public RndProject RndProject { get; set; }
    public RndSubject Subject { get; set; }
    public Guid? SubjectId { get; set; }
    public Guid? RndTrialBatchId { get; set; }
    public RndTrialBatch RndTrialBatch { get; set; }
    public Guid? RndTestRequestId { get; set; }
    public RndTestRequest RndTestRequest { get; set; }
    public RndSignatureMeaning Meaning { get; set; }
    public Guid SignedById { get; set; }
    public User SignedBy { get; set; }
    /// <summary>The signer's name as printed at the time of signing.</summary>
    [StringLength(500)] public string SignerName { get; set; }
    public DateTime SignedAt { get; set; }
    public string SignedContent { get; set; }
    /// <summary>SHA-256 of <see cref="SignedContent"/>.</summary>
    [StringLength(64)] public string ContentHash { get; set; }
}
