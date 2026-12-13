using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.RndTrialBatches;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.RndStabilityStudies;

/// <summary>One trial batch stored and tested under an approved protocol.</summary>
public class RndStabilityStudy : BaseEntity
{
    public Guid RndProjectId { get; set; }
    public RndProject RndProject { get; set; }
    public Guid RndTrialBatchId { get; set; }
    public RndTrialBatch RndTrialBatch { get; set; }
    /// <summary>The approved protocol version the study follows to its end.</summary>
    public Guid ProtocolId { get; set; }
    public RndDocument Protocol { get; set; }
    [StringLength(100)] public string Code { get; set; }
    public DateTime StartDate { get; set; }
    public RndStabilityStudyStatus Status { get; set; }
    [StringLength(4000)] public string Conclusion { get; set; }
    public decimal? ConcludedShelfLifeMonths { get; set; }
    public DateTime? ClosedAt { get; set; }
    public Guid? ClosedById { get; set; }
    public User ClosedBy { get; set; }
    public List<RndStabilityPullPoint> PullPoints { get; set; } = [];
}

public enum RndStabilityStudyStatus { Active = 0, Completed = 1, Terminated = 2 }

/// <summary>One planned removal of samples from one chamber. QC tests them through an ordinary R&amp;D test request.</summary>
public class RndStabilityPullPoint : BaseEntity
{
    public Guid RndStabilityStudyId { get; set; }
    public RndStabilityStudy RndStabilityStudy { get; set; }
    /// <summary>The condition's key in the protocol.</summary>
    [StringLength(50)] public string ConditionKey { get; set; }
    public Guid RndStabilityChamberId { get; set; }
    public RndStabilityChamber RndStabilityChamber { get; set; }
    public int TimePointMonths { get; set; }
    public DateTime DueDate { get; set; }
    public int WindowDays { get; set; }
    public DateTime? PulledAt { get; set; }
    public Guid? PulledById { get; set; }
    public User PulledBy { get; set; }
    public Guid? RndTestRequestId { get; set; }
    public RndTestRequest RndTestRequest { get; set; }
    /// <summary>Why the samples were not taken. The point stays in the record.</summary>
    [StringLength(2000)] public string MissedReason { get; set; }
}

public class RndStabilityStudySummaryDto
{
    public Guid Id { get; set; }
    public Guid RndProjectId { get; set; }
    public Guid RndTrialBatchId { get; set; }
    public string BatchCode { get; set; }
    public string Code { get; set; }
    public Guid ProtocolId { get; set; }
    public string ProtocolTitle { get; set; }
    public int ProtocolVersion { get; set; }
    public RndStabilityPurpose Purpose { get; set; }
    public DateTime StartDate { get; set; }
    public RndStabilityStudyStatus Status { get; set; }
    public int PullsPlanned { get; set; }
    public int PullsTaken { get; set; }
    public DateTime? NextPullDue { get; set; }
}

public class RndStabilityStudyDto : RndStabilityStudySummaryDto
{
    public RndStabilityProtocolContent Protocol { get; set; }
    public string Conclusion { get; set; }
    public decimal? ConcludedShelfLifeMonths { get; set; }
    public DateTime? ClosedAt { get; set; }
    public RndPersonDto ClosedBy { get; set; }
    public List<RndStabilityPullPointDto> PullPoints { get; set; } = [];
    public List<RndStabilitySeriesDto> Series { get; set; } = [];
    /// <summary>What stops this batch counting as a primary registration batch.</summary>
    public List<string> Warnings { get; set; } = [];
    public List<RndSignatureDto> Signatures { get; set; } = [];
    public List<RndEventDto> Events { get; set; } = [];
}

public class RndStabilityPullPointDto
{
    public Guid Id { get; set; }
    public Guid RndStabilityStudyId { get; set; }
    public string StudyCode { get; set; }
    public string BatchCode { get; set; }
    public string ConditionKey { get; set; }
    public Guid ChamberId { get; set; }
    public string ChamberName { get; set; }
    public int TimePointMonths { get; set; }
    public DateTime DueDate { get; set; }
    public int WindowDays { get; set; }
    public DateTime? PulledAt { get; set; }
    public RndPersonDto PulledBy { get; set; }
    public Guid? RndTestRequestId { get; set; }
    public string TestRequestCode { get; set; }
    public RndTestRequestStatus? TestRequestStatus { get; set; }
    public string MissedReason { get; set; }
}

/// <summary>One test followed through time at one condition.</summary>
public class RndStabilitySeriesDto
{
    public string ConditionKey { get; set; }
    public string TestKey { get; set; }
    public string TestName { get; set; }
    public string Unit { get; set; }
    public decimal? LowerLimit { get; set; }
    public decimal? UpperLimit { get; set; }
    public List<RndStabilityPointDto> Points { get; set; } = [];
    public bool SignificantChange { get; set; }
    public string SignificantChangeReason { get; set; }
    /// <summary>Best straight line through the numeric results. Empty with fewer than three time points.</summary>
    public RndStabilityTrendDto Trend { get; set; }
}

public class RndStabilityPointDto
{
    public int Months { get; set; }
    public decimal? Value { get; set; }
    public string Observation { get; set; }
    public bool? Passed { get; set; }
    public decimal? ChangePercent { get; set; }
}

public class RndStabilityTrendDto
{
    public decimal SlopePerMonth { get; set; }
    public decimal Intercept { get; set; }
    /// <summary>
    /// The last whole month at which the one-sided 95% confidence bound of the mean is still inside the limit, as in
    /// ICH Q1E. Empty when there is no limit. 60 is the furthest it looks, so 60 means 60 months or more.
    /// </summary>
    public int? SupportedMonths { get; set; }
}

public class CreateRndStabilityStudyRequest
{
    [Required] public Guid RndTrialBatchId { get; set; }
    [Required] public Guid ProtocolId { get; set; }
    public DateTime StartDate { get; set; }
    [Required] public List<RndStabilityChamberChoice> Chambers { get; set; } = [];
}

public class RndStabilityChamberChoice
{
    [Required, StringLength(50)] public string ConditionKey { get; set; }
    public Guid RndStabilityChamberId { get; set; }
}

public class PullRndStabilitySampleRequest
{
    public decimal Quantity { get; set; }
    public Guid UoMId { get; set; }
    public int Containers { get; set; }
    /// <summary>Required when the pull is outside its window.</summary>
    [StringLength(2000)] public string Note { get; set; }
}

public class CloseRndStabilityStudyRequest
{
    /// <summary>False ends the study before its schedule is finished.</summary>
    public bool IsComplete { get; set; }
    [Required, StringLength(4000)] public string Conclusion { get; set; }
    public decimal? ShelfLifeMonths { get; set; }
    [Required] public string Password { get; set; }
}
