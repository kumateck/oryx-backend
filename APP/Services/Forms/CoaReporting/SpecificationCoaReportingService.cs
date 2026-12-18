using System.Text.Json;
using APP.Services.Authorization;
using APP.Utils;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.ProductSpecifications;
using DOMAIN.Entities.QualityRoutines;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

#nullable enable
namespace APP.Services.Forms.CoaReporting;

/// <summary>
/// Which tests of a product or material specification's templates print on the certificate of analysis.
/// The template sets a default per field ("Report on COA"); the specification may override it per field.
/// Specification rows that share a number are one document: saving replaces the overrides on every row and clears their approval.
/// </summary>
public sealed class SpecificationCoaReportingService(ApplicationDbContext db)
{
    public enum Subject { Product, Material }

    private sealed record Target(Subject Subject, Guid Id, string? Number, Guid? ChemicalFormId, Guid? MicrobialFormId, MaterialKind? Kind)
    {
        public Guid? FormId(AnalysisType type) => type == AnalysisType.Microbial ? MicrobialFormId : ChemicalFormId;
        /// <summary>The edit key for this specification's own kind (raw or packaging for materials).</summary>
        public string? EditKey => Subject == Subject.Product
            ? PermissionKeys.CanEditProductCoaReportedTests
            : QcDocumentPermissions.MaterialKey(QcDocument.MaterialSpecification, QcTask.EditCoaReportedTests, Kind ?? MaterialKind.Raw);
    }

    private sealed record Field(Guid FormFieldId, Guid FormSectionId, string SectionName, string QuestionLabel, QuestionType QuestionType, bool TemplateReportOnCoa,
        List<AssayOutputDto> Outputs, string? OutputsError, int? OutputsRevision = null, CoaPendingFormulaRevisionDto? PendingRevision = null);

    /// <summary>The stored choice as the certificate reads it.</summary>
    internal static CoaOutputChoiceDto Choice(SpecificationCoaOutput row) => new()
    {
        ReportedOutputKeys = string.IsNullOrWhiteSpace(row.ReportedOutputKeysJson) ? null : JsonSerializer.Deserialize<List<string>>(row.ReportedOutputKeysJson),
        ComparedOutputKey = row.ComparedOutputKey, ComparedUnit = row.ComparedUnit,
    };

    /// <summary>
    /// Formula output choices name outputs of the field's current formula. A choice equal to the default (every output, usual comparison)
    /// is not stored, so it follows later formula changes.
    /// </summary>
    private static Result<List<CoaOutputChoiceRequest>> CheckOutputs(List<CoaOutputChoiceRequest> requests, Dictionary<Guid, Field> fields)
    {
        if (requests.Any(item => item is null) || requests.Select(item => item.FormFieldId).Distinct().Count() != requests.Count)
            return Error.Validation("CoaReporting.Outputs", "Choose the outputs of each test at most once.");
        var kept = new List<CoaOutputChoiceRequest>();
        foreach (var request in requests)
        {
            if (!fields.TryGetValue(request.FormFieldId, out var field))
                return Error.Validation("CoaReporting.Field", "A choice names a field that is not on the specification's template.");
            var keys = (request.ReportedOutputKeys ?? []).Select(key => key?.Trim() ?? "").ToList();
            var compared = string.IsNullOrWhiteSpace(request.ComparedOutputKey) ? null : request.ComparedOutputKey.Trim();
            if (!Enum.IsDefined(request.ComparedUnit))
                return Error.Validation("CoaReporting.Unit", "Choose a supported unit conversion.");
            if (keys.Count == 0 && compared is null && request.ComparedUnit == CoaUnitConversion.AsRecorded) continue;
            if (field.Outputs.Count == 0)
                return Error.Validation("CoaReporting.Outputs", field.OutputsError ?? $"{field.QuestionLabel} has no formula outputs to choose from.");
            var known = field.Outputs.Select(output => output.Key).ToHashSet(StringComparer.Ordinal);
            if (keys.Distinct(StringComparer.Ordinal).Count() != keys.Count || keys.Any(key => !known.Contains(key)))
                return Error.Validation("CoaReporting.Outputs", $"Choose outputs of {field.QuestionLabel}'s current formula, each once.");
            if (compared is not null && !known.Contains(compared))
                return Error.Validation("CoaReporting.Compared", $"The compared output is not an output of {field.QuestionLabel}'s current formula.");
            if (compared is not null && keys.Count > 0 && !keys.Contains(compared))
                return Error.Validation("CoaReporting.Compared", $"The output compared with the specification must print on the certificate ({field.QuestionLabel}).");
            if (compared is null && request.ComparedUnit != CoaUnitConversion.AsRecorded)
                return Error.Validation("CoaReporting.Unit", $"Choose the output compared with the specification before converting its unit ({field.QuestionLabel}).");
            // Printing every output is stored as no list, so later formula outputs are printed too.
            var everyOutput = keys.Count == known.Count;
            kept.Add(new CoaOutputChoiceRequest
            {
                FormFieldId = request.FormFieldId, ReportedOutputKeys = everyOutput ? null : keys,
                ComparedOutputKey = compared, ComparedUnit = request.ComparedUnit,
            });
        }
        return kept.Where(item => item.ReportedOutputKeys is not null || item.ComparedOutputKey is not null).ToList();
    }

    public Task<Result<SpecificationCoaReportingDto>> Get(Guid specificationId, AnalysisType analysisType) =>
        Get(Subject.Product, specificationId, analysisType);

    public async Task<Result<SpecificationCoaReportingDto>> Get(Subject subject, Guid specificationId, AnalysisType analysisType)
    {
        var target = await Load(subject, specificationId);
        if (target is null) return NotFound(subject);
        return await Read(target, analysisType);
    }

    public Task<Result<SpecificationCoaReportingDto>> Save(Guid specificationId, AnalysisType analysisType, SaveCoaReportingRequest request, Guid actorId) =>
        Save(Subject.Product, specificationId, analysisType, request, actorId);

    public async Task<Result<SpecificationCoaReportingDto>> Save(Subject subject, Guid specificationId, AnalysisType analysisType, SaveCoaReportingRequest request, Guid actorId)
    {
        var reason = request.Reason?.Trim() ?? "";
        if (reason.Length < 10) return Error.Validation("CoaReporting.Reason", "State the reason for changing the reported tests in at least 10 characters.");
        var target = await Load(subject, specificationId);
        if (target is null) return NotFound(subject);
        if (target.FormId(analysisType) is not { } formId)
            return Error.Validation("CoaReporting.NoTemplate", analysisType == AnalysisType.Microbial
                ? "Choose a microbial template on the specification before choosing its reported tests."
                : "Choose a chemical template on the specification before choosing its reported tests.");
        var overrides = request.Overrides ?? [];
        if (overrides.Any(item => item is null) || overrides.Select(item => item.FormFieldId).Distinct().Count() != overrides.Count)
            return Error.Validation("CoaReporting.Duplicate", "Choose each test at most once.");
        var fields = await Fields(formId, analysisType);
        var byId = fields.ToDictionary(field => field.FormFieldId);
        if (overrides.Any(item => !byId.ContainsKey(item.FormFieldId)))
            return Error.Validation("CoaReporting.Field", "A choice names a field that is not on the specification's template.");
        // Only differences from the template are stored, so later template changes still reach fields the specification left alone.
        var stored = overrides.Where(item => byId[item.FormFieldId].TemplateReportOnCoa != item.ReportOnCoa).ToList();
        var outputs = CheckOutputs(request.Outputs ?? [], byId);
        if (outputs.IsFailure) return outputs.Errors;
        var templateFieldIds = fields.Select(field => field.FormFieldId).ToList();
        if (target.EditKey is not { } key) return Denied(subject, null);

        await using var transaction = db.Database.IsRelational() && db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable) : null;
        // Grants are read again immediately before the write.
        if (!(await CurrentPermissionSet.Load(db, actorId)).Contains(key)) return Denied(subject, key);

        var rows = subject == Subject.Product ? await ProductRows(target, analysisType, formId) : await MaterialRows(target, analysisType, formId);
        if (rows is null)
            return Error.Conflict("CoaReporting.Template", "Specification rows sharing this number name different templates. Save the specification first.");
        // Deleting only marks a row deleted, and the unique index on (specification, field) still counts it. So each pair keeps one
        // row for good: it is updated in place (and restored if it was deleted), and a new row is added only where the pair has none.
        var now = DateTime.UtcNow;
        var reportings = await db.SpecificationCoaReportings.IgnoreQueryFilters()
            .Where(item => (subject == Subject.Product ? item.ProductSpecificationId.HasValue && rows.Contains(item.ProductSpecificationId.Value)
                    : item.MaterialSpecificationId.HasValue && rows.Contains(item.MaterialSpecificationId.Value))
                && templateFieldIds.Contains(item.FormFieldId)).ToListAsync();
        var outputRows = await db.SpecificationCoaOutputs.IgnoreQueryFilters()
            .Where(item => (subject == Subject.Product ? item.ProductSpecificationId.HasValue && rows.Contains(item.ProductSpecificationId.Value)
                    : item.MaterialSpecificationId.HasValue && rows.Contains(item.MaterialSpecificationId.Value))
                && templateFieldIds.Contains(item.FormFieldId)).ToListAsync();
        var wantedReporting = stored.ToDictionary(item => item.FormFieldId);
        var wantedOutputs = outputs.Value.ToDictionary(item => item.FormFieldId);
        foreach (var row in rows)
            foreach (var fieldId in templateFieldIds)
            {
                var reporting = reportings.SingleOrDefault(item => Owner(item.ProductSpecificationId, item.MaterialSpecificationId) == row && item.FormFieldId == fieldId);
                if (wantedReporting.TryGetValue(fieldId, out var choice))
                {
                    if (reporting is null)
                        db.SpecificationCoaReportings.Add(reporting = new SpecificationCoaReporting
                        {
                            ProductSpecificationId = subject == Subject.Product ? row : null,
                            MaterialSpecificationId = subject == Subject.Material ? row : null,
                            FormFieldId = fieldId, CreatedById = actorId,
                        });
                    reporting.ReportOnCoa = choice.ReportOnCoa;
                    reporting.Reason = reason; reporting.SavedById = actorId; reporting.SavedAt = now;
                    Restore(reporting);
                }
                else if (reporting is { DeletedAt: null }) db.SpecificationCoaReportings.Remove(reporting);

                var output = outputRows.SingleOrDefault(item => Owner(item.ProductSpecificationId, item.MaterialSpecificationId) == row && item.FormFieldId == fieldId);
                if (wantedOutputs.TryGetValue(fieldId, out var wanted))
                {
                    if (output is null)
                        db.SpecificationCoaOutputs.Add(output = new SpecificationCoaOutput
                        {
                            ProductSpecificationId = subject == Subject.Product ? row : null,
                            MaterialSpecificationId = subject == Subject.Material ? row : null,
                            FormFieldId = fieldId, CreatedById = actorId,
                        });
                    output.ReportedOutputKeysJson = wanted.ReportedOutputKeys is { Count: > 0 } keys ? JsonSerializer.Serialize(keys) : null;
                    output.ComparedOutputKey = wanted.ComparedOutputKey; output.ComparedUnit = wanted.ComparedUnit;
                    output.Reason = reason; output.SavedById = actorId; output.SavedAt = now;
                    Restore(output);
                }
                else if (output is { DeletedAt: null }) db.SpecificationCoaOutputs.Remove(output);
            }
        if (!(await CurrentPermissionSet.Load(db, actorId)).Contains(key)) return Denied(subject, key);
        await db.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        db.ChangeTracker.Clear();
        var result = await Read(target, analysisType);
        // Record the reason even when the new choice matches the template and nothing is stored.
        if (stored.Count == 0 && outputs.Value.Count == 0) { result.Reason = reason; result.SavedAt = now; }
        return result;
    }

    private static Guid? Owner(Guid? product, Guid? material) => product ?? material;

    /// <summary>Brings a deleted choice back into use; a live one is unchanged.</summary>
    private static void Restore(DOMAIN.Entities.Base.BaseEntity entity)
    {
        entity.DeletedAt = null;
        entity.LastDeletedById = null;
    }

    /// <summary>The product specification rows saved together, with their approval cleared; null when they name different templates.</summary>
    private async Task<List<Guid>?> ProductRows(Target target, AnalysisType analysisType, Guid formId)
    {
        var specs = await db.ProductSpecifications.Where(spec => spec.Id == target.Id
            || (target.Number != null && spec.SpecificationNumber == target.Number)).ToListAsync();
        if (specs.Any(spec => (analysisType == AnalysisType.Microbial ? spec.MicrobialFormId : spec.FormId) != formId)) return null;
        foreach (var spec in specs) { spec.IsVerified = false; spec.VerifiedAt = null; spec.VerifiedById = null; }
        return specs.Select(spec => spec.Id).ToList();
    }

    /// <summary>The material specification rows saved together, with their approval cleared; null when they name different templates.</summary>
    private async Task<List<Guid>?> MaterialRows(Target target, AnalysisType analysisType, Guid formId)
    {
        var specs = await db.MaterialSpecifications.Where(spec => spec.Id == target.Id
            || (target.Number != null && spec.SpecificationNumber == target.Number)).ToListAsync();
        if (specs.Any(spec => (analysisType == AnalysisType.Microbial ? spec.MicrobialFormId : spec.FormId) != formId)) return null;
        foreach (var spec in specs) { spec.IsVerified = false; spec.VerifiedAt = null; spec.VerifiedById = null; }
        return specs.Select(spec => spec.Id).ToList();
    }

    private async Task<Target?> Load(Subject subject, Guid id) => subject == Subject.Product
        ? await db.ProductSpecifications.AsNoTracking().Where(spec => spec.Id == id)
            .Select(spec => new Target(Subject.Product, spec.Id, spec.SpecificationNumber, spec.FormId, spec.MicrobialFormId, null)).SingleOrDefaultAsync()
        : await db.MaterialSpecifications.AsNoTracking().Where(spec => spec.Id == id)
            .Select(spec => new Target(Subject.Material, spec.Id, spec.SpecificationNumber, spec.FormId, spec.MicrobialFormId, (MaterialKind?)spec.Material.Kind))
            .SingleOrDefaultAsync();

    private async Task<SpecificationCoaReportingDto> Read(Target target, AnalysisType analysisType)
    {
        var formId = target.FormId(analysisType);
        var fields = formId.HasValue ? await Fields(formId.Value, analysisType) : [];
        var fieldIds = fields.Select(field => field.FormFieldId).ToList();
        var overrides = await db.SpecificationCoaReportings.AsNoTracking()
            .Where(item => (target.Subject == Subject.Product ? item.ProductSpecificationId == target.Id : item.MaterialSpecificationId == target.Id)
                && fieldIds.Contains(item.FormFieldId)).ToListAsync();
        var byField = overrides.ToDictionary(item => item.FormFieldId, item => item.ReportOnCoa);
        var outputChoices = await db.SpecificationCoaOutputs.AsNoTracking()
            .Where(item => (target.Subject == Subject.Product ? item.ProductSpecificationId == target.Id : item.MaterialSpecificationId == target.Id)
                && fieldIds.Contains(item.FormFieldId)).ToListAsync();
        var choiceByField = outputChoices.ToDictionary(item => item.FormFieldId, Choice);
        var saves = overrides.Select(item => (item.SavedAt, item.Reason)).Concat(outputChoices.Select(item => (item.SavedAt, item.Reason)))
            .OrderByDescending(item => item.SavedAt).ToList();
        var latest = saves.Count > 0 ? saves[0] : ((DateTime SavedAt, string Reason)?)null;
        return new SpecificationCoaReportingDto
        {
            SpecificationId = target.Id,
            AnalysisType = analysisType,
            FormId = formId,
            Fields = fields.Select(field => new CoaReportingFieldDto
            {
                FormFieldId = field.FormFieldId, FormSectionId = field.FormSectionId, SectionName = field.SectionName,
                QuestionLabel = field.QuestionLabel, QuestionType = field.QuestionType, TemplateReportOnCoa = field.TemplateReportOnCoa,
                Override = byField.TryGetValue(field.FormFieldId, out var value) ? value : null,
                ReportOnCoa = byField.TryGetValue(field.FormFieldId, out var chosen) ? chosen : field.TemplateReportOnCoa,
                Outputs = field.Outputs.Select(output => new CoaOutputOptionDto { Key = output.Key, Label = output.Label, Unit = output.Unit }).ToList(),
                OutputsError = field.OutputsError,
                OutputChoice = choiceByField.GetValueOrDefault(field.FormFieldId),
                OutputsRevision = field.OutputsRevision,
                PendingRevision = field.PendingRevision,
            }).ToList(),
            Reason = latest?.Reason,
            SavedAt = latest?.SavedAt,
        };
    }

    private async Task<List<Field>> Fields(Guid formId, AnalysisType analysisType)
    {
        var rows = await db.FormFields.AsNoTracking().Include(field => field.Question).ThenInclude(question => question.Options)
            .Include(field => field.FormSection)
            .Where(field => field.FormSection.FormId == formId && field.DeletedAt == null && field.FormSection.DeletedAt == null
                && (field.FormSection.AnalysisType == null || field.FormSection.AnalysisType == analysisType))
            .OrderBy(field => field.FormSection.Order).ThenBy(field => field.Rank)
            .ToListAsync();
        var result = new List<Field>();
        foreach (var row in rows)
        {
            List<AssayOutputDto> outputs = [];
            string? error = null;
            int? revision = null;
            CoaPendingFormulaRevisionDto? pending = null;
            if (row.Question.Type == QuestionType.Formula)
            {
                try { var source = await AssayFormulaSource.Load(db, row); outputs = source.Outputs; revision = source.Revision; }
                catch (Exception failure) when (failure is ArgumentException or JsonException or InvalidOperationException or FormatException or KeyNotFoundException)
                { error = failure.Message; }
                pending = await PendingRevision(row.QuestionId, revision);
            }
            result.Add(new Field(row.Id, row.FormSectionId, FormErrors.PlainName(row.FormSection.Name), row.Question.Label, row.Question.Type, row.ReportOnCoa,
                outputs, error, revision, pending));
        }
        return result;
    }

    /// <summary>A draft or in-review revision of the question's formula newer than the one whose outputs are listed.</summary>
    private async Task<CoaPendingFormulaRevisionDto?> PendingRevision(Guid questionId, int? listed) =>
        await db.QuestionFormulaDefinitions.AsNoTracking().Where(link => link.QuestionId == questionId)
            .SelectMany(link => db.FormulaRevisions.Where(item => item.FormulaDefinitionId == link.FormulaDefinitionId
                && (item.Status == DOMAIN.Entities.Formulas.FormulaRevisionStatus.Draft || item.Status == DOMAIN.Entities.Formulas.FormulaRevisionStatus.InReview)
                && (listed == null || item.Revision > listed)))
            .OrderByDescending(item => item.Revision)
            .Select(item => new CoaPendingFormulaRevisionDto { Revision = item.Revision, Status = item.Status })
            .FirstOrDefaultAsync();

    private static Error Denied(Subject subject, string? key) => Error.Forbidden("CoaReporting.Permission", key is null
        ? "This specification's material kind has no certificate reporting permission."
        : $"You need {key} to change the tests reported on the certificate.");

    private static Error NotFound(Subject subject) => Error.NotFound("CoaReporting.Specification",
        subject == Subject.Product ? "Product specification not found." : "Material specification not found.");
}
