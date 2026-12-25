using System.Data;
using System.Linq.Expressions;
using APP.Services.Ehs;
using APP.Services.Shifts;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.StaffTraining;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Training;

/// <summary>
/// How training is recorded, withdrawn and read. HR does it for every skill, the EHS team only for skills marked as safety certificates;
/// the rules are the same, so both come here.
/// </summary>
internal static class TrainingRecords
{
    /// <summary>How long before training runs out it is shown and reminded about.</summary>
    internal const int DaysWarned = 30;

    internal static readonly Error NoSkill = Error.NotFound("Skill.NotFound", "Skill not found.");
    internal static readonly Error NoRecord = Error.NotFound("TrainingRecord.NotFound", "Training record not found.");

    /// <summary>What every change to a skill and its records locks, for <see cref="EhsWork"/>.</summary>
    internal static string LockOf(Guid skill) => $"skill:{skill}";

    /// <summary>One change at a time to a skill and its records, whether HR or the EHS team makes it.</summary>
    internal static async Task<T> Locked<T>(ApplicationDbContext context, Guid skill, Func<Task<T>> change) where T : Result
    {
        await using var transaction = context.Database.IsRelational() ? await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted) : null;
        await EhsWork.Lock(context, LockOf(skill));
        var result = await change();
        if (result.IsSuccess && transaction is not null) await transaction.CommitAsync();
        return result;
    }

    /// <summary>The skill of a record, or an empty ID when there is no such record.</summary>
    internal static Task<Guid> SkillOf(ApplicationDbContext context, Guid record) =>
        context.TrainingRecords.Where(item => item.Id == record).Select(item => item.SkillId).FirstOrDefaultAsync();

    /// <param name="onlyCertificates">Any other skill is answered as if it did not exist.</param>
    internal static async Task<Result<List<Guid>>> Add(ApplicationDbContext context, CreateTrainingRecordsRequest request, bool onlyCertificates)
    {
        var skill = await context.Skills.FirstOrDefaultAsync(item => item.Id == request.SkillId && (!onlyCertificates || item.IsSafetyCertificate));
        if (skill is null) return NoSkill;
        var people = (request.EmployeeIds ?? []).Distinct().ToList();
        if (people.Count == 0) return Error.Validation("TrainingRecord.People", "Choose who was trained.");
        var completed = ShiftRoster.Utc(request.CompletedOn);
        if (completed > ShiftRoster.Utc(DateTime.UtcNow)) return Error.Validation("TrainingRecord.CompletedOn", "Training is recorded once it is completed. Choose today or an earlier day.");
        var ends = request.ExpiresOn is { } given ? ShiftRoster.Utc(given) : skill.ValidMonths is { } months ? completed.AddMonths(months) : (DateTime?)null;
        if (ends < completed) return Error.Validation("TrainingRecord.ExpiresOn", "The last valid day must be on or after the day it was completed.");
        if (request.Trainer?.Trim().Length > 200) return Error.Validation("TrainingRecord.Trainer", "Keep the trainer under 200 characters.");
        if (request.Note?.Trim().Length > 1000) return Error.Validation("TrainingRecord.Note", "Keep the note under 1000 characters.");
        if (request.DocumentNumber?.Trim().Length > 100) return Error.Validation("TrainingRecord.DocumentNumber", "Keep the document number under 100 characters.");
        if (request.IssuedBy?.Trim().Length > 200) return Error.Validation("TrainingRecord.IssuedBy", "Keep who issued it under 200 characters.");

        if (await context.Employees.CountAsync(item => people.Contains(item.Id) && item.Status == EmployeeStatus.Active) != people.Count)
            return Error.Validation("TrainingRecord.People", "One or more of the people are no longer active employees.");
        var already = await context.TrainingRecords
            .Where(item => people.Contains(item.EmployeeId) && item.SkillId == skill.Id && item.CompletedOn == completed && item.WithdrawnAt == null)
            .Select(item => item.Employee.FirstName + " " + item.Employee.LastName).ToListAsync();
        if (already.Count > 0)
            return Error.Conflict("TrainingRecord.Exists", $"Already recorded on {ShiftRules.Day(completed)}: {string.Join(", ", already)}.");

        var records = people.Select(person => new TrainingRecord
        {
            Id = Guid.NewGuid(), EmployeeId = person, SkillId = skill.Id, CompletedOn = completed, ExpiresOn = ends,
            Trainer = Clean(request.Trainer), Note = Clean(request.Note), DocumentNumber = Clean(request.DocumentNumber), IssuedBy = Clean(request.IssuedBy),
        }).ToList();
        context.TrainingRecords.AddRange(records);
        await context.SaveChangesAsync();
        return records.Select(item => item.Id).ToList();
    }

    /// <param name="onlyCertificates">A record of any other skill is answered as if it did not exist.</param>
    internal static async Task<Result> Withdraw(ApplicationDbContext context, Guid id, WithdrawTrainingRecordRequest request, Guid? actor, bool onlyCertificates)
    {
        if (string.IsNullOrWhiteSpace(request?.Reason)) return Error.Validation("TrainingRecord.Reason", "Say why the record is withdrawn.");
        if (request.Reason.Trim().Length > 1000) return Error.Validation("TrainingRecord.Reason", "Keep the reason under 1000 characters.");
        var record = await context.TrainingRecords.FirstOrDefaultAsync(item => item.Id == id && (!onlyCertificates || item.Skill.IsSafetyCertificate));
        if (record is null) return NoRecord;
        if (record.WithdrawnAt is not null) return Error.Conflict("TrainingRecord.Withdrawn", "This record was already withdrawn.");
        record.WithdrawnAt = DateTime.UtcNow;
        record.WithdrawnById = actor;
        record.WithdrawnReason = request.Reason.Trim();
        await context.SaveChangesAsync();
        return Result.Success();
    }

    internal static Expression<Func<TrainingRecord, TrainingRecordDto>> AsRecord(ApplicationDbContext context, DateTime today)
    {
        var soon = today.AddDays(DaysWarned);
        return item => new TrainingRecordDto
        {
            Id = item.Id, EmployeeId = item.EmployeeId, Name = item.Employee.FirstName + " " + item.Employee.LastName, StaffNumber = item.Employee.StaffNumber,
            DepartmentName = item.Employee.Department == null ? null : item.Employee.Department.Name, SkillId = item.SkillId, SkillName = item.Skill.Name,
            CompletedOn = item.CompletedOn, ExpiresOn = item.ExpiresOn, Trainer = item.Trainer, Note = item.Note, WithdrawnReason = item.WithdrawnReason,
            DocumentNumber = item.DocumentNumber, IssuedBy = item.IssuedBy, IsSafetyCertificate = item.Skill.IsSafetyCertificate, Left = item.Employee.Status != EmployeeStatus.Active,
            RecordedBy = item.CreatedBy == null ? null : item.CreatedBy.FirstName + " " + item.CreatedBy.LastName,
            Files = context.EhsFiles.Where(file => file.TrainingRecordId == item.Id).OrderBy(file => file.CreatedAt)
                .Select(file => new EhsFileDto { Id = file.Id, Name = file.Name, ContentType = file.ContentType, Size = file.Size }).ToList(),
            State = item.WithdrawnAt != null ? TrainingState.Withdrawn
                : context.TrainingRecords.Any(later => later.EmployeeId == item.EmployeeId && later.SkillId == item.SkillId && later.WithdrawnAt == null
                    && later.CompletedOn > item.CompletedOn) ? TrainingState.Replaced
                : item.ExpiresOn < today ? TrainingState.Expired
                : item.ExpiresOn <= soon ? TrainingState.EndingSoon : TrainingState.Current,
        };
    }

    private static string Clean(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
