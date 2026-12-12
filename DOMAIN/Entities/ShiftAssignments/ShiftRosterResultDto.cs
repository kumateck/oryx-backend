namespace DOMAIN.Entities.ShiftAssignments;

/// <summary>What a roster change did: who was put on the shift, who was not and why, and the days left free.</summary>
public class ShiftRosterResultDto
{
    public List<RosteredEmployeeDto> Assigned { get; set; } = [];
    public List<SkippedEmployeeDto> Skipped { get; set; } = [];

    /// <summary>Public holidays in the period that the shift would otherwise have run on.</summary>
    public List<DateTime> HolidaysOff { get; set; } = [];

    /// <summary>Things worth checking that did not stop the change.</summary>
    public List<string> Warnings { get; set; } = [];

    /// <summary>Shifts taken off the roster.</summary>
    public int RemovedShifts { get; set; }
}

public class RosteredEmployeeDto
{
    public Guid EmployeeId { get; set; }
    public string StaffNumber { get; set; }
    public string Name { get; set; }
    public int Days { get; set; }

    /// <summary>Working days not assigned because of approved leave or suspension.</summary>
    public int DaysAway { get; set; }

    /// <summary>The longest run of night shifts in this change.</summary>
    public int NightsInRow { get; set; }
}

public class SkippedEmployeeDto
{
    /// <summary>The worksheet row, for an import.</summary>
    public int? Row { get; set; }
    public Guid? EmployeeId { get; set; }
    public string StaffNumber { get; set; }
    public string Name { get; set; }
    public string Reason { get; set; }
}
