using DOMAIN.Entities.Base;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.ShiftSchedules;
using DOMAIN.Entities.ShiftTypes;
using DOMAIN.Entities.StaffingNeeds;

namespace DOMAIN.Entities.ShiftRosters;

/// <summary>Whether staff can rely on a roster yet. Only a published roster is shown to them.</summary>
public enum RosterStatus
{
    Draft = 0,
    Submitted = 1,
    Published = 2
}

public enum RosterEventKind
{
    /// <summary>People were added or taken off while the roster was a draft.</summary>
    Planned = 0,
    Submitted = 1,
    Withdrawn = 2,
    Returned = 3,
    Published = 4,
    /// <summary>A change after publishing, which always has a reason.</summary>
    Changed = 5,
    Swapped = 6,
    Cancelled = 7
}

/// <summary>One step in the life of a roster: who did what, when and why. Rows are only ever added.</summary>
public class ShiftRosterEvent : BaseEntity
{
    public Guid ShiftScheduleId { get; set; }
    public ShiftSchedule ShiftSchedule { get; set; }
    public RosterEventKind Kind { get; set; }

    /// <summary>The published version this step led to. 0 until the roster is first published.</summary>
    public int Version { get; set; }
    public string Reason { get; set; }
    public int ShiftsAdded { get; set; }
    public int ShiftsRemoved { get; set; }

    /// <summary>Filled for changes after publishing, so every published version can be worked out again.</summary>
    public List<ShiftRosterChange> Changes { get; set; } = [];
}

public class ShiftRosterChange
{
    public Guid Id { get; set; }
    public Guid ShiftRosterEventId { get; set; }
    public ShiftRosterEvent ShiftRosterEvent { get; set; }
    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; }
    public DateTime ScheduleDate { get; set; }
    public Guid ShiftTypeId { get; set; }
    public ShiftType ShiftType { get; set; }

    /// <summary>True when the shift was given to the person, false when it was taken off them.</summary>
    public bool Added { get; set; }
}

public enum ShiftSwapRule
{
    /// <summary>Staff ask, the colleague agrees and the supervisor approves.</summary>
    StaffAsk = 0,
    SupervisorOnly = 1,
    NotAllowed = 2
}

/// <summary>How rosters are approved and changed across the company. There is one row; without it the defaults apply.</summary>
public class ShiftRosterRules : BaseEntity
{
    /// <summary>A second person approves a roster before staff see it.</summary>
    public bool ApprovalRequired { get; set; } = true;

    /// <summary>How many days before it starts a roster should be published.</summary>
    public int NoticeDays { get; set; } = 14;
    public ShiftSwapRule Swaps { get; set; } = ShiftSwapRule.StaffAsk;

    /// <summary>A roster below its lines' staffing needs cannot be submitted or published. Otherwise the shortages are only shown.</summary>
    public bool StopShortRosters { get; set; }
}

public class ShiftRosterRulesDto
{
    public bool ApprovalRequired { get; set; }
    public int NoticeDays { get; set; }
    public ShiftSwapRule Swaps { get; set; }
    public bool StopShortRosters { get; set; }
}

public class RosterDecisionRequest
{
    public string Reason { get; set; }
}

public class ShiftRosterStateDto
{
    public RosterStatus Status { get; set; }
    public int Version { get; set; }
    public bool ApprovalRequired { get; set; }
    public ShiftSwapRule Swaps { get; set; }

    /// <summary>The last day to publish and still give staff the notice the rules ask for.</summary>
    public DateTime PublishBy { get; set; }

    /// <summary>Why the signed-in person may not approve this roster although their role can, or null.</summary>
    public string ApprovalBlock { get; set; }

    /// <summary>Shifts still to come that would be refused today, such as when leave was approved after rostering.</summary>
    public List<RosterConflictDto> Conflicts { get; set; } = [];

    /// <summary>Public holidays people are rostered on although their shift does not run on them.</summary>
    public List<DateTime> HolidaysRostered { get; set; } = [];

    /// <summary>Lines that would run short of people, supervisors or trained people on shifts still to come.</summary>
    public List<StaffingGapDto> Gaps { get; set; } = [];

    /// <summary>Whether a roster with gaps is refused.</summary>
    public bool StopShortRosters { get; set; }
    public List<ShiftRosterEventDto> History { get; set; } = [];
}

public class RosterConflictDto
{
    public Guid EmployeeId { get; set; }
    public string Name { get; set; }
    public string StaffNumber { get; set; }
    public string Reason { get; set; }
}

public class ShiftRosterEventDto
{
    public Guid Id { get; set; }
    public RosterEventKind Kind { get; set; }
    public int Version { get; set; }
    public string By { get; set; }
    public DateTime At { get; set; }
    public string Reason { get; set; }
    public int ShiftsAdded { get; set; }
    public int ShiftsRemoved { get; set; }
    public List<ShiftRosterChangeDto> Changes { get; set; } = [];
}

public class ShiftRosterChangeDto
{
    public string Name { get; set; }
    public DateTime ScheduleDate { get; set; }
    public string ShiftName { get; set; }
    public bool Added { get; set; }
}
