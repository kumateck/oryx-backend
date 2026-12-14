using APP.Utils;
using DOMAIN.Entities.ShiftAssignments;
using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.ShiftSchedules;
using Microsoft.AspNetCore.Http;
using SHARED;

namespace APP.IRepository;

public interface IShiftScheduleRepository
{
    Task<Result<Guid>> CreateShiftSchedule(CreateShiftScheduleRequest request);
    Task<Result<Paginateable<IEnumerable<ShiftScheduleDto>>>> GetShiftSchedules(int page, int pageSize,
        string searchQuery, ScheduleStatus? status, ScheduleFrequency? frequency);
    Task<Result<ShiftScheduleDto>> GetShiftSchedule(Guid id);

    Task<Result<List<ShiftScheduleDto>>> GetShiftScheduleByDepartment(Guid departmentId);
    Task<Result<IEnumerable<ShiftAssignmentDto>>> GetShiftScheduleDayView(Guid shiftScheduleId, DateTime date);

    Task<Result<IEnumerable<ShiftAssignmentDto>>> GetShiftScheduleRangeView(Guid shiftScheduleId, DateTime startDate, DateTime endDate);

    Task<Result<ShiftRosterResultDto>> AssignEmployeesToShift(AssignShiftRequest request);
    Task<Result<ShiftRosterResultDto>> RosterCrews(Guid id, RosterCrewsRequest request);
    Task<Result> SwapShift(SwapShiftRequest request);
    Task<Result> UpdateShiftSchedule(Guid id, CreateShiftScheduleRequest request);

    Task<Result<ShiftRosterResultDto>> UpdateShiftAssignment(Guid id, UpdateShiftAssignment request);
    Task<Result> DeleteShiftSchedule(Guid id, Guid userId, string reason = null);

    Task<Result<ShiftRosterStateDto>> GetRoster(Guid id);
    Task<Result> SubmitRoster(Guid id, RosterDecisionRequest request);
    Task<Result> WithdrawRoster(Guid id);
    Task<Result> ApproveRoster(Guid id, RosterDecisionRequest request);
    Task<Result> ReturnRoster(Guid id, RosterDecisionRequest request);
    Task<Result<ShiftRosterResultDto>> ImportShiftAssignmentsFromExcel(IFormFile file, Guid departmentId, Guid shiftId, string reason = null);
}