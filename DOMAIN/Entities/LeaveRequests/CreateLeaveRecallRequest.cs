using System.ComponentModel.DataAnnotations;

namespace DOMAIN.Entities.LeaveRequests;

public class CreateLeaveRecallRequest
{

    [Required] public Guid EmployeeId { get; set; }
    /// <summary>The leave being ended. When empty, the one under way today is used.</summary>
    public Guid? LeaveRequestId { get; set; }
    [Required] public DateTime RecallDate { get; set; }

    public string RecallReason { get; set; }
}