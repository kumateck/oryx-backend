using DOMAIN.Entities.Base;

namespace DOMAIN.Entities.AttendanceRecords;

/// <summary>When the attendance reports call somebody late or early. One row for the company; the defaults stand until it is saved.</summary>
public class AttendanceSettings : BaseEntity
{
    /// <summary>Minutes after the start of a shift that are not yet late. At 15, somebody 16 minutes after the start is late.</summary>
    public int LateAfterMinutes { get; set; } = 15;
    /// <summary>Minutes before the end of a shift that do not yet count as leaving early.</summary>
    public int EarlyBeforeMinutes { get; set; }
    /// <summary>Time before or after a shift from which it is listed as work outside the shift.</summary>
    public int OutsideShiftMinutes { get; set; } = 30;
}

public class AttendanceSettingsDto
{
    public int LateAfterMinutes { get; set; }
    public int EarlyBeforeMinutes { get; set; }
    public int OutsideShiftMinutes { get; set; }
}
