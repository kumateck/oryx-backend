namespace DOMAIN.Entities.AttendanceRecords;

public class AttendanceReportFilter
{
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public Guid? DepartmentId { get; set; }
}

public enum AttendanceDayStatus
{
    /// <summary>Clocked in and out.</summary>
    Worked,
    /// <summary>Came to work but a clock-in or clock-out is missing.</summary>
    MissingPunch,
    /// <summary>Rostered, attendance was uploaded, and there is no record and no approved reason.</summary>
    Absent,
    OnLeave,
    ApprovedAbsence,
    OfficialDuty,
    Suspended,
    Holiday,
    /// <summary>Nobody's attendance has been uploaded for the day, so nothing can be said about it.</summary>
    NotUploaded,
    /// <summary>The shift has not ended yet.</summary>
    NotFinished,
}

/// <summary>One person against one rostered shift, or a day they worked without one.</summary>
public class AttendanceDayDto
{
    public Guid EmployeeId { get; set; }
    public DateTime Date { get; set; }
    public string StaffNumber { get; set; }
    public string StaffName { get; set; }
    public string Department { get; set; }
    /// <summary>Empty when no shift was planned.</summary>
    public string ShiftName { get; set; }
    public DateTime? PlannedStart { get; set; }
    public DateTime? PlannedEnd { get; set; }
    public DateTime? ClockIn { get; set; }
    public DateTime? ClockOut { get; set; }
    public AttendanceDayStatus Status { get; set; }
    public int LateMinutes { get; set; }
    public int LeftEarlyMinutes { get; set; }
    /// <summary>Later than the company allows, without approved permission.</summary>
    public bool Late { get; set; }
    /// <summary>Left sooner than the company allows, without approved permission.</summary>
    public bool LeftEarly { get; set; }
    public int MinutesBeforeShift { get; set; }
    public int MinutesAfterShift { get; set; }
    public double PlannedHours { get; set; }
    /// <summary>Hours between paired clock-ins and clock-outs. Breaks count only when they are clocked.</summary>
    public double WorkedHours { get; set; }
    public bool MissingClockIn { get; set; }
    public bool MissingClockOut { get; set; }
    /// <summary>HR entered at least one of the times.</summary>
    public bool Corrected { get; set; }
}

/// <summary>A day with no attendance at all, and how many shifts were planned on it.</summary>
public class AttendanceNotUploadedDto
{
    public DateTime Date { get; set; }
    public int ShiftsPlanned { get; set; }
}

public abstract class AttendanceReportDto
{
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public List<AttendanceNotUploadedDto> NotUploaded { get; set; } = [];
}

public class AttendanceExceptionsReportDto : AttendanceReportDto
{
    public List<AttendanceDayDto> LateOrEarly { get; set; } = [];
    public List<AttendanceDayDto> Absent { get; set; } = [];
    public List<AttendanceDayDto> MissingPunches { get; set; } = [];
    public List<AttendanceDayDto> OutsideShift { get; set; } = [];
}

public class AttendanceHoursReportDto : AttendanceReportDto
{
    public List<AttendancePersonHoursDto> People { get; set; } = [];
    public List<AttendanceDayDto> Days { get; set; } = [];
}

public class AttendancePersonHoursDto
{
    public string StaffNumber { get; set; }
    public string StaffName { get; set; }
    public string Department { get; set; }
    /// <summary>The first day of the month the figures cover.</summary>
    public DateTime Month { get; set; }
    /// <summary>Shifts the person was expected for: not on leave, suspended, a holiday, or a day without an upload.</summary>
    public int ShiftsExpected { get; set; }
    public int ShiftsAttended { get; set; }
    public int DaysAbsent { get; set; }
    public int DaysWithMissingPunch { get; set; }
    public int DaysLate { get; set; }
    public double PlannedHours { get; set; }
    public double WorkedHours { get; set; }
    /// <summary>Hours worked past the planned length of a shift, and all hours on days without one. Not approved overtime.</summary>
    public double ExtraHours { get; set; }
    public double HoursWithoutShift { get; set; }
}

public class AttendanceTrendReportDto : AttendanceReportDto
{
    public List<AttendanceTrendDto> Departments { get; set; } = [];
    public List<AttendanceTrendDto> Days { get; set; } = [];
}

public class AttendanceTrendDto
{
    /// <summary>The first day of the month for a department, or the day itself.</summary>
    public DateTime Period { get; set; }
    /// <summary>Empty in the figures by day.</summary>
    public string Department { get; set; }
    public int ShiftsExpected { get; set; }
    public int ShiftsAttended { get; set; }
    public int Absent { get; set; }
    public int Late { get; set; }
    public int LeftEarly { get; set; }
    public int MissingPunches { get; set; }
    /// <summary>Empty when nobody was expected.</summary>
    public double? AttendancePercent { get; set; }
}
