using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.RndProjects;
using SHARED;

namespace DOMAIN.Entities.RndFormulations;

public class RndFormulation : BaseEntity, IRequireApproval
{
    public Guid RndProjectId { get; set; }
    public RndProject RndProject { get; set; }
    public int Version { get; set; }
    public RndFormulationStatus Status { get; set; }
    /// <summary>The version this one replaces. That version stays usable until this one is approved.</summary>
    public Guid? SupersedesId { get; set; }
    public RndFormulation Supersedes { get; set; }
    /// <summary>Why this version differs from the one it replaces.</summary>
    [StringLength(2000)] public string ChangeReason { get; set; }
    /// <summary>Set when a trial first used this version. Its items cannot change after that.</summary>
    public DateTime? LockedAt { get; set; }
    public List<RndFormulationItem> Items { get; set; } = [];
    public bool Approved { get; set; }
    public List<RndFormulationApprovals> Approvals { get; set; } = [];
}

public class RndFormulationApprovals : ResponsibleApprovalStage
{
    public Guid Id { get; set; }
    public Guid RndFormulationId { get; set; }
    public RndFormulation RndFormulation { get; set; }
    public Guid ApprovalId { get; set; }
    public Approval Approval { get; set; }
}

public enum RndFormulationStatus
{
    Draft = 0,
    InReview = 1,
    Approved = 2,
    Superseded = 3,
}

public class RndFormulationItem : BaseEntity
{
    public Guid RndFormulationId { get; set; }
    public RndFormulation RndFormulation { get; set; }
    public Guid MaterialId { get; set; }
    public Material Material { get; set; }
    public Guid? MaterialTypeId { get; set; }
    public MaterialType MaterialType { get; set; }
    [StringLength(255)] public string Grade { get; set; }
    [StringLength(255)] public string CasNumber { get; set; }
    public int Order { get; set; }
    public bool IsSubstitutable { get; set; }
    public decimal BaseQuantity { get; set; }
    public Guid? BaseUoMId { get; set; }
    public UnitOfMeasure BaseUoM { get; set; }
    public decimal? Percentage { get; set; }
    /// <summary>Why the material is in the formula, such as filler or binder.</summary>
    [StringLength(255)] public string Function { get; set; }
    /// <summary>Extra amount added to cover losses, as a percentage.</summary>
    public decimal? OveragePercent { get; set; }
    [StringLength(2000)] public string OverageReason { get; set; }
    public List<RndFormulationItemSubstitute> Substitutes { get; set; } = [];
}

public class RndFormulationItemSubstitute : BaseEntity
{
    public Guid RndFormulationItemId { get; set; }
    public RndFormulationItem RndFormulationItem { get; set; }
    public Guid SubstituteMaterialId { get; set; }
    public Material SubstituteMaterial { get; set; }
}

public class RndFormulationDto : BaseDto
{
    public Guid RndProjectId { get; set; }
    public int Version { get; set; }
    public RndFormulationStatus Status { get; set; }
    public Guid? SupersedesId { get; set; }
    public string ChangeReason { get; set; }
    public DateTime? LockedAt { get; set; }
    public List<RndFormulationItemDto> Items { get; set; } = [];
    public bool Approved { get; set; }
}

public class RndFormulationReviewDto
{
    public RndFormulationDto Formulation { get; set; }
    public RndProjectDto Project { get; set; }
}

public class RndFormulationItemDto : BaseDto
{
    public CollectionItemDto Material { get; set; }
    public CollectionItemDto MaterialType { get; set; }
    public string Grade { get; set; }
    public string CasNumber { get; set; }
    public int Order { get; set; }
    public bool IsSubstitutable { get; set; }
    public decimal BaseQuantity { get; set; }
    public CollectionItemDto BaseUoM { get; set; }
    public decimal? Percentage { get; set; }
    /// <summary>Why the material is in the formula, such as filler or binder.</summary>
    [StringLength(255)] public string Function { get; set; }
    /// <summary>Extra amount added to cover losses, as a percentage.</summary>
    public decimal? OveragePercent { get; set; }
    [StringLength(2000)] public string OverageReason { get; set; }
    public List<Guid> SubstituteMaterialIds { get; set; } = [];
}

public class CreateRndFormulationItemRequest
{
    public Guid MaterialId { get; set; }
    public Guid? MaterialTypeId { get; set; }
    [StringLength(255)] public string Grade { get; set; }
    [StringLength(255)] public string CasNumber { get; set; }
    public int Order { get; set; }
    public bool IsSubstitutable { get; set; }
    public decimal BaseQuantity { get; set; }
    public Guid? BaseUoMId { get; set; }
    public decimal? Percentage { get; set; }
    /// <summary>Why the material is in the formula, such as filler or binder.</summary>
    [StringLength(255)] public string Function { get; set; }
    /// <summary>Extra amount added to cover losses, as a percentage.</summary>
    public decimal? OveragePercent { get; set; }
    [StringLength(2000)] public string OverageReason { get; set; }
    public List<Guid> SubstituteMaterialIds { get; set; } = [];
}

public class CreateRndFormulationRequest
{
    /// <summary>Required for a new version of an existing formulation.</summary>
    [StringLength(2000)] public string ChangeReason { get; set; }
    public List<CreateRndFormulationItemRequest> Items { get; set; } = [];
}

public class UpdateRndFormulationStatusRequest
{
    public RndFormulationStatus Status { get; set; }
}
