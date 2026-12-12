using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.StaffCases;

public enum StaffCaseKind
{
    Discipline,
    Grievance
}

public enum StaffCaseStatus
{
    Open,
    HearingPlanned,
    Decided,
    Appealed,
    Closed
}

public enum StaffCaseOutcome
{
    NoAction,
    VerbalWarning,
    WrittenWarning,
    FinalWarning,
    Suspension,
    Dismissal,
    GrievanceUpheld,
    GrievancePartlyUpheld,
    GrievanceNotUpheld
}

public enum AppealOutcome
{
    DecisionStands,
    DecisionWithdrawn
}

/// <summary>A discipline case about somebody, or a grievance somebody raised. Never shown to the person it names.</summary>
public class StaffCase : BaseEntity
{
    public StaffCaseKind Kind { get; set; }
    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; }
    [StringLength(200)] public string Title { get; set; }
    [StringLength(4000)] public string Details { get; set; }
    public DateTime HappenedOn { get; set; }
    public StaffCaseStatus Status { get; set; }
    public DateTime? HearingAt { get; set; }
    [StringLength(200)] public string HearingPlace { get; set; }

    public StaffCaseOutcome? Outcome { get; set; }
    [StringLength(4000)] public string OutcomeReason { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }

    /// <summary>The last day a warning or suspension counts.</summary>
    public DateTime? OutcomeUntil { get; set; }
    public DateTime? OutcomeFrom { get; set; }

    /// <summary>When the warning or suspension stopped counting: its time ran out, or an appeal withdrew it.</summary>
    public DateTime? OutcomeEndedAt { get; set; }

    [StringLength(4000)] public string AppealReason { get; set; }
    public DateTime? AppealedAt { get; set; }
    public AppealOutcome? AppealOutcome { get; set; }
    [StringLength(4000)] public string AppealAnswer { get; set; }
    public DateTime? AppealDecidedAt { get; set; }
    public Guid? AppealDecidedById { get; set; }
    public User AppealDecidedBy { get; set; }
    public List<StaffCaseNote> Notes { get; set; } = [];
}

/// <summary>A dated line in the case: evidence, a statement, what was said. Lines are added, never changed.</summary>
public class StaffCaseNote : BaseEntity
{
    public Guid StaffCaseId { get; set; }
    public StaffCase StaffCase { get; set; }
    [StringLength(4000)] public string Text { get; set; }
}

public class SaveStaffCaseRequest
{
    public StaffCaseKind Kind { get; set; }
    public Guid EmployeeId { get; set; }
    public string Title { get; set; }
    public string Details { get; set; }
    public DateTime HappenedOn { get; set; }
}

public class StaffCaseNoteRequest
{
    public string Text { get; set; }
}

public class PlanHearingRequest
{
    public DateTime HearingAt { get; set; }
    public string Place { get; set; }
}

public class DecideStaffCaseRequest
{
    public StaffCaseOutcome Outcome { get; set; }
    public string Reason { get; set; }
    /// <summary>The first day of a suspension.</summary>
    public DateTime? From { get; set; }
    /// <summary>The last day a warning or suspension counts.</summary>
    public DateTime? Until { get; set; }
}

public class AppealStaffCaseRequest
{
    public string Reason { get; set; }
}

public class DecideAppealRequest
{
    public AppealOutcome Outcome { get; set; }
    public string Answer { get; set; }
}

public class StaffCaseListDto
{
    public Guid Id { get; set; }
    public StaffCaseKind Kind { get; set; }
    public string EmployeeName { get; set; }
    public string StaffNumber { get; set; }
    public string Department { get; set; }
    public string Title { get; set; }
    public StaffCaseStatus Status { get; set; }
    public StaffCaseOutcome? Outcome { get; set; }
    public DateTime HappenedOn { get; set; }
    public DateTime? HearingAt { get; set; }
}

public class StaffCaseDto : StaffCaseListDto
{
    public Guid EmployeeId { get; set; }
    public string Details { get; set; }
    public string HearingPlace { get; set; }
    public string OpenedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string OutcomeReason { get; set; }
    public DateTime? OutcomeFrom { get; set; }
    public DateTime? OutcomeUntil { get; set; }
    public string DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }

    /// <summary>The signed-in person made the decision, so somebody else answers the appeal.</summary>
    public bool DecidedByMe { get; set; }
    public string AppealReason { get; set; }
    public DateTime? AppealedAt { get; set; }
    public AppealOutcome? AppealOutcome { get; set; }
    public string AppealAnswer { get; set; }
    public string AppealDecidedBy { get; set; }
    public DateTime? AppealDecidedAt { get; set; }
    public List<StaffCaseNoteDto> Notes { get; set; } = [];
}

public class StaffCaseNoteDto
{
    public Guid Id { get; set; }
    public string Text { get; set; }
    public string By { get; set; }
    public DateTime CreatedAt { get; set; }
}
