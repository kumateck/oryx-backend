namespace DOMAIN.Entities.AttendanceRecords;

/// <summary>What an attendance upload did: the records saved, the ones Oryx already had, and the rows left out.</summary>
public class AttendanceUploadResultDto
{
    public int Saved { get; set; }
    /// <summary>Rows that repeat a record already saved or an earlier row of the same file.</summary>
    public int AlreadySaved { get; set; }
    public List<AttendanceUploadDayDto> Days { get; set; } = [];
    public List<AttendanceUploadSkippedDto> Skipped { get; set; } = [];
}

public class AttendanceUploadDayDto
{
    public DateTime Date { get; set; }
    public int Saved { get; set; }
    public int AlreadySaved { get; set; }
}

public class AttendanceUploadSkippedDto
{
    public int Row { get; set; }
    public string StaffNumber { get; set; }
    public string Reason { get; set; }
}
