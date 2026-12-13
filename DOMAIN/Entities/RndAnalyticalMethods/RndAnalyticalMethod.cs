using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.Users;
using SHARED;

namespace DOMAIN.Entities.RndAnalyticalMethods;

public class RndAnalyticalMethod : BaseEntity
{
    public Guid RndProjectId { get; set; }
    public RndProject RndProject { get; set; }
    public Guid? MaterialId { get; set; }
    public Material Material { get; set; }
    public Guid? ProductId { get; set; }
    public Product Product { get; set; }
    [StringLength(255)] public string MethodName { get; set; }
    [StringLength(4000)] public string Description { get; set; }
    public RndAnalyticalMethodStatus Status { get; set; }
    public Guid? ValidationProtocolFormId { get; set; }
    public Form ValidationProtocolForm { get; set; }
    public DateTime? ValidatedAt { get; set; }
    public Guid? ValidatedById { get; set; }
    public User ValidatedBy { get; set; }
    public Guid? TransferredStpId { get; set; }
    public DateTime? TransferredAt { get; set; }
    public Guid? TransferredById { get; set; }
    public User TransferredBy { get; set; }
    /// <summary>What the method is for, such as "assay of the finished tablet".</summary>
    [StringLength(2000)] public string Purpose { get; set; }
    [StringLength(255)] public string Technique { get; set; }
    public List<RndMethodRequirement> Requirements { get; set; } = [];
}

/// <summary>One performance the method must reach to be fit for its purpose (ICH Q14 analytical target profile).</summary>
public class RndMethodRequirement : BaseEntity
{
    public Guid RndAnalyticalMethodId { get; set; }
    public RndAnalyticalMethod RndAnalyticalMethod { get; set; }
    public int Number { get; set; }
    /// <summary>Such as specificity, accuracy or precision.</summary>
    [StringLength(255)] public string Name { get; set; }
    [StringLength(1000)] public string Criterion { get; set; }
    public decimal? Lower { get; set; }
    public decimal? Upper { get; set; }
    [StringLength(50)] public string Unit { get; set; }
    public List<RndMethodResult> Results { get; set; } = [];
}

/// <summary>Evidence for one requirement. Rows are only ever added; the last one counts.</summary>
public class RndMethodResult
{
    public Guid Id { get; set; }
    public Guid RndMethodRequirementId { get; set; }
    public RndMethodRequirement RndMethodRequirement { get; set; }
    public int EntryNumber { get; set; }
    public decimal? Value { get; set; }
    [StringLength(2000)] public string Observation { get; set; }
    public bool Passed { get; set; }
    [StringLength(1000)] public string RawDataReference { get; set; }
    [StringLength(2000)] public string CorrectionReason { get; set; }
    public Guid RecordedById { get; set; }
    public User RecordedBy { get; set; }
    [StringLength(500)] public string RecordedByName { get; set; }
    public DateTime RecordedAt { get; set; }
}

public class RndMethodRequirementDto
{
    public Guid Id { get; set; }
    public int Number { get; set; }
    public string Name { get; set; }
    public string Criterion { get; set; }
    public decimal? Lower { get; set; }
    public decimal? Upper { get; set; }
    public string Unit { get; set; }
    /// <summary>Oldest first. The last one counts.</summary>
    public List<RndMethodResultDto> Results { get; set; } = [];
}

public class RndMethodResultDto
{
    public Guid Id { get; set; }
    public int EntryNumber { get; set; }
    public decimal? Value { get; set; }
    public string Observation { get; set; }
    public bool Passed { get; set; }
    public string RawDataReference { get; set; }
    public string CorrectionReason { get; set; }
    public string RecordedByName { get; set; }
    public DateTime RecordedAt { get; set; }
}

public class RndMethodRequirementRequest
{
    [Required, StringLength(255)] public string Name { get; set; }
    [Required, StringLength(1000)] public string Criterion { get; set; }
    public decimal? Lower { get; set; }
    public decimal? Upper { get; set; }
    [StringLength(50)] public string Unit { get; set; }
}

public class RecordRndMethodResultRequest
{
    public decimal? Value { get; set; }
    [StringLength(2000)] public string Observation { get; set; }
    /// <summary>Required when the criterion has no numeric limit.</summary>
    public bool? Passed { get; set; }
    [Required, StringLength(1000)] public string RawDataReference { get; set; }
    /// <summary>Required when a result already exists.</summary>
    [StringLength(2000)] public string CorrectionReason { get; set; }
}

public class ValidateRndAnalyticalMethodRequest
{
    [StringLength(2000)] public string Comment { get; set; }
    [Required] public string Password { get; set; }
}

public enum RndAnalyticalMethodStatus
{
    Draft = 0,
    UnderValidation = 1,
    Validated = 2,
    Transferred = 3,
}

public class RndAnalyticalMethodDto : BaseDto
{
    public Guid RndProjectId { get; set; }
    public CollectionItemDto Material { get; set; }
    public CollectionItemDto Product { get; set; }
    public string MethodName { get; set; }
    public string Description { get; set; }
    public RndAnalyticalMethodStatus Status { get; set; }
    public Guid? ValidationProtocolFormId { get; set; }
    public DateTime? ValidatedAt { get; set; }
    public UserDto ValidatedBy { get; set; }
    public Guid? TransferredStpId { get; set; }
    public DateTime? TransferredAt { get; set; }
    public UserDto TransferredBy { get; set; }
    public string Purpose { get; set; }
    public string Technique { get; set; }
    public List<RndMethodRequirementDto> Requirements { get; set; } = [];
}

public class CreateRndAnalyticalMethodRequest
{
    public Guid? MaterialId { get; set; }
    public Guid? ProductId { get; set; }
    [StringLength(255)] public string MethodName { get; set; }
    [StringLength(4000)] public string Description { get; set; }
    public Guid? ValidationProtocolFormId { get; set; }
    [StringLength(2000)] public string Purpose { get; set; }
    [StringLength(255)] public string Technique { get; set; }
    public List<RndMethodRequirementRequest> Requirements { get; set; } = [];
}

public class UpdateRndAnalyticalMethodStatusRequest
{
    public RndAnalyticalMethodStatus Status { get; set; }
}

public class TransferRndAnalyticalMethodRequest
{
    [Required, StringLength(255)] public string StpNumber { get; set; }
    [StringLength(4000)] public string Description { get; set; }
}
