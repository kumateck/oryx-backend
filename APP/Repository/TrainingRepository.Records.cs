using System.Linq.Expressions;
using APP.Services.Shifts;
using APP.Utils;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.StaffTraining;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class TrainingRepository
{
    /// <summary>How long before training runs out it is shown and reminded about.</summary>
    public const int DaysWarned = 30;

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
                || item.Employee.StaffNumber.ToLower().Contains(search) || item.Skill.Name.ToLower().Contains(search));
        }
        var records = query.Select(AsRecord(context, ShiftRoster.Utc(DateTime.UtcNow)));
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
    public async Task<Result> CreateRecords(CreateTrainingRecordsRequest request)
    {
        var skill = await context.Skills.FirstOrDefaultAsync(item => item.Id == request.SkillId);
        if (skill is null) return SkillNotFound;
        var people = (request.EmployeeIds ?? []).Distinct().ToList();
        if (people.Count == 0) return Error.Validation("TrainingRecord.People", "Choose who was trained.");
        var completed = ShiftRoster.Utc(request.CompletedOn);
        if (completed > ShiftRoster.Utc(DateTime.UtcNow)) return Error.Validation("TrainingRecord.CompletedOn", "Training is recorded once it is completed. Choose today or an earlier day.");
        var ends = request.ExpiresOn is { } given ? ShiftRoster.Utc(given) : skill.ValidMonths is { } months ? completed.AddMonths(months) : (DateTime?)null;
        if (ends < completed) return Error.Validation("TrainingRecord.ExpiresOn", "The last valid day must be on or after the day it was completed.");
        if (request.Trainer?.Trim().Length > 200) return Error.Validation("TrainingRecord.Trainer", "Keep the trainer under 200 characters.");
        if (request.Note?.Trim().Length > 1000) return Error.Validation("TrainingRecord.Note", "Keep the note under 1000 characters.");

        if (await context.Employees.CountAsync(item => people.Contains(item.Id) && item.Status == EmployeeStatus.Active) != people.Count)
            return Error.Validation("TrainingRecord.People", "One or more of the people are no longer active employees.");
        var already = await context.TrainingRecords
            .Where(item => people.Contains(item.EmployeeId) && item.SkillId == skill.Id && item.CompletedOn == completed && item.WithdrawnAt == null)
            .Select(item => item.Employee.FirstName + " " + item.Employee.LastName).ToListAsync();
        if (already.Count > 0)
            return Error.Conflict("TrainingRecord.Exists", $"Already recorded on {ShiftRules.Day(completed)}: {string.Join(", ", already)}.");

        context.TrainingRecords.AddRange(people.Select(person => new TrainingRecord
        {
            Id = Guid.NewGuid(), EmployeeId = person, SkillId = skill.Id, CompletedOn = completed, ExpiresOn = ends,
            Trainer = Clean(request.Trainer), Note = Clean(request.Note),
        }));
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> WithdrawRecord(Guid id, WithdrawTrainingRecordRequest request)
    {
        if (string.IsNullOrWhiteSpace(request?.Reason)) return Error.Validation("TrainingRecord.Reason", "Say why the record is withdrawn.");
        if (request.Reason.Trim().Length > 1000) return Error.Validation("TrainingRecord.Reason", "Keep the reason under 1000 characters.");
        var record = await context.TrainingRecords.FirstOrDefaultAsync(item => item.Id == id);
        if (record is null) return Error.NotFound("TrainingRecord.NotFound", "Training record not found.");
        if (record.WithdrawnAt is not null) return Error.Conflict("TrainingRecord.Withdrawn", "This record was already withdrawn.");
        record.WithdrawnAt = DateTime.UtcNow;
        record.WithdrawnById = currentUser.UserId;
        record.WithdrawnReason = request.Reason.Trim();
        await context.SaveChangesAsync();
        return Result.Success();
    }

    private static Expression<Func<TrainingRecord, TrainingRecordDto>> AsRecord(INFRASTRUCTURE.Context.ApplicationDbContext context, DateTime today)
    {
        var soon = today.AddDays(DaysWarned);
        return item => new TrainingRecordDto
        {
            Id = item.Id, EmployeeId = item.EmployeeId, Name = item.Employee.FirstName + " " + item.Employee.LastName, StaffNumber = item.Employee.StaffNumber,
            DepartmentName = item.Employee.Department == null ? null : item.Employee.Department.Name, SkillId = item.SkillId, SkillName = item.Skill.Name,
            CompletedOn = item.CompletedOn, ExpiresOn = item.ExpiresOn, Trainer = item.Trainer, Note = item.Note, WithdrawnReason = item.WithdrawnReason,
            RecordedBy = item.CreatedBy == null ? null : item.CreatedBy.FirstName + " " + item.CreatedBy.LastName,
            State = item.WithdrawnAt != null ? TrainingState.Withdrawn
                : context.TrainingRecords.Any(later => later.EmployeeId == item.EmployeeId && later.SkillId == item.SkillId && later.WithdrawnAt == null
                    && later.CompletedOn > item.CompletedOn) ? TrainingState.Replaced
                : item.ExpiresOn < today ? TrainingState.Expired
                : item.ExpiresOn <= soon ? TrainingState.EndingSoon : TrainingState.Current,
        };
    }
}
