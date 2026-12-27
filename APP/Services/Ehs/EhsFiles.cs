using System.IO.Compression;
using APP.Services.Storage;
using APP.Services.Training;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>Photos and documents on EHS records. They are private: only this service opens them, after checking who asks.</summary>
public sealed class EhsFiles(ApplicationDbContext db, IBlobStorageService storage)
{
    public const int Largest = 10 * 1024 * 1024;
    // One answer for "does not exist" and "not yours", so nobody can find out which records exist.
    private static readonly Error NoFile = Error.NotFound("Ehs.File", "The file was not found.");
    private static readonly Error NoRecord = Error.NotFound("Ehs.Record", "The record was not found.");
    private static readonly Error WrongKind = Error.Validation("Ehs.File", "Choose a photo (PNG, JPG or WebP), a PDF, or a Word or Excel file without macros.");

    /// <param name="key">What allows it: the EHS file key, or for HR its own key to record training.</param>
    public async Task<Result<EhsFileDto>> Add(EhsFileOwner owner, Guid recordId, IFormFile file, bool showsInjury, Guid actor, Guid? commentId = null, Guid? questionId = null, string key = PermissionKeys.CanAddEhsFile)
    {
        if (!Enum.IsDefined(owner)) return NoRecord;
        if (file is null || file.Length is 0 or > Largest) return Error.Validation("Ehs.File", "Choose a file of at most 10 MB.");
        // The file goes to the store before the record, so nobody without the right may get this far.
        if (await MayWorkOn(owner, recordId, await EhsAccess.For(db, actor), key) is { } refused) return refused;
        if (commentId is not null && (owner != EhsFileOwner.Action || !await db.EhsComments.AnyAsync(item => item.Id == commentId && item.ActionId == recordId && item.CreatedById == actor)))
            return Error.Validation("Ehs.Comment", "Files can only be added to your own comment on this action.");

        if (await AnswerProblem(owner, recordId, questionId, await EhsAccess.For(db, actor)) is { } wrong) return wrong;

        using var copy = new MemoryStream();
        await file.CopyToAsync(copy);
        var bytes = copy.ToArray();
        if (KindOf(bytes) is not { } kind) return WrongKind;
        if (questionId is not null && !kind.Type.StartsWith("image/") && await db.EhsInspectionQuestions.AnyAsync(item => item.Id == questionId && item.Type == EhsQuestionType.Signature)) return Error.Validation("Ehs.File", "A signature must be a picture.");
        var row = new EhsFile { Id = Guid.NewGuid(), Name = NameOf(file.FileName, kind.Ending), ContentType = kind.Type, Size = bytes.Length, ShowsInjury = showsInjury && owner != EhsFileOwner.TrainingRecord, CommentId = commentId, QuestionId = questionId };
        switch (owner)
        {
            case EhsFileOwner.Report: row.ReportId = recordId; break;
            case EhsFileOwner.Inspection: row.InspectionId = recordId; break;
            case EhsFileOwner.Finding: row.FindingId = recordId; break;
            case EhsFileOwner.Regulation: row.RegulationId = recordId; break;
            case EhsFileOwner.Assessment: row.AssessmentId = recordId; break;
            case EhsFileOwner.LicenceTerm: row.LicenceTermId = recordId; break;
            case EhsFileOwner.TrainingRecord: row.TrainingRecordId = recordId; break;
            default: row.ActionId = recordId; break;
        }
        copy.Position = 0;
        // The stored name says nothing about the file, because storage keeps its own logs.
        var stored = await storage.UploadBlobAsync(EhsFile.Bucket,
            new FormFile(copy, 0, bytes.Length, "file", row.Id + kind.Ending) { Headers = new HeaderDictionary(), ContentType = kind.Type }, row.Id.ToString());
        if (stored.IsFailure) return Error.Failure("Ehs.File", "The file could not be stored. Try again in a moment.");
        return await EhsWork.Write<EhsFileDto>(db, await LockOf(owner, recordId), key, actor, async grants =>
        {
            // The record may have been closed while the file was on its way.
            if (await MayWorkOn(owner, recordId, new EhsAccess(db, actor, grants), key) is { } late) return late;
            // Two signatures may have been on their way at once, or the inspection went to somebody else.
            if (await AnswerProblem(owner, recordId, questionId, new EhsAccess(db, actor, grants)) is { } second) return second;
            db.EhsFiles.Add(row);
            await db.SaveChangesAsync();
            return new EhsFileDto { Id = row.Id, Name = row.Name, ContentType = row.ContentType, Size = row.Size, ShowsInjury = row.ShowsInjury };
        });
    }

    /// <param name="key">What allows it: the EHS file key, or for HR its own key to view training records. That one opens only their files.</param>
    public async Task<Result<(Stream File, string ContentType, string Name)>> Open(Guid id, Guid actor, string key = PermissionKeys.CanViewEhsFile)
    {
        var row = await Load(id);
        if (row is null || !await MaySee(row, await EhsAccess.For(db, actor), key)) return NoFile;
        var file = await storage.GetBlobAsync(EhsFile.Bucket, row.Id.ToString());
        if (file.IsFailure) return Error.Failure("Ehs.File", "The file could not be read. Try again in a moment.");
        file.Value.Stream.Seek(0, SeekOrigin.Begin);
        return (file.Value.Stream, row.ContentType, row.Name);
    }

    /// <summary>Takes a file off a record that is still worked on: the person who added it, or somebody who may edit the record.</summary>
    public async Task<Result<Guid>> Remove(Guid id, Guid actor)
    {
        var (owner, recordId) = OwnerOf(await Load(id));
        return await EhsWork.Write<Guid>(db, await LockOf(owner, recordId), PermissionKeys.CanRemoveEhsFile, actor, async grants =>
        {
            var access = new EhsAccess(db, actor, grants);
            var row = await Load(id);
            if (row is null || !await MaySee(row, access) && row.CreatedById != actor) return NoFile;
            // What a check or a term was based on stays with it. A wrong term is withdrawn, and a new check follows a wrong one.
            if (owner is EhsFileOwner.Assessment or EhsFileOwner.LicenceTerm) return Error.Conflict("Ehs.Kept", "Files of a check or a term are kept with it and cannot be removed.");
            if (await MayWorkOn(owner, recordId, access, PermissionKeys.CanRemoveEhsFile) is { } refused) return refused;
            // What answers a question belongs to the people who answer, whoever added it before the inspection was given to them.
            var answers = row.QuestionId is not null;
            if (answers && !await access.CarriesOut(row.Inspection)) return NotAnswering(row.Inspection);
            if (!answers && row.CreatedById != actor && !access.Holds(await EditKey(owner, recordId))) return Error.Forbidden("Ehs.File", "Only the person who added this file, or the EHS team, can remove it.");
            db.EhsFiles.Remove(row);
            await db.SaveChangesAsync();
            return id;
        });
    }

    /// <summary>Why this file cannot answer that question, or nothing when it can or answers none.</summary>
    private async Task<Error> AnswerProblem(EhsFileOwner owner, Guid recordId, Guid? questionId, EhsAccess access)
    {
        if (questionId is null) return null;
        var question = owner != EhsFileOwner.Inspection ? null : await db.EhsInspectionQuestions.AsNoTracking().Include(item => item.Inspection).FirstOrDefaultAsync(item => item.Id == questionId && item.InspectionId == recordId);
        if (question is null || !EhsChecklists.Filed(question.Type)) return Error.Validation("Ehs.Question", "This question is not answered with a file.");
        if (!await access.CarriesOut(question.Inspection)) return NotAnswering(question.Inspection);
        return question.Type == EhsQuestionType.Signature && await db.EhsFiles.AnyAsync(item => item.QuestionId == questionId) ? Error.Conflict("Ehs.Signed", "This is signed already. Remove that signature first.") : null;
    }

    private static Error NotAnswering(EhsInspection inspection) => Error.Forbidden("Ehs.File", inspection.Kind == EhsInspectionKind.Audit ? "Only the auditors can change the answers." : "Only the inspector can change the answers.");

    /// <summary>What a change to these files locks: for a part of a record the record it belongs to, like every other change to them.</summary>
    private async Task<string> LockOf(EhsFileOwner owner, Guid id) => owner == EhsFileOwner.TrainingRecord
        // HR and the EHS team change training under the same lock.
        ? TrainingRecords.LockOf(await TrainingRecords.SkillOf(db, id))
        : (owner switch
        {
            EhsFileOwner.Finding => await db.EhsFindings.Where(item => item.Id == id).Select(item => item.ReportId ?? item.InspectionId).FirstOrDefaultAsync() ?? id,
            EhsFileOwner.Action => await db.EhsActions.Where(item => item.Id == id).Select(item => item.ReportId ?? item.InspectionId ?? item.RegulationId ?? item.LicenceId).FirstOrDefaultAsync() ?? id,
            EhsFileOwner.Assessment => await db.EhsAssessments.Where(item => item.Id == id).Select(item => (Guid?)item.RegulationId).FirstOrDefaultAsync() ?? id,
            EhsFileOwner.LicenceTerm => await db.EhsLicenceTerms.Where(item => item.Id == id).Select(item => (Guid?)item.LicenceId).FirstOrDefaultAsync() ?? id,
            _ => id,
        }).ToString();

    private Task<EhsFile> Load(Guid id) => db.EhsFiles.Include(item => item.Report).Include(item => item.Inspection)
        .Include(item => item.Finding).ThenInclude(item => item.Report).Include(item => item.Finding).ThenInclude(item => item.Inspection)
        .Include(item => item.Action).ThenInclude(item => item.Report).Include(item => item.Action).ThenInclude(item => item.Inspection)
        .Include(item => item.Action).ThenInclude(item => item.Regulation).Include(item => item.Action).ThenInclude(item => item.Licence)
        .Include(item => item.Regulation).Include(item => item.Assessment).ThenInclude(item => item.Regulation).Include(item => item.LicenceTerm).ThenInclude(item => item.Licence)
        .Include(item => item.TrainingRecord).ThenInclude(item => item.Skill).Include(item => item.TrainingRecord).ThenInclude(item => item.Employee)
        .AsSplitQuery().FirstOrDefaultAsync(item => item.Id == id);

    private static (EhsFileOwner Owner, Guid Id) OwnerOf(EhsFile row) => row switch
    {
        { ReportId: { } id } => (EhsFileOwner.Report, id),
        { InspectionId: { } id } => (EhsFileOwner.Inspection, id),
        { FindingId: { } id } => (EhsFileOwner.Finding, id),
        { ActionId: { } id } => (EhsFileOwner.Action, id),
        { RegulationId: { } id } => (EhsFileOwner.Regulation, id),
        { AssessmentId: { } id } => (EhsFileOwner.Assessment, id),
        { LicenceTermId: { } id } => (EhsFileOwner.LicenceTerm, id),
        { TrainingRecordId: { } id } => (EhsFileOwner.TrainingRecord, id),
        _ => (EhsFileOwner.Report, Guid.Empty),
    };

    private static async Task<bool> MaySee(EhsFile row, EhsAccess access, string key = PermissionKeys.CanViewEhsFile)
    {
        if (key == PermissionKeys.CanViewTrainingRecords) return row.TrainingRecord is not null && access.Holds(key);
        if (!access.Holds(PermissionKeys.CanViewEhsFile) || row.ShowsInjury && !access.SeesInjuries) return false;
        if (row.Report is not null) return await access.SeesAllOf(row.Report) || row.Report.ReportedById == access.Actor && row.CreatedById == access.Actor;
        if (row.Inspection is not null) return await access.SeesAllOf(row.Inspection) || await access.CarriesOut(row.Inspection);
        if (row.Finding is not null) return await access.SeesAllOfParent(row.Finding.Report, row.Finding.Inspection);
        if (row.Regulation is not null || row.Assessment?.Regulation is not null) return access.Holds(PermissionKeys.CanViewEhsRegulations);
        if (row.LicenceTerm?.Licence is not null) return access.Holds(PermissionKeys.CanViewEhsLicences);
        if (row.TrainingRecord is not null) return EhsCertificates.MaySee(row.TrainingRecord, access);
        return row.Action is not null && await access.Sees(row.Action);
    }

    /// <summary>Why this person may not add or remove files on the record now, or nothing when they may.</summary>
    private async Task<Error> MayWorkOn(EhsFileOwner owner, Guid id, EhsAccess access, string key)
    {
        if (!access.Holds(key)) return EhsWork.Refused(key);
        var locked = Error.Conflict("Ehs.Locked", "This record is no longer open for changes.");
        switch (owner)
        {
            case EhsFileOwner.Report:
            {
                var report = await db.EhsReports.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
                if (report is null) return NoRecord;
                var own = report.ReportedById == access.Actor;
                var all = await access.SeesAllOf(report);
                if (!own && !all) return NoRecord;
                if (own && report.Status == EhsReportStatus.Reported) return null;
                // The files chosen while recording it are sent right after it, by the person who recorded it.
                var recorded = own && access.Holds(EhsReports.RecordKey(report.Kind));
                if (!all || !recorded && !access.Holds(EditKeyOf(report.Kind))) return own ? locked : EhsWork.Refused(EditKeyOf(report.Kind));
                return report.Status is EhsReportStatus.Reported or EhsReportStatus.InProgress ? null : locked;
            }
            case EhsFileOwner.Inspection:
            {
                var inspection = await db.EhsInspections.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
                if (inspection is null) return NoRecord;
                var own = await access.CarriesOut(inspection);
                var edit = EhsInspectionKeys.Of(inspection.Kind).Edit;
                if (!own && !await access.SeesAllOf(inspection)) return NoRecord;
                if (!own && !access.Holds(edit)) return EhsWork.Refused(edit);
                return inspection.Status is EhsInspectionStatus.Assigned or EhsInspectionStatus.InProgress ? null : locked;
            }
            case EhsFileOwner.Finding:
            {
                var finding = await db.EhsFindings.AsNoTracking().Include(item => item.Report).Include(item => item.Inspection).FirstOrDefaultAsync(item => item.Id == id);
                if (finding is null || !await access.SeesAllOfParent(finding.Report, finding.Inspection)) return NoRecord;
                if (!access.Holds(PermissionKeys.CanEditEhsFinding)) return EhsWork.Refused(PermissionKeys.CanEditEhsFinding);
                return finding.Report?.Status == EhsReportStatus.InProgress || finding.Inspection?.Status == EhsInspectionStatus.Submitted ? null : locked;
            }
            case EhsFileOwner.Regulation:
            {
                var regulation = await db.EhsRegulations.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
                if (regulation is null || !access.Holds(PermissionKeys.CanViewEhsRegulations)) return NoRecord;
                if (!access.Holds(PermissionKeys.CanEditEhsRegulation)) return EhsWork.Refused(PermissionKeys.CanEditEhsRegulation);
                return regulation.EndedAt is null ? null : locked;
            }
            case EhsFileOwner.Assessment:
            {
                var regulation = await db.EhsRegulations.AsNoTracking().Include(item => item.Assessments).FirstOrDefaultAsync(item => item.Assessments.Any(check => check.Id == id));
                if (regulation is null || !access.Holds(PermissionKeys.CanViewEhsRegulations)) return NoRecord;
                if (!access.Holds(PermissionKeys.CanAssessEhsRegulation)) return EhsWork.Refused(PermissionKeys.CanAssessEhsRegulation);
                return EhsRegulations.TakesFiles(regulation, regulation.Assessments.Single(item => item.Id == id), access.Actor) ? null : Error.Conflict("Ehs.Locked", "Files are added only to your own check, while it is the newest one.");
            }
            case EhsFileOwner.LicenceTerm:
            {
                var term = await db.EhsLicenceTerms.AsNoTracking().Include(item => item.Licence).FirstOrDefaultAsync(item => item.Id == id);
                if (term is null || !access.Holds(PermissionKeys.CanViewEhsLicences)) return NoRecord;
                if (!access.Holds(PermissionKeys.CanRenewEhsLicence)) return EhsWork.Refused(PermissionKeys.CanRenewEhsLicence);
                return term.WithdrawnAt is null && term.Licence.EndedAt is null ? null : locked;
            }
            case EhsFileOwner.TrainingRecord:
            {
                var record = await db.TrainingRecords.AsNoTracking().Include(item => item.Skill).FirstOrDefaultAsync(item => item.Id == id);
                if (record is null) return NoRecord;
                if (key == PermissionKeys.CanRemoveEhsFile) return Error.Conflict("Ehs.Certificate", "The files of a training record stay with it. If one is wrong, withdraw the record and record it again.");
                if (key != PermissionKeys.CanCreateTrainingRecord)
                {
                    // Whoever recorded it may add the certificate, also without the key to see all of them.
                    var records = access.Holds(PermissionKeys.CanRecordSafetyCertificate);
                    if (!record.Skill.IsSafetyCertificate || !access.Holds(PermissionKeys.CanViewSafetyCertificates) && !(records && record.CreatedById == access.Actor)) return NoRecord;
                    if (!records) return EhsWork.Refused(PermissionKeys.CanRecordSafetyCertificate);
                }
                return record.WithdrawnAt is null ? null : locked;
            }
            default:
            {
                var action = await db.EhsActions.AsNoTracking().Include(item => item.Report).Include(item => item.Inspection).Include(item => item.Regulation).Include(item => item.Licence).FirstOrDefaultAsync(item => item.Id == id);
                if (action is null || !await access.Sees(action)) return NoRecord;
                if (action.Report?.Status is EhsReportStatus.AwaitingClosure or EhsReportStatus.Closed or EhsReportStatus.Cancelled || action.Inspection is not null and not { Status: EhsInspectionStatus.Submitted } || (action.Regulation?.EndedAt ?? action.Licence?.EndedAt) is not null) return locked;
                if (action.ResponsibleId == access.Actor && action.Status is EhsActionStatus.Open or EhsActionStatus.InProgress) return null;
                if (!access.Holds(PermissionKeys.CanEditEhsAction)) return action.ResponsibleId == access.Actor ? locked : EhsWork.Refused(PermissionKeys.CanEditEhsAction);
                return action.Status is EhsActionStatus.Closed or EhsActionStatus.Cancelled ? locked : null;
            }
        }
    }

    private static string EditKeyOf(EhsReportKind kind) => kind == EhsReportKind.Incident ? PermissionKeys.CanEditIncident : PermissionKeys.CanEditObservation;

    private async Task<string> EditKey(EhsFileOwner owner, Guid id) => owner switch
    {
        EhsFileOwner.Report => EditKeyOf(await db.EhsReports.Where(item => item.Id == id).Select(item => item.Kind).FirstAsync()),
        EhsFileOwner.Inspection => EhsInspectionKeys.Of(await db.EhsInspections.Where(item => item.Id == id).Select(item => item.Kind).FirstAsync()).Edit,
        EhsFileOwner.Finding => PermissionKeys.CanEditEhsFinding,
        EhsFileOwner.Regulation => PermissionKeys.CanEditEhsRegulation,
        _ => PermissionKeys.CanEditEhsAction,
    };

    private static string NameOf(string sent, string ending)
    {
        var name = new string(Path.GetFileNameWithoutExtension((sent ?? "").Replace('\\', '/')).Where(letter => !char.IsControl(letter)).ToArray()).Trim();
        return (name.Length == 0 ? "File" : name.Length > 190 ? name[..190] : name) + ending;
    }

    /// <summary>The kind of file by its content. The type a browser sends is not trusted, and files with macros are refused.</summary>
    internal static (string Type, string Ending)? KindOf(byte[] file)
    {
        ReadOnlySpan<byte> start = file;
        if (start.StartsWith("%PDF-"u8)) return ("application/pdf", ".pdf");
        if (start.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])) return ("image/jpeg", ".jpg");
        if (start.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return ("image/png", ".png");
        if (start.Length > 12 && start.StartsWith("RIFF"u8) && start[8..12].SequenceEqual("WEBP"u8)) return ("image/webp", ".webp");
        // The old .doc and .xls formats are not taken: whether one holds macros cannot be seen from outside.
        if (!start.StartsWith("PK\u0003\u0004"u8)) return null;
        try
        {
            using var parts = new ZipArchive(new MemoryStream(file), ZipArchiveMode.Read);
            if (parts.Entries.Any(part => part.FullName.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase))) return null;
            if (parts.GetEntry("[Content_Types].xml") is null) return null;
            if (parts.GetEntry("word/document.xml") is not null) return ("application/vnd.openxmlformats-officedocument.wordprocessingml.document", ".docx");
            return parts.GetEntry("xl/workbook.xml") is not null ? ("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", ".xlsx") : null;
        }
        catch (InvalidDataException) { return null; }
    }
}
