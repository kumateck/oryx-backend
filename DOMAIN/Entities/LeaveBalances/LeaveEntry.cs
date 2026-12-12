using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.LeaveRequests;

namespace DOMAIN.Entities.LeaveBalances;

public enum LeaveEntryKind
{
    /// <summary>The difference that brings the balance to the figure HR confirmed, or the figure held before this record began.</summary>
    Opening,
    Given,
    CarriedIn,
    Taken,
    Returned,
    Adjusted,
    CarriedOut,
    Lapsed
}

/// <summary>
/// One line of somebody's leave record. Lines are only ever added, never changed, so a balance is always the sum of the lines
/// of its leave year and can be explained from them.
/// </summary>
public class LeaveEntry : BaseEntity
{
    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; }
    /// <summary>The calendar year the leave year starts in.</summary>
    public int Year { get; set; }
    /// <summary>The day the line is about: the first day of the leave, or the day the days were given.</summary>
    public DateTime Date { get; set; }
    public LeaveEntryKind Kind { get; set; }
    /// <summary>Added when positive, taken away when negative.</summary>
    public decimal Days { get; set; }
    [StringLength(500)] public string Note { get; set; }
    public Guid? LeaveRequestId { get; set; }
    public LeaveRequest LeaveRequest { get; set; }
    /// <summary>Names a line that may exist only once for the person, so running a job twice cannot give days twice.</summary>
    [StringLength(60)] public string Key { get; set; }
}
