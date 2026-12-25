using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Sites;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.Ehs;

/// <summary>A licence or permit the company holds. It is not a permit to work. Its status follows from its terms and is never stored.</summary>
public class EhsLicence : BaseEntity
{
    [StringLength(200)] public string Name { get; set; }
    /// <summary>The regulation that asks for it, or nothing.</summary>
    public Guid? RegulationId { get; set; }
    public EhsRegulation Regulation { get; set; }
    /// <summary>A governing body of the EHS lists.</summary>
    public Guid? IssuedById { get; set; }
    public EhsListItem IssuedBy { get; set; }
    /// <summary>The user who looks after it and is warned before it runs out.</summary>
    public Guid ResponsibleId { get; set; }
    public User Responsible { get; set; }
    [StringLength(4000)] public string Notes { get; set; }
    /// <summary>The day the company asked for the renewal. Empty again with the next term.</summary>
    public DateTime? RenewalAppliedOn { get; set; }
    [StringLength(1000)] public string RenewalNote { get; set; }
    /// <summary>When it was no longer needed. Empty while it is.</summary>
    public DateTime? EndedAt { get; set; }
    public int Version { get; set; }

    /// <summary>Where it counts. None means everywhere.</summary>
    public List<EhsLicenceSite> Sites { get; set; } = [];
    public List<EhsLicenceTerm> Terms { get; set; } = [];
    public List<EhsAction> Actions { get; set; } = [];
}

public class EhsLicenceSite : BaseEntity
{
    public Guid LicenceId { get; set; }
    public EhsLicence Licence { get; set; }
    public Guid SiteId { get; set; }
    public Site Site { get; set; }
}

/// <summary>One time the licence was granted or renewed. A wrong one is withdrawn and stays visible; it is never edited or removed.</summary>
public class EhsLicenceTerm : BaseEntity
{
    public Guid LicenceId { get; set; }
    public EhsLicence Licence { get; set; }
    [StringLength(100)] public string DocumentNumber { get; set; }
    public DateTime FirstDay { get; set; }
    /// <summary>The last day it counts. Empty when it does not run out.</summary>
    public DateTime? LastDay { get; set; }
    public DateTime? WithdrawnAt { get; set; }
    public Guid? WithdrawnById { get; set; }
    public User WithdrawnBy { get; set; }
    [StringLength(1000)] public string WithdrawReason { get; set; }
}
