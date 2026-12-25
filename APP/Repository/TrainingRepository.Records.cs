using APP.Services.Shifts;
using APP.Services.Training;
using APP.Utils;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.StaffTraining;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class TrainingRepository
{
    /// <summary>How long before training runs out it is shown and reminded about.</summary>
    public const int DaysWarned = TrainingRecords.DaysWarned;

    public async Task<Result<Paginateable<IEnumerable<TrainingRecordDto>>>> GetRecords(int page, int pageSize, string searchQuery, Guid? skillId,
        Guid? departmentId, TrainingState? state)
    {
        var query = context.TrainingRecords.AsNoTracking();
        if (skillId is { } skill) query = query.Where(item => item.SkillId == skill);
        if (departmentId is { } department) query = query.Where(item => item.Employee.DepartmentId == department);
        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            var search = searchQuery.Trim().ToLower();
            query = query.Where(item => (item.Employee.FirstName + " " + item.Employee.LastName).ToLower().Contains(search)
                || item.Employee.StaffNumber.ToLower().Contains(search) || item.Skill.Name.ToLower().Contains(search) || item.DocumentNumber.ToLower().Contains(search));
        }
        var records = query.Select(TrainingRecords.AsRecord(context, ShiftRoster.Utc(DateTime.UtcNow)));
        if (state is { } wanted) records = records.Where(item => item.State == wanted);
        return await PaginationHelper.GetPaginatedResultAsync(
            records.OrderByDescending(item => item.CompletedOn).ThenBy(item => item.Name).ThenBy(item => item.Id), page, pageSize, item => item);
    }

    public async Task<Result<List<TraineeDto>>> GetTrainees(Guid departmentId) =>
        await context.Employees.AsNoTracking().IgnoreAutoIncludes()
            .Where(item => item.DepartmentId == departmentId && item.Status == EmployeeStatus.Active)
            .OrderBy(item => item.FirstName).ThenBy(item => item.LastName)
            .Select(item => new TraineeDto { Id = item.Id, Name = item.FirstName + " " + item.LastName, StaffNumber = item.StaffNumber }).ToListAsync();

    /// <summary>Records one training for everyone who took it. Nobody is recorded unless all of them can be.</summary>
    public async Task<Result<List<Guid>>> CreateRecords(CreateTrainingRecordsRequest request) =>
        await TrainingRecords.Locked(context, request.SkillId, () => TrainingRecords.Add(context, request, onlyCertificates: false));

    public async Task<Result> WithdrawRecord(Guid id, WithdrawTrainingRecordRequest request)
    {
        var skill = await TrainingRecords.SkillOf(context, id);
        return await TrainingRecords.Locked(context, skill, () => TrainingRecords.Withdraw(context, id, request, currentUser.UserId, onlyCertificates: false));
    }
}
