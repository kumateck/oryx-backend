using DOMAIN.Entities.LeaveRequests;
using SHARED;

namespace APP.Services.Leave;

public static class LeaveDecision
{
    /// <summary>
    /// Why nobody can decide this request now, or null. A request that was cancelled or already decided stays as it is.
    /// Who may decide is the workflow's matter, like every other document.
    /// </summary>
    public static Error Refused(LeaveRequest request) =>
        request.LeaveStatus is LeaveStatus.Pending or LeaveStatus.Reapplied ? null
            : Error.Conflict("LeaveRequest.Closed", "This leave request is no longer waiting for a decision.");
}
