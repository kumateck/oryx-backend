
namespace DOMAIN.Entities.AttendanceRecords;

public class GeneralAttendanceReportResponse
{
    /// <summary>The day the figures are for.</summary>
    public DateTime Date { get; set; }
    public List<GeneralAttendanceReportDto> DepartmentReports { get; set; }
    public GeneralSystemReport SystemStatistics { get; set; }
}
public class GeneralAttendanceReportDto
{
    public string DepartmentName { get; set; }
    /// <summary>Everybody employed that day, whether they came or not.</summary>
    public int PermanentStaff { get; set; }
    public int CasualStaff { get; set; }
    public int TotalStaff => PermanentStaff + CasualStaff;

    public int PermanentPresent { get; set; }
    public int CasualPresent { get; set; }

    /// <summary>People present by when their shift starts: 05:00, 07:00, 11:00 and 17:00 begin the four parts.</summary>
    public int PermanentEarlyMorning { get; set; }
    public int PermanentMorning { get; set; }
    public int PermanentAfternoon { get; set; }
    public int PermanentNight { get; set; }

    public int CasualEarlyMorning { get; set; }
    public int CasualMorning { get; set; }
    public int CasualAfternoon { get; set; }
    public int CasualNight { get; set; }
    /// <summary>Came to work without a planned shift.</summary>
    public int PresentWithoutShift { get; set; }
    public int ApprovedLeaves { get; set; }
    public int UnpaidLeaves { get; set; }
    /// <summary>Did not come to a planned shift and had no approved reason.</summary>
    public int Absences { get; set; }
    /// <summary>One or two days off that were approved.</summary>
    public int ApprovedAbsences { get; set; }
    public int OfficialDuties { get; set; }
    /// <summary>No record and nothing to say why: no shift planned, a holiday, a shift still running or no upload yet.</summary>
    public int NotRecorded { get; set; }
    public int Suspensions { get; set; }
    public int SickLeaves { get; set; }
    public int MaternityLeaves { get; set; }

}

public class GeneralSystemReport
{
    public List<SystemGeneralStaffCountDto> Departments { get; set; }
    public SystemGeneralStats Totals { get; set; }

}

public class SystemGeneralStats
{
    public int NumberOfPermanentLeaves { get; set; }
    public int NumberOfCasualLeaves { get; set; }

    public int NumberOfPermanentSickLeaves { get; set; }
    public int NumberOfCasualSickLeaves { get; set; }

    public int NumberOfPermanentMaternityLeave { get; set; }
    public int NumberOfCasualMaternityLeave { get; set; }

    public int NumberOfPermanentUnpaidLeaves { get; set; }
    public int NumberOfCasualUnpaidLeaves { get; set; }

    public int NumberOfPermanentApprovedAbsences { get; set; }
    public int NumberOfCasualApprovedAbsences { get; set; }

    /// <summary>Did not come to a planned shift and had no approved reason.</summary>
    public int NumberOfPermanentAbsentEmployees { get; set; }
    public int NumberOfCasualAbsentEmployees { get; set; }

    public int NumberOfPermanentOfficialDuty { get; set; }
    public int NumberOfCasualOfficialDuty { get; set; }

    public int NumberOfPermanentSuspensions { get; set; }
    public int NumberOfCasualSuspensions { get; set; }
}

public class SystemGeneralStaffCountDto : SystemGeneralStats
{
    public string Department { get; set; }
}