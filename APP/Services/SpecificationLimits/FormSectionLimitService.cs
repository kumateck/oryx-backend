using System.Data;
using System.Text.Json;
using APP.Services.Authorization;
using APP.Utils;
using DOMAIN.Entities.Forms;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

#nullable enable
namespace APP.Services.SpecificationLimits;

/// <summary>
/// The acceptance limits of a template's tests. Every change is kept as a new revision. Changing a limit clears the approval of the
/// specifications that use the template, because the limit is part of what was approved.
/// </summary>
public sealed class FormSectionLimitService(ApplicationDbContext db)
{
    public const string EditKey = PermissionKeys.CanEditTemplateLimits;
    private const int MostLimits = 20;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Field(Guid Id, Guid SectionId, QuestionType Type, List<string> Options);

    public async Task<Result<FormLimitsDto>> Get(Guid formId)
    {
        if (!await db.Forms.AnyAsync(form => form.Id == formId)) return FormErrors.NotFound(formId);
        var latest = await Latest(formId);
        var people = latest.Values.Select(item => item.SavedById).Distinct().ToList();
        var names = await db.Users.AsNoTracking().IgnoreQueryFilters().Where(user => people.Contains(user.Id))
            .Select(user => new { user.Id, Name = (user.FirstName + " " + user.LastName).Trim() }).ToDictionaryAsync(user => user.Id, user => user.Name);
        return new FormLimitsDto
        {
            FormId = formId,
            Specifications = await MaterialSpecifications(formId).CountAsync() + await ProductSpecifications(formId).CountAsync(),
            Sections = latest.Values.Select(item => new FormSectionLimitsDto
            {
                FormSectionId = item.FormSectionId, Revision = item.Number, Reason = item.Reason, SavedAt = item.SavedAt,
                SavedBy = names.GetValueOrDefault(item.SavedById),
                Limits = Read(item).Select(limit => new FormSectionLimitDto { Limit = limit, Text = AcceptanceRuleText.Describe(limit.Rule) }).ToList(),
            }).ToList(),
        };
    }

    public async Task<Result> Save(Guid formId, SaveFormLimitsRequest request, Guid actorId)
    {
        if (!await db.Forms.AnyAsync(form => form.Id == formId)) return FormErrors.NotFound(formId);
        var requested = request.Sections ?? [];
        if (requested.Select(section => section.FormSectionId).Distinct().Count() != requested.Count)
            return Error.Validation("TemplateLimit.Duplicate", "Send each test once.");

        await using var transaction = db.Database.IsRelational() && db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable) : null;
        // Grants are read again immediately before the write.
        if (!(await CurrentPermissionSet.Load(db, actorId)).Contains(EditKey))
            return Error.Forbidden("TemplateLimit.Permission", $"You need {EditKey} to change acceptance limits.");

        var sections = await db.FormSections.AsNoTracking().Where(section => section.FormId == formId)
            .Select(section => new { section.Id, section.Name }).ToDictionaryAsync(section => section.Id, section => FormErrors.PlainName(section.Name));
        var fields = (await db.FormFields.AsNoTracking().Where(field => field.FormSection.FormId == formId)
                .Select(field => new { field.Id, field.FormSectionId, field.Question.Type, Options = field.Question.Options.Where(option => option.DeletedAt == null).Select(option => option.Name).ToList() })
                .ToListAsync())
            .ToDictionary(field => field.Id, field => new Field(field.Id, field.FormSectionId, field.Type, field.Options));
        var latest = await Latest(formId);

        var added = new List<FormSectionLimitRevision>();
        foreach (var section in requested)
        {
            if (!sections.TryGetValue(section.FormSectionId, out var name))
                return Error.Validation("TemplateLimit.Test", "A limit names a test that is not on this template. Reload the template.");
            var current = latest.GetValueOrDefault(section.FormSectionId);
            if ((current?.Number ?? 0) != section.Revision)
                return Error.Conflict("TemplateLimit.Changed", $"Someone else changed the limits of {name}. Reload the template and make your change again.");
            var limits = section.Limits ?? [];
            if (Problem(limits, section.FormSectionId, fields) is { } problem) return Error.Validation("TemplateLimit.Invalid", $"{name}: {problem}");
            var json = JsonSerializer.Serialize(limits, Json);
            if (json == (current?.LimitsJson ?? "[]")) continue;
            added.Add(new FormSectionLimitRevision
            {
                Id = Guid.NewGuid(), FormSectionId = section.FormSectionId, Number = section.Revision + 1, LimitsJson = json,
                SavedById = actorId, SavedAt = DateTime.UtcNow,
            });
        }
        if (added.Count == 0) return Result.Success();

        var materials = await MaterialSpecifications(formId).ToListAsync();
        var products = await ProductSpecifications(formId).ToListAsync();
        var reason = request.Reason?.Trim() ?? "";
        // The first limits of a template nobody uses replace nothing, so there is no change to explain.
        var first = materials.Count + products.Count == 0 && added.All(item => item.Number == 1);
        if (reason.Length < 10 && !(first && reason.Length == 0))
            return Error.Validation("TemplateLimit.Reason", "State the reason for changing the limits in at least 10 characters.");
        foreach (var item in added) item.Reason = reason;
        foreach (var spec in materials) { spec.IsVerified = false; spec.VerifiedAt = null; spec.VerifiedById = null; }
        foreach (var spec in products) { spec.IsVerified = false; spec.VerifiedAt = null; spec.VerifiedById = null; }
        db.FormSectionLimitRevisions.AddRange(added);
        await db.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        return Result.Success();
    }

    /// <summary>Whether a saved limit in force checks this question.</summary>
    public static async Task<bool> Checks(ApplicationDbContext db, Guid formSectionId, Guid formFieldId)
    {
        var latest = await db.FormSectionLimitRevisions.AsNoTracking().Where(item => item.FormSectionId == formSectionId)
            .OrderByDescending(item => item.Number).FirstOrDefaultAsync();
        return latest is not null && Read(latest).Any(limit => limit.FormFieldId == formFieldId);
    }

    private static List<FormSectionLimit> Read(FormSectionLimitRevision revision) => JsonSerializer.Deserialize<List<FormSectionLimit>>(revision.LimitsJson, Json) ?? [];

    private async Task<Dictionary<Guid, FormSectionLimitRevision>> Latest(Guid formId)
    {
        var sections = await db.FormSections.AsNoTracking().Where(section => section.FormId == formId).Select(section => section.Id).ToListAsync();
        var rows = await db.FormSectionLimitRevisions.AsNoTracking().Where(item => sections.Contains(item.FormSectionId)).ToListAsync();
        return rows.GroupBy(item => item.FormSectionId).ToDictionary(group => group.Key, group => group.MaxBy(item => item.Number)!);
    }

    private IQueryable<DOMAIN.Entities.MaterialSpecifications.MaterialSpecification> MaterialSpecifications(Guid formId) =>
        db.MaterialSpecifications.Where(spec => spec.FormId == formId || spec.MicrobialFormId == formId);

    private IQueryable<DOMAIN.Entities.ProductSpecifications.ProductSpecification> ProductSpecifications(Guid formId) =>
        db.ProductSpecifications.Where(spec => spec.FormId == formId || spec.MicrobialFormId == formId);

    private static string? Problem(List<FormSectionLimit> limits, Guid sectionId, Dictionary<Guid, Field> fields)
    {
        if (limits.Count > MostLimits) return $"A test can have at most {MostLimits} limits.";
        foreach (var limit in limits)
        {
            if (limit is null || limit.Rule is null) return "A limit has no rule.";
            if (!fields.TryGetValue(limit.FormFieldId, out var field) || field.SectionId != sectionId) return "Choose the question of this test that the limit checks.";
            if (!Enum.IsDefined(limit.AppliesTo) || limit.Source is { } source && !Enum.IsDefined(source)) return "Choose the source and stage from the list.";
            var valid = AcceptanceRuleValidation.Validate(limit.Rule);
            if (valid.IsFailure) return valid.Errors[0].Description;
            if (!Judges(limit.Rule.Kind, field.Type)) return "This kind of limit cannot check the answer to the chosen question.";
            if (limit.Rule.Kind == AcceptanceRuleKind.ExpectedAnswer && Unlisted(limit.Rule, field) is { } answer)
                return $"\"{answer}\" is not one of the answers of the chosen question.";
        }
        return limits.GroupBy(limit => (limit.FormFieldId, limit.AppliesTo, limit.Rule.Kind)).Any(group => group.Count() > 1)
            ? "Two limits of the same kind check the same question. Keep one." : null;
    }

    /// <summary>Whether the answer to this type of question can be read by the rule.</summary>
    private static bool Judges(AcceptanceRuleKind rule, QuestionType type) => type switch
    {
        QuestionType.ShortAnswer or QuestionType.LongAnswer or QuestionType.Paragraph => true,
        QuestionType.Formula or QuestionType.Table => rule is not (AcceptanceRuleKind.Presence or AcceptanceRuleKind.ExpectedAnswer),
        QuestionType.CfuCalculation => rule is AcceptanceRuleKind.Maximum or AcceptanceRuleKind.MicrobialCount or AcceptanceRuleKind.Descriptive,
        QuestionType.SingleChoice or QuestionType.Dropdown or QuestionType.Checkbox or QuestionType.GrowthObservation =>
            rule is AcceptanceRuleKind.Presence or AcceptanceRuleKind.ExpectedAnswer or AcceptanceRuleKind.Descriptive,
        _ => false,
    };

    // An approved answer nobody can choose would leave every result to a person.
    private static string? Unlisted(AcceptanceRule rule, Field field)
    {
        if (field.Type is not (QuestionType.SingleChoice or QuestionType.Dropdown or QuestionType.Checkbox) || field.Options.Count == 0) return null;
        var options = field.Options.Select(AcceptanceChecker.Plain).ToHashSet();
        return rule.ExpectedAnswers.Concat(rule.FailingAnswers).FirstOrDefault(answer => !options.Contains(AcceptanceChecker.Plain(answer)));
    }
}
