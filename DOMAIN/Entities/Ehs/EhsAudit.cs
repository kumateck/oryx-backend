using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.Ehs;

public enum EhsAuditType
{
    /// <summary>By our own people. It always has a checklist.</summary>
    Internal = 0,
    /// <summary>By a customer or supplier at our place.</summary>
    CustomerOrSupplier = 1,
    /// <summary>By an authority. The lead auditor is then our own person who records the result.</summary>
    Authority = 2
}

/// <summary>What an audit has beyond an inspection. There is one for each inspection of the kind Audit.</summary>
public class EhsAudit : BaseEntity
{
    public Guid InspectionId { get; set; }
    public EhsInspection Inspection { get; set; }
    public EhsAuditType Type { get; set; }
    /// <summary>What is audited.</summary>
    [StringLength(2000)] public string Scope { get; set; }
    /// <summary>Against what, for example ISO 45001.</summary>
    [StringLength(500)] public string Standard { get; set; }
    /// <summary>The first planned day. The last one is the due date of the inspection.</summary>
    public DateTime PlannedFrom { get; set; }
    /// <summary>Written by the lead auditor when it is submitted.</summary>
    [StringLength(4000)] public string ClosingNotes { get; set; }

    public List<EhsAuditMember> Members { get; set; } = [];
    public List<EhsAuditOutsider> Outsiders { get; set; } = [];
}

/// <summary>Somebody who may answer beside the lead auditor. The lead is never in this list.</summary>
public class EhsAuditMember : BaseEntity
{
    public Guid AuditId { get; set; }
    public EhsAudit Audit { get; set; }
    public Guid UserId { get; set; }
    public User User { get; set; }
}

/// <summary>An auditor from outside, without an account.</summary>
public class EhsAuditOutsider : BaseEntity
{
    public Guid AuditId { get; set; }
    public EhsAudit Audit { get; set; }
    [StringLength(200)] public string Name { get; set; }
    [StringLength(200)] public string Organisation { get; set; }
    public int Order { get; set; }
}
