using APP.Utils;
using DOMAIN.Entities.MedicalChecks;
using SHARED;

namespace APP.IRepository;

public interface IMedicalCheckRepository
{
    Task<Result<Paginateable<IEnumerable<MedicalDueDto>>>> GetDue(MedicalDueState? state, string searchQuery, int page, int pageSize, Guid actorId);
    Task<Result<Paginateable<IEnumerable<MedicalCheckDto>>>> GetChecks(string searchQuery, Guid? employeeId, MedicalResult? result, int page, int pageSize, Guid actorId);
    Task<Result<MedicalCheckOptionsDto>> GetOptions(Guid actorId);
    Task<Result<Guid>> Record(CreateMedicalCheckRequest request, Guid actorId);
    Task<Result> Update(Guid id, SaveMedicalCheckRequest request, Guid actorId);
    Task<Result> Delete(Guid id, Guid actorId);
    Task<Result<MedicalCheckTypesDto>> GetTypes();
    Task<Result<Guid>> CreateType(SaveMedicalCheckTypeRequest request, Guid actorId);
    Task<Result> UpdateType(Guid id, SaveMedicalCheckTypeRequest request, Guid actorId);
    Task<Result> DeleteType(Guid id, Guid actorId);
}
