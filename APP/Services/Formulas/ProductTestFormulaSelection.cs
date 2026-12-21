using System.Text.Json;
using APP.Repository;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Formulas;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

#nullable enable
namespace APP.Services.Formulas;

/// <summary>The formula configuration selected once for each placement when a product test starts.</summary>
internal sealed record ProductTestFormulaSelection(Guid? RevisionId, string Definition)
{
    internal string Hash => LegacyFormulaRepairDefinition.Hash(Definition);

    internal static Dictionary<Guid, ProductTestFormulaSelection> Read(string? json) =>
        json is null ? [] : JsonSerializer.Deserialize<Dictionary<Guid, ProductTestFormulaSelection>>(json)!;

    internal static async Task<Result<string>> Capture(
        ApplicationDbContext db, AnalyticalTestRequest test, DateTime startedAt)
    {
        var productId = await db.ProductionScheduleProducts
            .Where(batch => batch.Id == test.ProductionScheduleProductId)
            .Select(batch => batch.ProductId).SingleOrDefaultAsync();
        var forms = await QualityAnalysisReadiness.ProductFormsAsync(
            db, productId, test.Stage, test.ChemicalArdId, test.MicrobialArdId, test.MicrobialRequired);
        if (forms.IsFailure) return forms.Errors;

        // A governed worksheet uses its approved placement and bindings. A test with saved readings
        // already has a worksheet in use, which must keep its formula even if it was saved before Start.
        var fields = await db.FormFields.AsNoTracking()
            .Where(field => forms.Value.Contains(field.FormSection.FormId) && field.Question.Type == QuestionType.Formula
                && !db.FormRevisions.Any(revision => revision.FormId == field.FormSection.FormId && revision.Status == FormRevisionStatus.Approved)
                && !db.FormFieldFormulaConfigurations.Any(configuration =>
                    configuration.FormFieldRevision.FormRevision.FormId == field.FormSection.FormId)
                && !db.FormResponses.Any(answer => answer.Response.FormId == field.FormSection.FormId
                    && answer.Response.BatchManufacturingRecordId == test.BatchManufacturingRecordId
                    && answer.Response.ProductionActivityStepId == test.ProductionActivityStepId
                    && answer.Response.DeletedAt == null))
            .Select(field => new { field.Id, field.QuestionId, field.Question.Label,
                InUse = field.Question.Options.OrderByDescending(option => option.CreatedAt).Select(option => new { option.Name, option.CreatedAt }).FirstOrDefault() })
            .ToListAsync();
        var questionIds = fields.Select(field => field.QuestionId).Distinct().ToList();
        var revisions = await db.QuestionFormulaDefinitions.AsNoTracking()
            .Where(link => questionIds.Contains(link.QuestionId))
            .SelectMany(link => link.FormulaDefinition.Revisions, (link, revision) => new
            {
                link.QuestionId, revision.Id, revision.Revision, revision.Status,
                revision.EffectiveAt, revision.RetiredAt, revision.ReviewedAt, revision.CreatedAt, revision.AuthoringPayloadJson
            })
            .ToListAsync();
        var byQuestion = revisions.ToLookup(revision => revision.QuestionId);
        var selections = new Dictionary<Guid, ProductTestFormulaSelection>();
        var unapproved = new List<string>();
        foreach (var field in fields)
        {
            var approved = byQuestion[field.QuestionId].Where(revision =>
                    revision.EffectiveAt <= startedAt && (revision.Status == FormulaRevisionStatus.Approved
                        || revision.Status == FormulaRevisionStatus.Retired && revision.RetiredAt > startedAt))
                .MaxBy(revision => revision.Revision);
            // A formula already used before its first draft was saved stays in use until a revision replaces it: saving an edit
            // must neither change nor stop testing. A question that began as a draft has never had a formula anyone approved.
            if (approved is null && byQuestion.Contains(field.QuestionId)
                && !UsedBeforeDrafts(field.InUse?.Name, field.InUse?.CreatedAt, byQuestion[field.QuestionId].Select(revision => (revision.CreatedAt, revision.EffectiveAt))))
            {
                var latest = byQuestion[field.QuestionId].MaxBy(revision => revision.Revision)!;
                unapproved.Add(Unapproved(field.Label, latest.Revision, latest.Status, latest.ReviewedAt.HasValue));
                continue;
            }
            var definition = string.IsNullOrWhiteSpace(approved?.AuthoringPayloadJson)
                ? field.InUse?.Name : approved.AuthoringPayloadJson;
            if (string.IsNullOrWhiteSpace(definition))
                return Error.Conflict("ATR.FormulaConfiguration", $"The formula for \"{field.Label}\" has no worksheet configuration.");
            selections.Add(field.Id, new(approved?.Id, definition));
        }
        if (unapproved.Count > 0)
            return Error.Conflict("ATR.FormulaApproval",
                $"This test cannot start until its formulas are approved. {string.Join(" ", unapproved.Distinct())} Repairing a test does not approve a formula.");
        return Result.Success(JsonSerializer.Serialize(selections));
    }

    /// <summary>
    /// Whether the question's own formula predates its revisions and none of them ever took effect. A question created with its first
    /// draft saves both in one request, so its formula is that draft.
    /// </summary>
    private static bool UsedBeforeDrafts(string? formula, DateTime? savedAt, IEnumerable<(DateTime CreatedAt, DateTime? EffectiveAt)> revisions)
    {
        var all = revisions.ToList();
        return !string.IsNullOrWhiteSpace(formula) && savedAt.HasValue && all.All(revision => revision.EffectiveAt is null)
            && savedAt.Value < all.Min(revision => revision.CreatedAt) - TimeSpan.FromMinutes(5);
    }

    /// <summary>Where a formula with no approved revision is waiting, and what moves it on.</summary>
    private static string Unapproved(string label, int revision, FormulaRevisionStatus status, bool reviewed) => (status, reviewed) switch
    {
        (FormulaRevisionStatus.InReview, false) => $"\"{label}\" revision {revision} is waiting in Formula Reviews.",
        (FormulaRevisionStatus.InReview, true) => $"\"{label}\" revision {revision} has been reviewed and is waiting in Formula Approvals.",
        (FormulaRevisionStatus.Draft, _) => $"\"{label}\" revision {revision} is a draft nobody has submitted: open the question, validate it and choose Submit for review.",
        _ => $"\"{label}\" has no approved revision in force: save and approve a new one.",
    };

    internal static async Task<Dictionary<Guid, Dictionary<Guid, ProductTestFormulaSelection>>> ForResponses(
        ApplicationDbContext db, IEnumerable<Guid> responseIds)
    {
        var ids = responseIds.Distinct().ToList();
        if (ids.Count == 0) return [];
        var rows = await db.Responses.IgnoreQueryFilters().AsNoTracking()
            .Where(response => ids.Contains(response.Id) && response.BatchManufacturingRecordId != null
                && response.ProductionActivityStepId != null && response.FormRevisionId == null
                && response.MaterialBatchId == null && response.RoutineTrackId == null)
            .Select(response => new { response.Id, Json = db.AnalyticalTestRequests
                .Where(test => test.BatchManufacturingRecordId == response.BatchManufacturingRecordId
                    && test.ProductionActivityStepId == response.ProductionActivityStepId)
                .OrderByDescending(test => test.CreatedAt).ThenByDescending(test => test.Id)
                .Select(test => test.FormulaSelectionsJson).FirstOrDefault() })
            .ToListAsync();
        return rows.Where(row => row.Json is not null).ToDictionary(row => row.Id, row => Read(row.Json));
    }

    internal static async Task<Dictionary<Guid, ProductTestFormulaSelection>> ForWorksheet(ApplicationDbContext db,
        Guid? bmrId, Guid? stepId)
    {
        if (!bmrId.HasValue || !stepId.HasValue) return [];
        var json = await db.AnalyticalTestRequests.AsNoTracking()
            .Where(test => test.BatchManufacturingRecordId == bmrId && test.ProductionActivityStepId == stepId)
            .OrderByDescending(test => test.CreatedAt).ThenByDescending(test => test.Id)
            .Select(test => test.FormulaSelectionsJson).FirstOrDefaultAsync();
        return Read(json);
    }
}
