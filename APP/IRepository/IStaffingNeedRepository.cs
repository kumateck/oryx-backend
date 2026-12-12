using DOMAIN.Entities.StaffingNeeds;
using SHARED;

namespace APP.IRepository;

public interface IStaffingNeedRepository
{
    Task<Result<List<StaffingNeedDto>>> GetNeeds();
    Task<Result<Guid>> CreateNeed(SaveStaffingNeedRequest request);
    Task<Result> UpdateNeed(Guid id, SaveStaffingNeedRequest request);
    Task<Result> DeleteNeed(Guid id, Guid userId);
}
