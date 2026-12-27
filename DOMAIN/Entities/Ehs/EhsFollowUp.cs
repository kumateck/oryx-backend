using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Sites;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.Ehs;

/// <summary>Something found wrong. It belongs to one report or to one inspection.</summary>
public class EhsFinding : BaseEntity
{
    public Guid? ReportId { get; set; }
    public EhsReport Report { get; set; }
    public Guid? InspectionId { get; set; }
    public EhsInspection Inspection { get; set; }
    /// <summary>The inspection answer that led to it.</summary>
    public Guid? QuestionId { get; set; }
    public EhsInspectionQuestion Question { get; set; }

    [StringLength(200)] public string Title { get; set; }
    [StringLength(4000)] public string Description { get; set; }
    public Guid TypeId { get; set; }
    public EhsListItem Type { get; set; }
    [StringLength(2000)] public string Cause { get; set; }
    [StringLength(2000)] public string Effect { get; set; }
    [StringLength(2000)] public string Criteria { get; set; }
    [StringLength(2000)] public string Recommendation { get; set; }

    public List<EhsFindingSite> Sites { get; set; } = [];
    public List<EhsFindingItem> Items { get; set; } = [];
}

public class EhsFindingSite : BaseEntity
{
    public Guid FindingId { get; set; }
    public EhsFinding Finding { get; set; }
    public Guid SiteId { get; set; }
    public Site Site { get; set; }
}

/// <summary>A cause type or effect type of a finding; the list item's kind says which.</summary>
public class EhsFindingItem : BaseEntity
{
    public Guid FindingId { get; set; }
    public EhsFinding Finding { get; set; }
    public Guid ItemId { get; set; }
    public EhsListItem Item { get; set; }
}

public enum EhsActionStatus
{
    Open = 0,
    InProgress = 1,
    /// <summary>The responsible person finished it; the EHS team still checks it.</summary>
    Done = 2,
    Closed = 3,
    Cancelled = 4
}

/// <summary>Work one person must finish by a date. It belongs to one report, inspection, regulation or licence. Overdue is worked out from the date and never stored.</summary>
public class EhsAction : BaseEntity
{
    [StringLength(30)] public string Number { get; set; }
    public Guid? ReportId { get; set; }
    public EhsReport Report { get; set; }
    public Guid? InspectionId { get; set; }
    public EhsInspection Inspection { get; set; }
    public Guid? RegulationId { get; set; }
    public EhsRegulation Regulation { get; set; }
    public Guid? LicenceId { get; set; }
    public EhsLicence Licence { get; set; }
    public Guid? FindingId { get; set; }
    public EhsFinding Finding { get; set; }

    [StringLength(200)] public string Title { get; set; }
    [StringLength(4000)] public string Description { get; set; }
    public Guid ResponsibleId { get; set; }
    public User Responsible { get; set; }
    public DateTime DueDate { get; set; }
    public EhsActionStatus Status { get; set; }
    public DateTime? DoneAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public Guid? ClosedById { get; set; }
    public User ClosedBy { get; set; }
    public int Version { get; set; }
    public List<EhsComment> Comments { get; set; } = [];
}

public class EhsComment : BaseEntity
{
    public Guid ActionId { get; set; }
    public EhsAction Action { get; set; }
    [StringLength(4000)] public string Text { get; set; }
}

/// <summary>One change to a report, inspection, finding, action, regulation, licence or checklist. Lines are added, never changed.</summary>
public class EhsHistory : BaseEntity
{
    /// <summary>The record it happened in, so its page shows everything together.</summary>
    public Guid? ReportId { get; set; }
    public EhsReport Report { get; set; }
    public Guid? InspectionId { get; set; }
    public EhsInspection Inspection { get; set; }
    public Guid? RegulationId { get; set; }
    public EhsRegulation Regulation { get; set; }
    public Guid? LicenceId { get; set; }
    public EhsLicence Licence { get; set; }
    /// <summary>The checklist that changed, when it was no record but the set-up.</summary>
    public Guid? ChecklistId { get; set; }
    public EhsChecklist Checklist { get; set; }
    /// <summary>The finding, action, person or term that changed, when it was not the record itself.</summary>
    public Guid? PartId { get; set; }
    [StringLength(100)] public string Change { get; set; }
    [StringLength(4000)] public string OldValue { get; set; }
    [StringLength(4000)] public string NewValue { get; set; }
    [StringLength(1000)] public string Reason { get; set; }
    /// <summary>The line names somebody or an injury, so it needs the injury details permission.</summary>
    public bool Private { get; set; }
    /// <summary>The line is about a cost, so it needs the permission to view incident costs.</summary>
    public bool AboutCosts { get; set; }
}
