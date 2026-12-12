using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.ShiftSchedules;
using DOMAIN.Entities.ShiftTypes;

namespace DOMAIN.Entities.ShiftSwaps;

public enum ShiftSwapStatus
{
    AwaitingColleague = 0,
    AwaitingApproval = 1,
    Approved = 2,
    Declined = 3,
    Rejected = 4,
    Cancelled = 5,
    Expired = 6
}

/// <summary>Someone asks a colleague to take their shift, or to exchange it for one of the colleague's.</summary>
public class ShiftSwapRequest : BaseEntity
{
    public Guid ShiftScheduleId { get; set; }
    public ShiftSchedule ShiftSchedule { get; set; }
    public Guid RequesterId { get; set; }
    public Employee Requester { get; set; }
    public Guid ColleagueId { get; set; }
    public Employee Colleague { get; set; }

    /// <summary>The requester's shift as it was when they asked. It must still be the same when the swap is approved.</summary>
    public Guid ShiftAssignmentId { get; set; }
    public DateTime ScheduleDate { get; set; }
    public Guid ShiftTypeId { get; set; }
    public ShiftType ShiftType { get; set; }

    /// <summary>The colleague's shift the requester takes in return, if any.</summary>
    public Guid? ReturnAssignmentId { get; set; }
    public DateTime? ReturnDate { get; set; }
    public Guid? ReturnShiftTypeId { get; set; }
    public ShiftType ReturnShiftType { get; set; }

    public string Reason { get; set; }
    public ShiftSwapStatus Status { get; set; }

    /// <summary>When the colleague agreed or declined.</summary>
    public DateTime? AnsweredAt { get; set; }
    public Guid? DecidedById { get; set; }
    public Users.User DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecisionComment { get; set; }
}

public class CreateShiftSwapRequest
{
    [Required] public Guid ShiftAssignmentId { get; set; }
    [Required] public Guid ColleagueId { get; set; }
    public Guid? ReturnAssignmentId { get; set; }
    public string Reason { get; set; }
}

public class ShiftSwapDto
{
    public Guid Id { get; set; }
    public Guid ShiftScheduleId { get; set; }
    public string ScheduleName { get; set; }
    public string DepartmentName { get; set; }
    public Guid RequesterId { get; set; }
    public string RequesterName { get; set; }
    public Guid ColleagueId { get; set; }
    public string ColleagueName { get; set; }
    public DateTime ScheduleDate { get; set; }
    public string ShiftName { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public DateTime? ReturnDate { get; set; }
    public string ReturnShiftName { get; set; }
    public TimeOnly? ReturnStartTime { get; set; }
    public TimeOnly? ReturnEndTime { get; set; }
    public string Reason { get; set; }
    public ShiftSwapStatus Status { get; set; }
    public DateTime RequestedAt { get; set; }
    public string DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecisionComment { get; set; }
}

public class MyShiftsDto
{
    /// <summary>False when the login is not linked to an active employee record, so there is nothing to show.</summary>
    public bool IsEmployee { get; set; }
    public Guid? EmployeeId { get; set; }
    public ShiftSwapRule Swaps { get; set; }
    public List<MyShiftDto> Shifts { get; set; } = [];
}

public class MyShiftDto
{
    public Guid Id { get; set; }
    public DateTime ScheduleDate { get; set; }
    public string ShiftName { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public int UnpaidBreakMinutes { get; set; }
    public string ScheduleName { get; set; }
    public string CategoryName { get; set; }

    /// <summary>The shift is part of a swap that has not been decided.</summary>
    public bool SwapPending { get; set; }
}

public class SwapColleagueDto
{
    public Guid EmployeeId { get; set; }
    public string Name { get; set; }

    /// <summary>Whether they could take the shift without giving one back. The reason they cannot is not shared with staff.</summary>
    public bool Available { get; set; }
}
