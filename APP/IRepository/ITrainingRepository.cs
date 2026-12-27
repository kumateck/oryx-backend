using APP.Utils;
using DOMAIN.Entities.StaffTraining;
using SHARED;

namespace APP.IRepository;

public interface ITrainingRepository
{
    Task<Result<List<SkillDto>>> GetSkills();
    Task<Result<List<SkillOptionDto>>> GetSkillOptions();
    Task<Result<List<NamedItemDto>>> GetOperations();
    Task<Result<Guid>> CreateSkill(SaveSkillRequest request);
    Task<Result> UpdateSkill(Guid id, SaveSkillRequest request);
    Task<Result> DeleteSkill(Guid id, Guid userId);

    Task<Result<Paginateable<IEnumerable<TrainingRecordDto>>>> GetRecords(int page, int pageSize, string searchQuery, Guid? skillId, Guid? departmentId, TrainingState? state);
    Task<Result<List<TraineeDto>>> GetTrainees(Guid departmentId);
    Task<Result<List<Guid>>> CreateRecords(CreateTrainingRecordsRequest request);
    Task<Result> WithdrawRecord(Guid id, WithdrawTrainingRecordRequest request);
}
