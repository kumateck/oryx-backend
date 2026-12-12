using APP.Utils;
using DOMAIN.Entities.LeaveRequests;
using SHARED;

namespace APP.IRepository;

public interface ILeaveRequestRepository
{
    Task<Result<Guid>> CreateLeaveOrAbsenceRequest(CreateLeaveRequest leaveRequest);
    Task<Result<Paginateable<IEnumerable<LeaveRequestDto>>>> GetLeaveRequests(int page, int pageSize,
        string searchQuery, LeaveStatus? status, RequestCategory? leaveCategory, Guid? departmentId);
    Task<Result<LeaveRequestDto>> GetLeaveRequest(Guid leaveRequestId);
    Task<Result> UpdateLeaveRequest(Guid leaveRequestId, CreateLeaveRequest leaveRequest, Guid? actorId = null);
    Task<Result> ReapplyLeaveRequest(Guid leaveRequestId, ReapplyLeaveRequest reapplyLeaveRequest, Guid? actorId = null);
    Task<Result> SubmitLeaveRecallRequest(CreateLeaveRecallRequest leaveRecallRequest);
    Task<Result> DeleteLeaveRequest(Guid leaveRequestId, Guid userId);
    Task<Result> CancelLeaveRequest(Guid leaveRequestId);
    Task<Result<List<DOMAIN.Entities.LeaveBalances.OwnLeaveTypeDto>>> GetOwnLeaveTypes(Guid userId);
    Task<Result<Guid>> RequestOwnLeave(DOMAIN.Entities.LeaveBalances.RequestOwnLeaveRequest request, Guid userId);
    Task<Result> CancelOwnLeave(Guid id, Guid userId);
}