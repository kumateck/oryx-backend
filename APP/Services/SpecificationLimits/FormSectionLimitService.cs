using System.Data;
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
                Limits = LimitRules.Print(LimitRules.Read(item.LimitsJson)),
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
        var fields = await LimitRules.Questions(db, [formId]);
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
            if (LimitRules.Problem(limits, section.FormSectionId, fields) is { } problem) return Error.Validation("TemplateLimit.Invalid", $"{name}: {problem}");
            var json = LimitRules.Write(limits);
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

    /// <summary>Whether a limit in force, the template's or a specification's own, checks this question.</summary>
    public static async Task<bool> Checks(ApplicationDbContext db, Guid formSectionId, Guid formFieldId)
    {
        var latest = await db.FormSectionLimitRevisions.AsNoTracking().Where(item => item.FormSectionId == formSectionId)
            .OrderByDescending(item => item.Number).FirstOrDefaultAsync();
        var own = await db.SpecificationLimitRevisions.AsNoTracking().Where(item => item.FormSectionId == formSectionId).ToListAsync();
        return own.GroupBy(item => (item.MaterialSpecificationId, item.ProductSpecificationId)).Select(group => group.MaxBy(item => item.Number)!.LimitsJson)
            .Append(latest?.LimitsJson ?? "[]").Any(json => LimitRules.Read(json).Any(limit => limit.FormFieldId == formFieldId));
    }

    private Task<Dictionary<Guid, FormSectionLimitRevision>> Latest(Guid formId) => Latest(db, [formId]);

    /// <summary>The limits in force of the templates' tests, by test.</summary>
    internal static async Task<Dictionary<Guid, FormSectionLimitRevision>> Latest(ApplicationDbContext db, IReadOnlyCollection<Guid> formIds)
    {
        var sections = await db.FormSections.AsNoTracking().Where(section => formIds.Contains(section.FormId)).Select(section => section.Id).ToListAsync();
        var rows = await db.FormSectionLimitRevisions.AsNoTracking().Where(item => sections.Contains(item.FormSectionId)).ToListAsync();
        return rows.GroupBy(item => item.FormSectionId).ToDictionary(group => group.Key, group => group.MaxBy(item => item.Number)!);
    }

    private IQueryable<DOMAIN.Entities.MaterialSpecifications.MaterialSpecification> MaterialSpecifications(Guid formId) =>
        db.MaterialSpecifications.Where(spec => spec.FormId == formId || spec.MicrobialFormId == formId);

    private IQueryable<DOMAIN.Entities.ProductSpecifications.ProductSpecification> ProductSpecifications(Guid formId) =>
        db.ProductSpecifications.Where(spec => spec.FormId == formId || spec.MicrobialFormId == formId);
}
