using System.Data;
using APP.Services.Authorization;
using APP.Services.Forms.Microbial;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Materials;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

#nullable enable
namespace APP.Services.SpecificationLimits;

/// <summary>
/// The acceptance limits a product or material specification sets for itself, test by test, instead of its template's.
/// Specification rows that share a number are one document: a change is saved on every row and clears their approval.
/// </summary>
public sealed class SpecificationLimitService(ApplicationDbContext db)
{
    public enum Subject { Product, Material }

    private sealed record Row(Guid Id, string? Number, Guid FormId, Guid? MicrobialFormId, MaterialKind? Kind)
    {
        public List<Guid> Forms => MicrobialFormId is { } microbial && microbial != FormId ? [FormId, microbial] : [FormId];
    }

    public async Task<Result<SpecificationLimitsDto>> Get(Subject subject, Guid id)
    {
        if (await Load(subject, id) is not { } target) return NotFound(subject);
        var sections = await db.FormSections.AsNoTracking().Where(section => target.Forms.Contains(section.FormId)).OrderBy(section => section.Order)
            .Select(section => new { section.Id, section.Name, section.FormId }).ToListAsync();
        var questions = (await LimitRules.Questions(db, target.Forms)).Values.ToLookup(question => question.SectionId);
        var template = await FormSectionLimitService.Latest(db, target.Forms);
        var own = await Latest(db, subject, id);
        var microbial = await MicrobialTexts(subject, id);
        var people = own.Values.Select(item => item.SavedById).Distinct().ToList();
        var names = await db.Users.AsNoTracking().IgnoreQueryFilters().Where(user => people.Contains(user.Id))
            .Select(user => new { user.Id, Name = (user.FirstName + " " + user.LastName).Trim() }).ToDictionaryAsync(user => user.Id, user => user.Name);
        return new SpecificationLimitsDto
        {
            SpecificationId = id,
            Tests = sections.OrderBy(section => target.Forms.IndexOf(section.FormId)).Select(section =>
            {
                var saved = own.GetValueOrDefault(section.Id);
                return new SpecificationLimitTestDto
                {
                    FormSectionId = section.Id, Name = FormErrors.PlainName(section.Name), Microbial = section.FormId != target.FormId,
                    Questions = questions[section.Id].Select(question => new LimitQuestionDto
                    {
                        FormFieldId = question.Id, Label = question.Label, Type = question.Type, Options = question.Options,
                        MicrobialLimit = microbial.GetValueOrDefault(question.Id),
                    }).ToList(),
                    TemplateLimits = LimitRules.Print(template.TryGetValue(section.Id, out var shared) ? LimitRules.Read(shared.LimitsJson) : []),
                    Limits = LimitRules.Print(saved is null ? [] : LimitRules.Read(saved.LimitsJson)),
                    Revision = saved?.Number ?? 0, Reason = saved?.Reason, SavedAt = saved?.SavedAt,
                    SavedBy = saved is null ? null : names.GetValueOrDefault(saved.SavedById),
                };
            }).ToList(),
        };
    }

    public async Task<Result<SpecificationLimitsDto>> Save(Subject subject, Guid id, SaveSpecificationLimitsRequest request, Guid actorId)
    {
        var reason = request.Reason?.Trim() ?? "";
        if (reason.Length < 10) return Error.Validation("SpecificationLimit.Reason", "State the reason for changing the limits in at least 10 characters.");
        var requested = request.Sections ?? [];
        if (requested.Any(section => section is null) || requested.Select(section => section.FormSectionId).Distinct().Count() != requested.Count)
            return Error.Validation("SpecificationLimit.Duplicate", "Send each test once.");

        await using (var transaction = db.Database.IsRelational() && db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable) : null)
        {
            if (await Load(subject, id) is not { } target) return NotFound(subject);
            var key = subject == Subject.Product
                ? QcDocumentPermissions.ProductKey(QcDocument.ProductSpecification, QcTask.EditAcceptanceLimits)
                : QcDocumentPermissions.MaterialKey(QcDocument.MaterialSpecification, QcTask.EditAcceptanceLimits, target.Kind ?? MaterialKind.Raw);
            // Grants are read again immediately before the write.
            if (key is null || !(await CurrentPermissionSet.Load(db, actorId)).Contains(key))
                return Error.Forbidden("SpecificationLimit.Permission", $"You need {key} to change this specification's limits.");

            var sections = await db.FormSections.AsNoTracking().Where(section => target.Forms.Contains(section.FormId))
                .Select(section => new { section.Id, section.Name, section.FormId }).ToDictionaryAsync(section => section.Id);
            var questions = await LimitRules.Questions(db, target.Forms);
            var microbial = await MicrobialTexts(subject, id);
            var latest = await Latest(db, subject, id);
            var changed = new List<(Guid SectionId, Guid FormId, int Number, string Json)>();
            foreach (var section in requested)
            {
                if (!sections.TryGetValue(section.FormSectionId, out var test))
                    return Error.Validation("SpecificationLimit.Test", "A limit names a test that is not on this specification's templates. Reload the specification.");
                var name = FormErrors.PlainName(test.Name);
                var current = latest.GetValueOrDefault(test.Id);
                if ((current?.Number ?? 0) != section.Revision)
                    return Error.Conflict("SpecificationLimit.Changed", $"Someone else changed the limits of {name}. Reload the specification and make your change again.");
                var limits = section.Limits ?? [];
                if (LimitRules.Problem(limits, test.Id, questions) is { } problem) return Error.Validation("SpecificationLimit.Invalid", $"{name}: {problem}");
                if (limits.Any(limit => microbial.ContainsKey(limit.FormFieldId)))
                    return Error.Validation("SpecificationLimit.Microbial", $"{name} already has a microbial limit on this question. Change it under Microbial limits.");
                var json = LimitRules.Write(limits);
                if (json != (current?.LimitsJson ?? "[]")) changed.Add((test.Id, test.FormId, section.Revision + 1, json));
            }
            if (changed.Count > 0)
            {
                var now = DateTime.UtcNow;
                foreach (var row in await Document(subject, target))
                {
                    foreach (var change in changed.Where(change => row.Forms.Contains(change.FormId)))
                        db.SpecificationLimitRevisions.Add(new SpecificationLimitRevision
                        {
                            Id = Guid.NewGuid(), FormSectionId = change.SectionId, Number = change.Number, LimitsJson = change.Json,
                            MaterialSpecificationId = subject == Subject.Material ? row.Id : null, ProductSpecificationId = subject == Subject.Product ? row.Id : null,
                            Reason = reason, SavedById = actorId, SavedAt = now,
                        });
                    if (subject == Subject.Material)
                    {
                        var spec = await db.MaterialSpecifications.SingleAsync(item => item.Id == row.Id);
                        spec.IsVerified = false; spec.VerifiedAt = null; spec.VerifiedById = null;
                    }
                    else
                    {
                        var spec = await db.ProductSpecifications.SingleAsync(item => item.Id == row.Id);
                        spec.IsVerified = false; spec.VerifiedAt = null; spec.VerifiedById = null;
                    }
                }
                await db.SaveChangesAsync();
            }
            if (transaction is not null) await transaction.CommitAsync();
        }
        return await Get(subject, id);
    }

    /// <summary>
    /// The specification's own limits in force, by test. An item added to the document after the limits were set has no revisions
    /// of its own and uses those of the rows that share its number.
    /// </summary>
    internal static async Task<Dictionary<Guid, SpecificationLimitRevision>> Latest(ApplicationDbContext db, Subject subject, Guid id)
    {
        List<SpecificationLimitRevision> rows;
        if (subject == Subject.Material)
        {
            var number = await db.MaterialSpecifications.AsNoTracking().Where(spec => spec.Id == id).Select(spec => spec.SpecificationNumber).SingleOrDefaultAsync();
            rows = await db.SpecificationLimitRevisions.AsNoTracking().Where(item => item.MaterialSpecificationId == id
                || (!string.IsNullOrEmpty(number) && db.MaterialSpecifications.Any(spec => spec.Id == item.MaterialSpecificationId && spec.SpecificationNumber == number))).ToListAsync();
        }
        else
        {
            var number = await db.ProductSpecifications.AsNoTracking().Where(spec => spec.Id == id).Select(spec => spec.SpecificationNumber).SingleOrDefaultAsync();
            rows = await db.SpecificationLimitRevisions.AsNoTracking().Where(item => item.ProductSpecificationId == id
                || (!string.IsNullOrEmpty(number) && db.ProductSpecifications.Any(spec => spec.Id == item.ProductSpecificationId && spec.SpecificationNumber == number))).ToListAsync();
        }
        return rows.GroupBy(item => item.FormSectionId).ToDictionary(group => group.Key,
            group => group.OrderByDescending(item => item.Number).ThenByDescending(item => (item.MaterialSpecificationId ?? item.ProductSpecificationId) == id).First());
    }

    /// <summary>The specification's own limits as they print, for the stage it is written for. A limit a person judges keeps the template's wording.</summary>
    internal static async Task<List<OwnLimitTextDto>> Texts(ApplicationDbContext db, Subject subject, Guid id, TestStage? stage = null) =>
        (await Latest(db, subject, id)).Values.Select(item => new OwnLimitTextDto
        {
            FormSectionId = item.FormSectionId,
            Text = string.Join("; ", CertificateAcceptance.Applying(LimitRules.Read(item.LimitsJson), stage)
                .Where(limit => limit.Rule.Kind != AcceptanceRuleKind.Descriptive).Select(limit => AcceptanceRuleText.Describe(limit.Rule))),
        }).Where(item => item.Text.Length > 0).ToList();

    private async Task<List<Row>> Document(Subject subject, Row target) => string.IsNullOrEmpty(target.Number) ? [target] : subject == Subject.Product
        ? await db.ProductSpecifications.AsNoTracking().Where(spec => spec.SpecificationNumber == target.Number)
            .Select(spec => new Row(spec.Id, spec.SpecificationNumber, spec.FormId, spec.MicrobialFormId, null)).ToListAsync()
        : await db.MaterialSpecifications.AsNoTracking().Where(spec => spec.SpecificationNumber == target.Number)
            .Select(spec => new Row(spec.Id, spec.SpecificationNumber, spec.FormId, spec.MicrobialFormId, spec.Material.Kind)).ToListAsync();

    private async Task<Row?> Load(Subject subject, Guid id) => subject == Subject.Product
        ? await db.ProductSpecifications.AsNoTracking().Where(spec => spec.Id == id)
            .Select(spec => new Row(spec.Id, spec.SpecificationNumber, spec.FormId, spec.MicrobialFormId, null)).SingleOrDefaultAsync()
        : await db.MaterialSpecifications.AsNoTracking().Where(spec => spec.Id == id)
            .Select(spec => new Row(spec.Id, spec.SpecificationNumber, spec.FormId, spec.MicrobialFormId, spec.Material.Kind)).SingleOrDefaultAsync();

    private async Task<Dictionary<Guid, string>> MicrobialTexts(Subject subject, Guid id) =>
        (await db.SpecificationMicrobialLimits.AsNoTracking().Where(limit => subject == Subject.Material ? limit.MaterialSpecificationId == id : limit.ProductSpecificationId == id)
            .ToListAsync()).GroupBy(limit => limit.FormFieldId).ToDictionary(group => group.Key, group => string.Join("; ", group.Select(MicrobialLimits.Text)));

    private static Error NotFound(Subject subject) => Error.NotFound("SpecificationLimit.Specification",
        subject == Subject.Product ? "Product specification not found." : "Material specification not found.");
}
