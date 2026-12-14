using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.RndTrialBatches;

namespace DOMAIN.Entities.RndTestRequests;

public class RndTestRequestSummaryDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public string ArNumber { get; set; }
    public Guid RndProjectId { get; set; }
    public string ProjectTitle { get; set; }
    public Guid RndTrialBatchId { get; set; }
    public string BatchCode { get; set; }
    public RndTrialBatchScaleType ScaleType { get; set; }
    public Guid? RndTrialStageId { get; set; }
    public Guid? RndStabilityStudyId { get; set; }
    public string StudyCode { get; set; }
    public string StageName { get; set; }
    public RndSampleType SampleType { get; set; }
    public bool HoldsTrial { get; set; }
    public RndTestRequestStatus Status { get; set; }
    public int TestCount { get; set; }
    public DateTime RequestedAt { get; set; }
    public RndPersonDto RequestedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
}

public class RndTestRequestDto : RndTestRequestSummaryDto
{
    public string Purpose { get; set; }
    public decimal? SampleQuantity { get; set; }
    public string SampleUnit { get; set; }
    public int? ContainersSampled { get; set; }
    public string SamplingNote { get; set; }
    public DateTime? SampledAt { get; set; }
    public RndPersonDto SampledBy { get; set; }
    public DateTime? ReceivedAt { get; set; }
    public RndPersonDto ReceivedBy { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public RndPersonDto SubmittedBy { get; set; }
    public RndPersonDto DecidedBy { get; set; }
    public string DecisionNote { get; set; }
    public List<RndTestRequestTestDto> Tests { get; set; } = [];
    public List<RndSignatureDto> Signatures { get; set; } = [];
    public List<RndEventDto> Events { get; set; } = [];
}

public class RndTestRequestTestDto
{
    public Guid Id { get; set; }
    public int Number { get; set; }
    public string Name { get; set; }
    public Guid? RndAnalyticalMethodId { get; set; }
    public string Method { get; set; }
    public RndTestLimitType LimitType { get; set; }
    public decimal? LowerLimit { get; set; }
    public decimal? UpperLimit { get; set; }
    public string Requirement { get; set; }
    public string Unit { get; set; }
    /// <summary>Every entry, oldest first. The last one is the result in force; the others were corrected.</summary>
    public List<RndTestResultDto> Results { get; set; } = [];
}

public class RndTestResultDto
{
    public Guid Id { get; set; }
    public int EntryNumber { get; set; }
    public decimal? Value { get; set; }
    public string Observation { get; set; }
    public bool? Passed { get; set; }
    public string Instrument { get; set; }
    public string RawDataReference { get; set; }
    public DateTime AnalysedAt { get; set; }
    public Guid? CorrectsResultId { get; set; }
    public string CorrectionReason { get; set; }
    public string RecordedByName { get; set; }
    public DateTime RecordedAt { get; set; }
}

public class CreateRndTestRequestTest
{
    [Required, StringLength(255)] public string Name { get; set; }
    public Guid? RndAnalyticalMethodId { get; set; }
    /// <summary>Required unless an R&amp;D method is chosen.</summary>
    [StringLength(500)] public string Method { get; set; }
    public RndTestLimitType LimitType { get; set; }
    public decimal? LowerLimit { get; set; }
    public decimal? UpperLimit { get; set; }
    [StringLength(1000)] public string Requirement { get; set; }
    [StringLength(50)] public string Unit { get; set; }
}

public class CreateRndTestRequest
{
    public Guid RndTrialStageId { get; set; }
    public RndSampleType SampleType { get; set; }
    public bool HoldsTrial { get; set; }
    [Required, StringLength(2000)] public string Purpose { get; set; }
    [Required] public List<CreateRndTestRequestTest> Tests { get; set; } = [];
}

public class CollectRndTestSampleRequest
{
    public decimal SampleQuantity { get; set; }
    public Guid SampleUoMId { get; set; }
    public int ContainersSampled { get; set; }
    [StringLength(2000)] public string SamplingNote { get; set; }
}

public class ReceiveRndTestSampleRequest
{
    [Required, StringLength(100)] public string ArNumber { get; set; }
}

public class RecordRndTestResultRequest
{
    public Guid TestId { get; set; }
    public decimal? Value { get; set; }
    [StringLength(2000)] public string Observation { get; set; }
    /// <summary>Only for a test with a written requirement. The system judges results against numeric limits.</summary>
    public bool? MeetsRequirement { get; set; }
    [StringLength(255)] public string Instrument { get; set; }
    [Required, StringLength(500)] public string RawDataReference { get; set; }
    public DateTime AnalysedAt { get; set; }
    /// <summary>The result being corrected.</summary>
    public Guid? CorrectsResultId { get; set; }
    [StringLength(2000)] public string CorrectionReason { get; set; }
}

public enum RndTestDecision
{
    Release = 0,
    ReleaseForDevelopment = 1,
    Reject = 2,
}

public class DecideRndTestRequest
{
    [Required] public RndTestDecision? Decision { get; set; }
    /// <summary>Required for a rejection, a development-use release, or when a result was corrected.</summary>
    [StringLength(2000)] public string Note { get; set; }
    [Required] public string Password { get; set; }
}
