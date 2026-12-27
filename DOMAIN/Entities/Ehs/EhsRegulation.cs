using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Sites;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.Ehs;

/// <summary>A rule from outside that applies to the company. Whether it is met is worked out when it is read and never stored.</summary>
public class EhsRegulation : BaseEntity
{
    [StringLength(200)] public string Title { get; set; }
    [StringLength(100)] public string Reference { get; set; }
    /// <summary>The reference in capitals, so the same one cannot be added twice.</summary>
    [StringLength(100)] public string ReferenceKey { get; set; }
    public Guid? GoverningBodyId { get; set; }
    public EhsListItem GoverningBody { get; set; }
    /// <summary>What it asks of the company.</summary>
    [StringLength(4000)] public string Requirements { get; set; }
    /// <summary>The user who looks after it and is reminded of the next check.</summary>
    public Guid ResponsibleId { get; set; }
    public User Responsible { get; set; }
    [StringLength(4000)] public string Notes { get; set; }
    /// <summary>When it stopped applying. Empty while it is in force.</summary>
    public DateTime? EndedAt { get; set; }
    public int Version { get; set; }

    public List<EhsRegulationType> Types { get; set; } = [];
    /// <summary>Where it applies. None means everywhere.</summary>
    public List<EhsRegulationSite> Sites { get; set; } = [];
    public List<EhsAssessment> Assessments { get; set; } = [];
    public List<EhsLicence> Licences { get; set; } = [];
    public List<EhsAction> Actions { get; set; } = [];
}

public class EhsRegulationType : BaseEntity
{
    public Guid RegulationId { get; set; }
    public EhsRegulation Regulation { get; set; }
    public Guid TypeId { get; set; }
    public EhsListItem Type { get; set; }
}

public class EhsRegulationSite : BaseEntity
{
    public Guid RegulationId { get; set; }
    public EhsRegulation Regulation { get; set; }
    public Guid SiteId { get; set; }
    public Site Site { get; set; }
}

public enum EhsAssessmentResult
{
    Met = 0,
    Partly = 1,
    NotMet = 2
}

/// <summary>One check of whether a regulation is met. It is never changed afterwards; a new one follows it.</summary>
public class EhsAssessment : BaseEntity
{
    public Guid RegulationId { get; set; }
    public EhsRegulation Regulation { get; set; }
    /// <summary>The day it was checked.</summary>
    public DateTime Day { get; set; }
    public EhsAssessmentResult Result { get; set; }
    [StringLength(4000)] public string Comment { get; set; }
    /// <summary>The day it must be checked again.</summary>
    public DateTime NextCheck { get; set; }
}
