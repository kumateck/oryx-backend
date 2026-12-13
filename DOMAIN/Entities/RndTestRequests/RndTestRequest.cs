using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.RndAnalyticalMethods;
using DOMAIN.Entities.RndStabilityStudies;
using DOMAIN.Entities.RndTrialBatches;
using DOMAIN.Entities.Users;
using SHARED;

namespace DOMAIN.Entities.RndTestRequests;

/// <summary>
/// An analytical test request (ATR) raised by R&amp;D during a trial. Separate from the production
/// <c>AnalyticalTestRequest</c>, which needs a batch manufacturing record, a production schedule and an approved
/// product specification; a trial has none of these.
/// </summary>
public class RndTestRequest : BaseEntity
{
    public Guid RndTrialBatchId { get; set; }
    public RndTrialBatch RndTrialBatch { get; set; }
    /// <summary>Empty for a stability sample, which is taken after the trial.</summary>
    public Guid? RndTrialStageId { get; set; }
    public RndTrialStage RndTrialStage { get; set; }
    [StringLength(100)] public string Code { get; set; }
    /// <summary>The laboratory's own AR number, given when QC receives the sample.</summary>
    [StringLength(100)] public string ArNumber { get; set; }
    public RndSampleType SampleType { get; set; }
    /// <summary>Set for a stability sample. Its trial is already closed, so the trial is never held or changed.</summary>
    public Guid? RndStabilityStudyId { get; set; }
    public RndStabilityStudy RndStabilityStudy { get; set; }
    /// <summary>The trial waits for QC's decision. Otherwise the results are for information and work goes on.</summary>
    public bool HoldsTrial { get; set; }
    [StringLength(2000)] public string Purpose { get; set; }
    public RndTestRequestStatus Status { get; set; }
    public Guid RequestedById { get; set; }
    public User RequestedBy { get; set; }

    public decimal? SampleQuantity { get; set; }
    public Guid? SampleUoMId { get; set; }
    public UnitOfMeasure SampleUoM { get; set; }
    public int? ContainersSampled { get; set; }
    [StringLength(2000)] public string SamplingNote { get; set; }
    public DateTime? SampledAt { get; set; }
    public Guid? SampledById { get; set; }
    public User SampledBy { get; set; }

    public DateTime? ReceivedAt { get; set; }
    public Guid? ReceivedById { get; set; }
    public User ReceivedBy { get; set; }

    public DateTime? SubmittedAt { get; set; }
    public Guid? SubmittedById { get; set; }
    public User SubmittedBy { get; set; }

    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    /// <summary>The reason for a rejection, a development-use release or a cancellation; a comment on a release.</summary>
    [StringLength(2000)] public string DecisionNote { get; set; }

    public List<RndTestRequestTest> Tests { get; set; } = [];
}

public enum RndSampleType
{
    Intermediate = 0,
    Bulk = 1,
    Finished = 2,
    Other = 3,
    Stability = 4,
}

public enum RndTestRequestStatus
{
    Requested = 0,
    Sampled = 1,
    Received = 2,
    Testing = 3,
    Submitted = 4,
    Released = 5,
    /// <summary>A limit was missed, and QC allowed the trial to go on for learning only.</summary>
    ReleasedForDevelopment = 6,
    Rejected = 7,
    Cancelled = 8,
}

public enum RndTestLimitType
{
    /// <summary>The result is recorded and not judged.</summary>
    ReportOnly = 0,
    Minimum = 1,
    Maximum = 2,
    Range = 3,
    /// <summary>The analyst says whether the result meets a written requirement.</summary>
    Description = 4,
}

/// <summary>One test on the request, with its limits. Fixed once the sample is taken.</summary>
public class RndTestRequestTest : BaseEntity
{
    public Guid RndTestRequestId { get; set; }
    public RndTestRequest RndTestRequest { get; set; }
    public int Number { get; set; }
    [StringLength(255)] public string Name { get; set; }
    public Guid? RndAnalyticalMethodId { get; set; }
    public RndAnalyticalMethod RndAnalyticalMethod { get; set; }
    /// <summary>The method used, such as a pharmacopoeia chapter or the name of the R&amp;D method.</summary>
    [StringLength(500)] public string Method { get; set; }
    public RndTestLimitType LimitType { get; set; }
    public decimal? LowerLimit { get; set; }
    public decimal? UpperLimit { get; set; }
    [StringLength(1000)] public string Requirement { get; set; }
    [StringLength(50)] public string Unit { get; set; }
    public List<RndTestResult> Results { get; set; } = [];
}

/// <summary>
/// One recorded result. Rows are only ever added; a correction is a new row that names the one it replaces, so the
/// first entry stays readable. The database refuses updates and deletes.
/// </summary>
public class RndTestResult
{
    public Guid Id { get; set; }
    public Guid RndTestRequestTestId { get; set; }
    public RndTestRequestTest RndTestRequestTest { get; set; }
    public int EntryNumber { get; set; }
    public decimal? Value { get; set; }
    [StringLength(2000)] public string Observation { get; set; }
    /// <summary>Null when the test is report only.</summary>
    public bool? Passed { get; set; }
    [StringLength(255)] public string Instrument { get; set; }
    /// <summary>Where the raw data is, such as a notebook page or chromatogram number.</summary>
    [StringLength(500)] public string RawDataReference { get; set; }
    public DateTime AnalysedAt { get; set; }
    public Guid? CorrectsResultId { get; set; }
    public RndTestResult CorrectsResult { get; set; }
    [StringLength(2000)] public string CorrectionReason { get; set; }
    public Guid RecordedById { get; set; }
    public User RecordedBy { get; set; }
    [StringLength(500)] public string RecordedByName { get; set; }
    public DateTime RecordedAt { get; set; }
}
