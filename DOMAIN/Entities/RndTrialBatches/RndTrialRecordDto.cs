using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.RndDeviations;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.RndMaterials;
using DOMAIN.Entities.RndTestRequests;
using SHARED;

namespace DOMAIN.Entities.RndTrialBatches;

/// <summary>A person named on a trial record. Carries no contact details.</summary>
public record RndPersonDto(Guid Id, string Name);

/// <summary>The whole record of one trial: what was planned, done, tested, decided and signed.</summary>
public class RndTrialRecordDto
{
    public Guid Id { get; set; }
    public Guid RndProjectId { get; set; }
    public string ProjectCode { get; set; }
    public string ProjectTitle { get; set; }
    public string BatchCode { get; set; }
    public RndTrialBatchScaleType ScaleType { get; set; }
    public RndTrialBatchStatus Status { get; set; }
    public decimal BatchSize { get; set; }
    public CollectionItemDto BatchSizeUoM { get; set; }
    /// <summary>Its store supplies the trial.</summary>
    public CollectionItemDto Department { get; set; }
    public DateTime? ManufacturingDate { get; set; }
    public Guid RndFormulationId { get; set; }
    /// <summary>The version fixed at the start, or the chosen version while the trial is planned.</summary>
    public int FormulaVersion { get; set; }
    public RndFormulationStatus FormulaStatus { get; set; }
    public string Observations { get; set; }
    public DateTime? StartedAt { get; set; }
    public RndPersonDto StartedBy { get; set; }
    public string HoldReason { get; set; }
    public bool DevelopmentUseOnly { get; set; }
    public string DevelopmentUseReason { get; set; }
    public RndTrialOutcome? Outcome { get; set; }
    public string Conclusion { get; set; }
    public decimal? ActualYield { get; set; }
    /// <summary>Actual yield as a percentage of the batch size.</summary>
    public decimal? YieldPercent { get; set; }
    public RndProductDisposition? ProductDisposition { get; set; }
    public string ProductDispositionNote { get; set; }
    public DateTime? EndedAt { get; set; }
    public RndPersonDto EndedBy { get; set; }
    public string AbortReason { get; set; }
    public DateTime? RecordReviewedAt { get; set; }
    public RndPersonDto RecordReviewedBy { get; set; }
    public string RecordReviewComment { get; set; }
    public RndTrialPurpose Purpose { get; set; }
    public Guid? ProcedureId { get; set; }
    public string ProcedureCode { get; set; }
    public string ProcedureTitle { get; set; }
    public int? ProcedureVersion { get; set; }
    public Guid? RndTechnologyTransferId { get; set; }
    public string TransferCode { get; set; }
    /// <summary>Pilot, exhibit, scale-up and validation batches: approved documents and full records are compulsory.</summary>
    public bool IsStrict { get; set; }
    public List<RndMaterialLotDto> Materials { get; set; } = [];
    public List<RndDeviationDto> Deviations { get; set; } = [];
    public List<RndTrialFormulaLineDto> Formula { get; set; } = [];
    public List<RndTrialStageDto> Stages { get; set; } = [];
    public List<RndTestRequestSummaryDto> TestRequests { get; set; } = [];
    public List<RndSignatureDto> Signatures { get; set; } = [];
    public List<RndEventDto> Events { get; set; } = [];
}

public class RndTrialFormulaLineDto
{
    public Guid Id { get; set; }
    public int Order { get; set; }
    public Guid MaterialId { get; set; }
    public string MaterialCode { get; set; }
    public string MaterialName { get; set; }
    public string MaterialType { get; set; }
    public string Grade { get; set; }
    public decimal BaseQuantity { get; set; }
    /// <summary>What this batch needs, worked out when the trial started. Empty when it cannot be worked out from the batch size.</summary>
    public decimal? PrescribedQuantity { get; set; }
    public string PrescribedUnit { get; set; }
    public string Unit { get; set; }
    public decimal? Percentage { get; set; }
    public string Function { get; set; }
    public decimal? OveragePercent { get; set; }
    public string OverageReason { get; set; }
}

public class RndTrialStageDto
{
    public Guid Id { get; set; }
    public int Number { get; set; }
    public string Name { get; set; }
    public string Instructions { get; set; }
    public bool NeedsRelease { get; set; }
    public RndTrialStageStatus Status { get; set; }
    public string AddedReason { get; set; }
    public Guid? RepeatsStageId { get; set; }
    public DateTime? StartedAt { get; set; }
    public RndPersonDto StartedBy { get; set; }
    public DateTime? FinishedAt { get; set; }
    public RndPersonDto FinishedBy { get; set; }
    public string Notes { get; set; }
    public string SkipReason { get; set; }
    /// <summary>What the procedure asks for at this stage.</summary>
    public RndProcedureStage Definition { get; set; }
    public List<RndStageEntryDto> Entries { get; set; } = [];
    /// <summary>What is still missing before the stage can be completed.</summary>
    public List<string> Outstanding { get; set; } = [];
}

public class RndStageEntryDto
{
    public Guid Id { get; set; }
    public int Number { get; set; }
    public RndStageEntryKind Kind { get; set; }
    public string Key { get; set; }
    public string Name { get; set; }
    public decimal? Value { get; set; }
    public string Unit { get; set; }
    public string Text { get; set; }
    public DateTime? ValidUntil { get; set; }
    public bool? WithinLimits { get; set; }
    public Guid? CorrectsId { get; set; }
    /// <summary>A later entry replaced this one.</summary>
    public bool IsCorrected { get; set; }
    public string CorrectionReason { get; set; }
    public string RecordedByName { get; set; }
    public DateTime RecordedAt { get; set; }
}

public class RecordRndStageEntryRequest
{
    public RndStageEntryKind Kind { get; set; }
    /// <summary>The key of the equipment or parameter. Empty for line clearance, yield and notes.</summary>
    [StringLength(50)] public string Key { get; set; }
    public decimal? Value { get; set; }
    /// <summary>The equipment number, a written observation, or what was cleared.</summary>
    [StringLength(4000)] public string Text { get; set; }
    /// <summary>The calibration date of measuring equipment.</summary>
    public DateTime? ValidUntil { get; set; }
    public Guid? CorrectsId { get; set; }
    [StringLength(2000)] public string CorrectionReason { get; set; }
}

public class ChooseRndTrialProcedureRequest
{
    [Required] public Guid ProcedureId { get; set; }
}

public class RndSignatureDto
{
    public Guid Id { get; set; }
    public Guid? RndTestRequestId { get; set; }
    public RndSignatureMeaning Meaning { get; set; }
    public string SignerName { get; set; }
    /// <summary>The signature the signer saved in their settings, for the printed record.</summary>
    public string Signature { get; set; }
    public DateTime SignedAt { get; set; }
}

public class RndEventDto
{
    public Guid Id { get; set; }
    public Guid? RndTrialStageId { get; set; }
    public Guid? RndTestRequestId { get; set; }
    public RndAction Action { get; set; }
    public string Detail { get; set; }
    public string Reason { get; set; }
    public string ActorName { get; set; }
    public DateTime OccurredAt { get; set; }
}

public class RndTrialStageRequest
{
    [Required, StringLength(255)] public string Name { get; set; }
    [StringLength(4000)] public string Instructions { get; set; }
    public bool NeedsRelease { get; set; }
}

public class PlanRndTrialRequest
{
    /// <summary>Every stage in order. Replaces the earlier plan.</summary>
    [Required] public List<RndTrialStageRequest> Stages { get; set; } = [];
}

public class AddRndTrialStageRequest : RndTrialStageRequest
{
    [Required, StringLength(2000)] public string Reason { get; set; }
    /// <summary>The rejected stage this one repeats. A repeat always needs a QC release and is done next.</summary>
    public Guid? RepeatsStageId { get; set; }
    /// <summary>The planned stage to put it before. Last when empty.</summary>
    public Guid? BeforeStageId { get; set; }
}

public class CompleteRndTrialStageRequest
{
    [Required, StringLength(8000)] public string Notes { get; set; }
}

public class RndTrialReasonRequest
{
    [Required, StringLength(2000)] public string Reason { get; set; }
}

public class EndRndTrialRequest
{
    [Required] public RndTrialOutcome? Outcome { get; set; }
    [Required, StringLength(4000)] public string Conclusion { get; set; }
    /// <summary>In the batch size unit. Required unless nothing was made.</summary>
    public decimal? ActualYield { get; set; }
    [Required] public RndProductDisposition? ProductDisposition { get; set; }
    [StringLength(2000)] public string ProductDispositionNote { get; set; }
    /// <summary>Why the stages still planned were not done. Required when there are any.</summary>
    [StringLength(2000)] public string RemainingStagesReason { get; set; }
    [Required] public string Password { get; set; }
}

public class AbortRndTrialRequest
{
    [Required, StringLength(2000)] public string Reason { get; set; }
    /// <summary>Required once the trial has started.</summary>
    public RndProductDisposition? ProductDisposition { get; set; }
    [StringLength(2000)] public string ProductDispositionNote { get; set; }
    [Required] public string Password { get; set; }
}

public class ReviewRndTrialRecordRequest
{
    [StringLength(2000)] public string Comment { get; set; }
    [Required] public string Password { get; set; }
}
