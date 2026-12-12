using System.ComponentModel.DataAnnotations;

namespace DOMAIN.Entities.LeaveBalances;

public class LeaveBalanceDto
{
    public Guid EmployeeId { get; set; }
    public string EmployeeName { get; set; }
    public string StaffNumber { get; set; }
    public string Department { get; set; }
    public string Designation { get; set; }
    /// <summary>The calendar year the leave year starts in.</summary>
    public int Year { get; set; }
    public decimal DaysPerYear { get; set; }
    /// <summary>Everything given, carried in, opened with or adjusted.</summary>
    public decimal Allowed { get; set; }
    /// <summary>Approved leave of this year, taken or still to come.</summary>
    public decimal Used { get; set; }
    /// <summary>Held by requests that are still waiting for approval.</summary>
    public decimal Waiting { get; set; }
    /// <summary>Days that expired or moved to the next year.</summary>
    public decimal Closed { get; set; }
    public decimal Balance { get; set; }
    /// <summary>True once HR has confirmed a starting figure, or the person has only ever had days given by the rules.</summary>
    public bool Confirmed { get; set; }
}

public class LeaveStatementDto
{
    public LeaveBalanceDto Balance { get; set; }
    public DateTime YearStart { get; set; }
    public DateTime YearEnd { get; set; }
    /// <summary>Carried days that will expire unless they are used by <see cref="CarriedUntil"/>.</summary>
    public decimal CarriedLeft { get; set; }
    public DateTime? CarriedUntil { get; set; }
    /// <summary>The years that have lines, newest first.</summary>
    public List<int> Years { get; set; } = [];
    /// <summary>The person's own days for this year, when HR set them.</summary>
    public Guid? EntitlementId { get; set; }
    public List<LeaveLineDto> Lines { get; set; } = [];
}

public class LeaveLineDto
{
    public Guid Id { get; set; }
    public DateTime RecordedAt { get; set; }
    public DateTime Date { get; set; }
    public LeaveEntryKind Kind { get; set; }
    public decimal Days { get; set; }
    public decimal Balance { get; set; }
    public string Note { get; set; }
    public Guid? LeaveRequestId { get; set; }
    /// <summary>Empty when the system added the line.</summary>
    public string RecordedBy { get; set; }
}

public class AdjustLeaveBalanceRequest
{
    [Required] public decimal Days { get; set; }
    [Required, StringLength(400)] public string Reason { get; set; }
}

public class SetOpeningBalancesRequest
{
    [Required] public List<OpeningBalanceDto> Balances { get; set; } = [];
}

public class OpeningBalanceDto
{
    [Required] public string StaffNumber { get; set; }
    /// <summary>The days the person has left today, after any leave already requested in the system.</summary>
    [Required] public decimal Days { get; set; }
}

public class MyLeaveDto
{
    /// <summary>False when the signed-in account is not linked to an employee.</summary>
    public bool IsEmployee { get; set; }
    public LeaveStatementDto Statement { get; set; }
    public List<MyLeaveRequestDto> Requests { get; set; } = [];
}

public class MyLeaveRequestDto
{
    public Guid Id { get; set; }
    public string LeaveType { get; set; }
    public LeaveRequests.RequestCategory Category { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public LeaveRequests.LeaveStatus Status { get; set; }
    public int Days { get; set; }
}

/// <summary>Leave the signed-in person asks for themselves. It has no employee: that is always whoever is signed in.</summary>
public class RequestOwnLeaveRequest
{
    public Guid LeaveTypeId { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public string ContactPerson { get; set; }
    public string ContactPersonNumber { get; set; }
    public string Justification { get; set; }
}

public class OwnLeaveTypeDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
}
