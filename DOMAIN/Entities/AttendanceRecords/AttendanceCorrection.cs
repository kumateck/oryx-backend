using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.AttendanceRecords;

/// <summary>
/// A clock-in or clock-out that HR entered because the attendance system has none. It is kept beside the uploaded records,
/// which never change, and is withdrawn rather than edited or deleted.
/// </summary>
public class AttendanceCorrection : BaseEntity
{
    public const int LongestReason = 500;

    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; }
    /// <summary>The site's wall clock, like the uploaded records.</summary>
    public DateTime TimeStamp { get; set; }
    public WorkState WorkState { get; set; }
    [StringLength(LongestReason)] public string Reason { get; set; }
    public DateTime? WithdrawnAt { get; set; }
    public Guid? WithdrawnById { get; set; }
    public User WithdrawnBy { get; set; }
    [StringLength(LongestReason)] public string WithdrawnReason { get; set; }
}

public class CreateAttendanceCorrectionRequest
{
    public Guid EmployeeId { get; set; }
    public DateTime TimeStamp { get; set; }
    public WorkState WorkState { get; set; }
    public string Reason { get; set; }
}

public class WithdrawAttendanceCorrectionRequest
{
    public string Reason { get; set; }
}

public class AttendanceCorrectionDto
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public string StaffNumber { get; set; }
    public string StaffName { get; set; }
    public string Department { get; set; }
    public DateTime TimeStamp { get; set; }
    public WorkState WorkState { get; set; }
    public string Reason { get; set; }
    public string EnteredBy { get; set; }
    public DateTime EnteredAt { get; set; }
    public DateTime? WithdrawnAt { get; set; }
    public string WithdrawnBy { get; set; }
    public string WithdrawnReason { get; set; }
}
