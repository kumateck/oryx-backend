using DOMAIN.Entities.ShiftPatterns;
using SHARED;

namespace APP.IRepository;

public interface IShiftPatternRepository
{
    Task<Result<Guid>> CreateShiftPattern(CreateShiftPatternRequest request);
    Task<Result<List<ShiftPatternDto>>> GetShiftPatterns();
    Task<Result> UpdateShiftPattern(Guid id, CreateShiftPatternRequest request);
    Task<Result> DeleteShiftPattern(Guid id, Guid userId);
}
