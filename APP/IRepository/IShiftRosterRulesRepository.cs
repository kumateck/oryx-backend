using DOMAIN.Entities.ShiftRosters;
using SHARED;

namespace APP.IRepository;

public interface IShiftRosterRulesRepository
{
    Task<Result<ShiftRosterRulesDto>> GetRules();
    Task<Result> UpdateRules(ShiftRosterRulesDto request);
}
