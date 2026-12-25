using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Sites;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.Ehs;

public enum EhsInspectionStatus
{
    Assigned = 0,
    InProgress = 1,
    /// <summary>The answers are locked. The EHS team adds findings and actions, or returns it.</summary>
    Submitted = 2,
    AwaitingClosure = 3,
    Closed = 4,
    Cancelled = 5
}

/// <summary>What a record in the inspections is. Each kind has its own number, lists, keys and approval, so everything that reads inspections asks for the kind.</summary>
public enum EhsInspectionKind
{
    Inspection = 0,
    Audit = 1
}

/// <summary>An inspection of one or more sites, filled in from a checklist by one person; or an audit, with what only audits have in <see cref="Audit"/>.</summary>
public class EhsInspection : BaseEntity
{
    public EhsInspectionKind Kind { get; set; }
    /// <summary>Filled for an audit only.</summary>
    public EhsAudit Audit { get; set; }
    [StringLength(30)] public string Number { get; set; }
    [StringLength(200)] public string Title { get; set; }
    /// <summary>Where the questions came from. It only tells whether a checklist was ever used; the questions themselves are copied.</summary>
    public Guid? ChecklistId { get; set; }
    public EhsChecklist Checklist { get; set; }
    /// <summary>The checklist's name when the inspection was assigned. Its questions were copied at that moment.</summary>
    [StringLength(200)] public string ChecklistName { get; set; }
    /// <summary>The person who carries it out and submits it; for an audit the lead auditor.</summary>
    public Guid InspectorId { get; set; }
    public User Inspector { get; set; }
    /// <summary>For an audit its last planned day.</summary>
    public DateTime DueDate { get; set; }
    [StringLength(4000)] public string Notes { get; set; }

    public EhsInspectionStatus Status { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? ClosureRequestedAt { get; set; }
    public Guid? ClosureRequestedById { get; set; }
    public User ClosureRequestedBy { get; set; }
    public DateTime? ClosedAt { get; set; }
    public Guid? ClosedById { get; set; }
    public User ClosedBy { get; set; }
    public int Version { get; set; }

    public List<EhsInspectionSite> Sites { get; set; } = [];
    public List<EhsInspectionQuestion> Questions { get; set; } = [];
    public List<EhsFinding> Findings { get; set; } = [];
    public List<EhsAction> Actions { get; set; } = [];
}

public class EhsInspectionSite : BaseEntity
{
    public Guid InspectionId { get; set; }
    public EhsInspection Inspection { get; set; }
    public Guid SiteId { get; set; }
    public Site Site { get; set; }
}

/// <summary>A question copied from the checklist, with its answer. Later changes to the checklist do not reach it.</summary>
public class EhsInspectionQuestion : BaseEntity
{
    public Guid InspectionId { get; set; }
    public EhsInspection Inspection { get; set; }
    [StringLength(200)] public string Section { get; set; }
    [StringLength(1000)] public string Text { get; set; }
    public EhsQuestionType Type { get; set; }
    public List<string> Options { get; set; } = [];
    public bool Required { get; set; }
    public int Order { get; set; }

    /// <summary>The text, the day as 2026-12-31, the option, several options as JSON, or the name of an <see cref="EhsCompliance"/>. Files and signatures are EHS files instead.</summary>
    [StringLength(4000)] public string Answer { get; set; }
    [StringLength(2000)] public string Comment { get; set; }
    public DateTime? AnsweredAt { get; set; }
    /// <summary>Counts the changes of this answer, so that people who answer an audit together only clash on the same question.</summary>
    public int Version { get; set; }
    public Guid? AnsweredById { get; set; }
    public User AnsweredBy { get; set; }
}
