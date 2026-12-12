using DOMAIN.Entities.ShiftCrews;
using SHARED;

namespace APP.IRepository;

public interface IShiftCrewRepository
{
    Task<Result<Guid>> CreateShiftCrew(CreateShiftCrewRequest request);
    Task<Result<List<ShiftCrewDto>>> GetShiftCrews(Guid? departmentId);
    Task<Result<List<ShiftCrewCandidateDto>>> GetCandidates(Guid departmentId);
    Task<Result> UpdateShiftCrew(Guid id, CreateShiftCrewRequest request);
    Task<Result> DeleteShiftCrew(Guid id, Guid userId);
}
