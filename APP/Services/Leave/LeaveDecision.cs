using DOMAIN.Entities.LeaveRequests;
using SHARED;

namespace APP.Services.Leave;

public static class LeaveDecision
{
    /// <summary>
    /// Why this person cannot decide this request now, or null. Staff ask for their own leave, so nobody decides their own,
    /// and a request that was cancelled or already decided stays as it is.
    /// </summary>
    public static Error Refused(LeaveRequest request, Guid userId)
    {
        if (request.LeaveStatus is not (LeaveStatus.Pending or LeaveStatus.Reapplied))
            return Error.Conflict("LeaveRequest.Closed", "This leave request is no longer waiting for a decision.");
        return request.Employee?.UserId == userId
            ? Error.Forbidden("LeaveRequest.Own", "You cannot decide your own leave. Hand this approval over to someone else.")
            : null;
    }
}
