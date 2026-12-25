using APP.Services.Shifts;
using APP.Services.Training;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.StaffTraining;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>
/// The safety certificates of employees. They are HR's training records, never a copy: this only ever reads, records or withdraws records of
/// skills marked as safety certificates. Anything else is "not found", and a skill that loses the mark takes its records with it.
/// </summary>
public sealed class EhsCertificates(ApplicationDbContext db)
{
    private IQueryable<TrainingRecord> Certificates => db.TrainingRecords.AsNoTracking().Where(item => item.Skill.IsSafetyCertificate);

    /// <summary>Everybody's certificates, what needs a renewal first. Older ones, withdrawn ones and people who left come last.</summary>
    public async Task<Result<Paginateable<IEnumerable<EhsCertificateDto>>>> List(EhsCertificateQuery query, Guid actor)
    {
        var access = await EhsAccess.For(db, actor);
        if (!access.Holds(PermissionKeys.CanViewSafetyCertificates)) return EhsWork.Refused(PermissionKeys.CanViewSafetyCertificates);
        var found = Certificates;
        if (query.SkillId is { } skill) found = found.Where(item => item.SkillId == skill);
        if (query.DepartmentId is { } department) found = found.Where(item => item.Employee.DepartmentId == department);
        if (!string.IsNullOrWhiteSpace(query.SearchQuery))
        {
            var search = query.SearchQuery.Trim().ToLower();
            found = found.Where(item => (item.Employee.FirstName + " " + item.Employee.LastName).ToLower().Contains(search)
                || item.Skill.Name.ToLower().Contains(search) || item.DocumentNumber.ToLower().Contains(search));
        }
        var records = found.Select(TrainingRecords.AsRecord(db, ShiftRoster.Utc(DateTime.UtcNow)));
        if (query.State is { } state) records = records.Where(item => item.State == state);
        var files = access.Holds(PermissionKeys.CanViewEhsFile);
        return await PaginationHelper.GetPaginatedResultAsync(records.OrderBy(item => item.Left)
            .ThenBy(item => item.State == TrainingState.EndingSoon ? 0 : item.State == TrainingState.Expired ? 1 : item.State == TrainingState.Current ? 2 : item.State == TrainingState.Replaced ? 3 : 4)
            .ThenBy(item => item.ExpiresOn == null).ThenBy(item => item.ExpiresOn).ThenBy(item => item.Name).ThenBy(item => item.Id),
            Math.Max(query.Page, 1), Math.Clamp(query.PageSize, 1, 100), item => new EhsCertificateDto
            {
                Id = item.Id, SkillId = item.SkillId, Certificate = item.SkillName, CompletedOn = item.CompletedOn, ExpiresOn = item.ExpiresOn, DocumentNumber = item.DocumentNumber,
                IssuedBy = item.IssuedBy, State = item.State, Files = files ? item.Files : [], EmployeeId = item.EmployeeId, Name = item.Name, Department = item.DepartmentName,
                Left = item.Left, Trainer = item.Trainer, Note = item.Note, RecordedBy = item.RecordedBy, WithdrawnReason = item.WithdrawnReason,
            });
    }

    /// <summary>A person's own certificates. Withdrawn ones are left out: they may have been recorded for the wrong person.</summary>
    public async Task<Result<List<EhsOwnCertificateDto>>> Own(Guid actor)
    {
        var access = await EhsAccess.For(db, actor);
        if (!access.Holds(PermissionKeys.CanViewOwnEhsWork)) return EhsWork.Refused(PermissionKeys.CanViewOwnEhsWork);
        var records = await Certificates.Where(item => item.Employee.UserId == actor && item.WithdrawnAt == null)
            .Select(TrainingRecords.AsRecord(db, ShiftRoster.Utc(DateTime.UtcNow))).ToListAsync();
        var files = access.Holds(PermissionKeys.CanViewEhsFile);
        return records.OrderBy(item => item.State switch { TrainingState.EndingSoon => 0, TrainingState.Expired => 1, TrainingState.Current => 2, _ => 3 })
            .ThenBy(item => item.ExpiresOn ?? DateTime.MaxValue).ThenBy(item => item.SkillName).ThenByDescending(item => item.CompletedOn).Select(item => new EhsOwnCertificateDto
            {
                Id = item.Id, SkillId = item.SkillId, Certificate = item.SkillName, CompletedOn = item.CompletedOn, ExpiresOn = item.ExpiresOn,
                DocumentNumber = item.DocumentNumber, IssuedBy = item.IssuedBy, State = item.State, Files = files ? item.Files : [],
            }).ToList();
    }

    public async Task<Result<EhsCertificateOptionsDto>> Options() => new EhsCertificateOptionsDto
    {
        Certificates = await db.Skills.AsNoTracking().Where(item => item.IsSafetyCertificate).OrderBy(item => item.Name)
            .Select(item => new EhsCertificateKindDto { Id = item.Id, Name = item.Name, ValidMonths = item.ValidMonths, UsuallyIssuedBy = item.UsuallyIssuedBy }).ToListAsync(),
        Departments = await db.Departments.AsNoTracking().OrderBy(item => item.Name).Select(item => new EhsChoiceDto { Id = item.Id, Name = item.Name }).ToListAsync(),
    };

    /// <summary>Records one certificate for everybody who got it, by the same rules as HR. A renewal is simply the next one.</summary>
    public Task<Result<List<Guid>>> Record(CreateTrainingRecordsRequest request, Guid actor) =>
        EhsWork.Write<List<Guid>>(db, TrainingRecords.LockOf(request.SkillId), PermissionKeys.CanRecordSafetyCertificate, actor, _ => TrainingRecords.Add(db, request, onlyCertificates: true));

    /// <summary>Withdraws a certificate with a reason. It stays in the list and no longer counts.</summary>
    public async Task<Result<Guid>> Withdraw(Guid id, WithdrawTrainingRecordRequest request, Guid actor)
    {
        var skill = await TrainingRecords.SkillOf(db, id);
        return await EhsWork.Write<Guid>(db, TrainingRecords.LockOf(skill), PermissionKeys.CanWithdrawSafetyCertificate, actor, async grants =>
        {
            if (!grants.Contains(PermissionKeys.CanViewSafetyCertificates)) return TrainingRecords.NoRecord;
            var done = await TrainingRecords.Withdraw(db, id, request, actor, onlyCertificates: true);
            return done.IsSuccess ? id : done.Error;
        });
    }

    /// <summary>Whether this person may open a certificate's files through EHS: the EHS team, or the person it is for while it counts.</summary>
    internal static bool MaySee(TrainingRecord record, EhsAccess access) => record.Skill.IsSafetyCertificate
        && (access.Holds(PermissionKeys.CanViewSafetyCertificates)
            || access.Holds(PermissionKeys.CanViewOwnEhsWork) && record.WithdrawnAt is null && record.Employee.UserId == access.Actor);
}
