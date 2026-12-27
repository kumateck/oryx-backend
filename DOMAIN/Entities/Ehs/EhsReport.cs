using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Sites;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.Ehs;

public enum EhsReportKind
{
    Incident = 0,
    Observation = 1
}

public enum EhsReportStatus
{
    /// <summary>Sent in. The EHS team has not started on it, so the reporter may still correct it.</summary>
    Reported = 0,
    InProgress = 1,
    /// <summary>Locked while somebody decides whether it may be closed.</summary>
    AwaitingClosure = 2,
    Closed = 3,
    /// <summary>A duplicate or not genuine. It stays visible, with the reason.</summary>
    Cancelled = 4
}

public enum EhsWorkRelated
{
    NotYetKnown = 0,
    Yes = 1,
    No = 2
}

/// <summary>An incident or an observation, reported by anybody and completed by the EHS team.</summary>
public class EhsReport : BaseEntity
{
    public EhsReportKind Kind { get; set; }
    [StringLength(30)] public string Number { get; set; }
    [StringLength(200)] public string Title { get; set; }
    [StringLength(4000)] public string Details { get; set; }
    public DateTime HappenedAt { get; set; }
    public Guid SiteId { get; set; }
    /// <summary>Where it happened. For an incident at several sites this is the main one, which injury figures count.</summary>
    public Site Site { get; set; }
    [StringLength(300)] public string ExactPlace { get; set; }
    public Guid? DepartmentId { get; set; }
    public Department Department { get; set; }

    public Guid ReportedById { get; set; }
    public User ReportedBy { get; set; }
    /// <summary>The colleague somebody reported for, when that person has no sign-in.</summary>
    public Guid? ReportedForId { get; set; }
    public Employee ReportedFor { get; set; }
    [StringLength(200)] public string ReportedForName { get; set; }

    public bool SomebodyHurt { get; set; }
    public bool StillDangerous { get; set; }

    public Guid? SeverityId { get; set; }
    public EhsListItem Severity { get; set; }
    public EhsWorkRelated WorkRelated { get; set; }
    [StringLength(4000)] public string RootCause { get; set; }
    [StringLength(4000)] public string Notes { get; set; }

    public EhsReportStatus Status { get; set; }
    public DateTime? ClosureRequestedAt { get; set; }
    public Guid? ClosureRequestedById { get; set; }
    public User ClosureRequestedBy { get; set; }
    public DateTime? ClosedAt { get; set; }
    public Guid? ClosedById { get; set; }
    public User ClosedBy { get; set; }
    public int Version { get; set; }

    public List<EhsReportType> Types { get; set; } = [];
    /// <summary>The other sites it happened at. The main site is never among them.</summary>
    public List<EhsReportSite> OtherSites { get; set; } = [];
    public List<EhsIncidentCost> Costs { get; set; } = [];
    public List<EhsPerson> People { get; set; } = [];
    public List<EhsFinding> Findings { get; set; } = [];
    public List<EhsAction> Actions { get; set; } = [];
}

/// <summary>One of the types an incident or observation has. It can have several.</summary>
public class EhsReportType : BaseEntity
{
    public Guid ReportId { get; set; }
    public EhsReport Report { get; set; }
    public Guid TypeId { get; set; }
    public EhsListItem Type { get; set; }
}

/// <summary>Another site an incident touched, beside the main one.</summary>
public class EhsReportSite : BaseEntity
{
    public Guid ReportId { get; set; }
    public EhsReport Report { get; set; }
    public Guid SiteId { get; set; }
    public Site Site { get; set; }
}

public enum EhsPersonRole
{
    Involved = 0,
    Witness = 1
}

/// <summary>Somebody in the report: an employee, or a visitor or contractor by name. Shown only with the injury details permission.</summary>
public class EhsPerson : BaseEntity
{
    public Guid ReportId { get; set; }
    public EhsReport Report { get; set; }
    public Guid? EmployeeId { get; set; }
    public Employee Employee { get; set; }
    [StringLength(200)] public string Name { get; set; }
    [StringLength(200)] public string Company { get; set; }
    public EhsPersonRole Role { get; set; }
    public bool Fatal { get; set; }
    /// <summary>Works under this company's control. An employee always does; a visitor does not, so injury rates leave them out.</summary>
    public bool Contractor { get; set; }
    public EhsInjuryOutcome Outcome { get; set; }
    /// <summary>Calendar days the person could not work, from the day after it happened.</summary>
    public int DaysAway { get; set; }
    /// <summary>Calendar days the person could not do their usual work.</summary>
    public int DaysRestricted { get; set; }
    public List<EhsPersonInjury> Injuries { get; set; } = [];
}

public class EhsPersonInjury : BaseEntity
{
    public Guid PersonId { get; set; }
    public EhsPerson Person { get; set; }
    public Guid InjuryTypeId { get; set; }
    public EhsListItem InjuryType { get; set; }
}
