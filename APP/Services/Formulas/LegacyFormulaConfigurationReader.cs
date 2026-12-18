using System.Text.Json.Nodes;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Formulas;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

#nullable enable
namespace APP.Services.Formulas;

public static class LegacyFormulaConfigurationReader
{
    public static async Task<List<LegacyFormulaConfigurationPin>> Latest(ApplicationDbContext db, IEnumerable<Guid> responseIds)
    {
        var ids = responseIds.Distinct().ToList();
        var rows = await db.LegacyFormulaConfigurationPins.AsNoTracking().Where(p => ids.Contains(p.ResponseId)).ToListAsync();
        return rows.GroupBy(p => (p.ResponseId, p.FormFieldId)).Select(g => g.MaxBy(p => p.Sequence)!).ToList();
    }

    internal static void Apply(FormDto form, IEnumerable<LegacyFormulaConfigurationPin> pins,
        IReadOnlyDictionary<Guid, ProductTestFormulaSelection> initial)
    {
        var byField = pins.ToDictionary(p => p.FormFieldId);
        foreach (var field in form.Sections.SelectMany(s => s.Fields))
        {
            if (field.Question?.Type != QuestionType.Formula) continue;
            if (byField.TryGetValue(field.Id, out var pin)) SetDefinition(field, pin.Definition, pin.DefinitionHash);
            else if (initial.TryGetValue(field.Id, out var selection)) SetDefinition(field, selection.Definition, selection.Hash);
            else field.FormulaConfigurationHash = LegacyFormulaRepairDefinition.Hash(field.Question.Options.FirstOrDefault()?.Name ?? "");
        }
    }

    private static void SetDefinition(FormFieldDto field, string definition, string hash)
    {
        field.Question = new QuestionDto { Id = field.Question.Id, Label = field.Question.Label, Type = field.Question.Type,
            Validation = field.Question.Validation, Description = field.Question.Description, Reference = field.Question.Reference,
            IsMultiSelect = field.Question.IsMultiSelect, Options = [new QuestionOptionDto { Name = definition }] };
        field.FormulaConfigurationHash = hash;
    }

    public static async Task Attach(ApplicationDbContext db, IReadOnlyCollection<FormResponse> sources, IReadOnlyCollection<FormResponseDto> destinations)
    {
        if (sources.Count == 0) return;
        var responseIds = sources.Select(answer => answer.ResponseId).Distinct().ToList();
        var pins = await Latest(db, responseIds);
        var initial = await ProductTestFormulaSelection.ForResponses(db, responseIds);
        var byField = pins.ToDictionary(p => (p.ResponseId, p.FormFieldId));
        var sourceById = sources.ToDictionary(a => a.Id);
        var pinIds = pins.Where(pin => pin.RequiresRecalculation).Select(p => p.Id).ToList();
        var evaluations = await db.LegacyFormulaRepairEvaluations.AsNoTracking().Where(e => pinIds.Contains(e.PinId)).ToListAsync();
        var evaluationIds = evaluations.Select(e => e.Id).ToList();
        var finalized = (await db.LegacyFormulaRepairFinalizations.AsNoTracking().Where(f => evaluationIds.Contains(f.EvaluationId))
            .Select(f => f.EvaluationId).ToListAsync()).ToHashSet();
        var bases = await Bases(db, pins.Where(pin => pin.RequiresRecalculation).ToList());
        foreach (var dto in destinations)
        {
            if (!sourceById.TryGetValue(dto.Id, out var answer)) continue;
            if (!byField.TryGetValue((answer.ResponseId, answer.FormFieldId), out var pin))
            {
                if (initial.GetValueOrDefault(answer.ResponseId)?.GetValueOrDefault(answer.FormFieldId) is { } selection)
                    SetDefinition(dto.FormField, selection.Definition, selection.Hash);
                continue;
            }
            SetDefinition(dto.FormField, pin.Definition, pin.DefinitionHash);
            var inputHash = SafeInputHash(answer.Value);
            // A submitted result keeps the formula it was made final with; any other must use the current approved formula.
            var execution = evaluations.Where(e => e.PinId == pin.Id && e.InputHash == inputHash && finalized.Contains(e.Id)).MaxBy(e => e.EvaluatedAt)
                ?? (bases.TryGetValue(pin.Id, out var basis) ? CurrentEvaluation(evaluations, pin, inputHash, basis) : null);
            dto.FormulaRepairPending = pin.RequiresRecalculation && execution is null;
            dto.FormulaRepairEvaluated = pin.RequiresRecalculation && execution is not null;
            if (pin.RequiresRecalculation) dto.FormulaResultFinalized = execution is not null && finalized.Contains(execution.Id);
            if (pin.RequiresRecalculation)
            {
                dto.FormulaDisplayResultsJson = execution?.ResultsJson;
                // Original answer bytes remain in storage and audit. Readers never reuse old calculated results.
                var value = JsonNode.Parse(answer.Value) as JsonObject;
                if (value is not null)
                {
                    foreach (var key in new[] { "results", "result", "averageResult", "stats" }) value.Remove(key);
                    if (LegacyFormulaRepairDefinition.Number(LegacyFormulaRepairDefinition.Payload(pin.Definition), "type", 0) == 3)
                        value["settings"] = pin.Definition;
                    dto.Value = value.ToJsonString();
                }
            }
        }
    }

    /// <summary>The formula a pin is calculated with now: the newest approved revision matching its definition, else the pin itself.</summary>
    internal sealed record FormulaBasis(string Hash, DateTime? ApprovedAt);

    internal static async Task<Dictionary<Guid, FormulaBasis>> Bases(ApplicationDbContext db, IReadOnlyCollection<LegacyFormulaConfigurationPin> pins)
    {
        var fieldIds = pins.Select(pin => pin.FormFieldId).Distinct().ToList();
        var questions = await db.FormFields.IgnoreQueryFilters().AsNoTracking().Where(field => fieldIds.Contains(field.Id))
            .Select(field => new { field.Id, field.QuestionId }).ToDictionaryAsync(field => field.Id, field => field.QuestionId);
        var questionIds = questions.Values.Distinct().ToList();
        var approved = await db.QuestionFormulaDefinitions.AsNoTracking().Where(link => questionIds.Contains(link.QuestionId))
            .SelectMany(link => db.FormulaRevisions.Where(revision => revision.FormulaDefinitionId == link.FormulaDefinitionId
                    && revision.ApprovedAt != null && revision.DefinitionJson != null && revision.DefinitionHash != null)
                .Select(revision => new { link.QuestionId, revision.AuthoringPayloadJson, revision.Revision, revision.DefinitionHash, revision.ApprovedAt }))
            .ToListAsync();
        return pins.ToDictionary(pin => pin.Id, pin =>
        {
            var revision = questions.TryGetValue(pin.FormFieldId, out var questionId)
                ? approved.Where(item => item.QuestionId == questionId && item.AuthoringPayloadJson == pin.Definition).MaxBy(item => item.Revision) : null;
            return revision is null ? new FormulaBasis(pin.DefinitionHash, null) : new FormulaBasis(revision.DefinitionHash, revision.ApprovedAt);
        });
    }

    /// <summary>
    /// Whether a result was calculated with the pin's current formula. Results recorded before the basis was kept were always
    /// calculated with the newest approved revision of their time, so one made after the current revision's approval used it.
    /// </summary>
    internal static bool Current(LegacyFormulaRepairEvaluation evaluation, FormulaBasis basis) => evaluation.BasisHash is null
        ? basis.ApprovedAt is null || evaluation.EvaluatedAt >= basis.ApprovedAt
        : evaluation.BasisHash == basis.Hash;

    /// <summary>The newest result for these readings that was calculated with the pin's current formula.</summary>
    internal static LegacyFormulaRepairEvaluation? CurrentEvaluation(IEnumerable<LegacyFormulaRepairEvaluation> evaluations,
        LegacyFormulaConfigurationPin pin, string? inputHash, FormulaBasis basis) =>
        evaluations.Where(item => item.PinId == pin.Id && item.InputHash == inputHash && Current(item, basis)).MaxBy(item => item.EvaluatedAt);

    public static string? SafeInputHash(string? value)
    {
        try { return value is null ? null : LegacyFormulaRepairDefinition.InputHash(value); }
        catch (Exception error) when (error is System.Text.Json.JsonException or ArgumentException) { return null; }
    }

    internal static async Task<List<LegacyFormulaConfigurationPin>> RecalculationPins(
        ApplicationDbContext db, Response response, Guid? fieldId = null)
    {
        // Archived placements retain their repair history but no longer participate in this worksheet.
        var pins = (await Latest(db, [response.Id]))
            .Where(pin => pin.RequiresRecalculation && (fieldId == null || pin.FormFieldId == fieldId)).ToList();
        if (pins.Count == 0) return pins;
        var ids = pins.Select(pin => pin.FormFieldId).ToList();
        var liveIds = (await db.FormFields.AsNoTracking()
            .Where(field => ids.Contains(field.Id) && field.FormSection.FormId == response.FormId)
            .Select(field => field.Id).ToListAsync()).ToHashSet();
        return pins.Where(pin => liveIds.Contains(pin.FormFieldId)).ToList();
    }

    /// <summary>
    /// Records, for the submission of <paramref name="response"/>, that each repaired field's result for its saved readings
    /// is final. Call after <see cref="Pending"/> has confirmed every repaired field is recalculated; the caller saves.
    /// </summary>
    public static async Task Finalize(ApplicationDbContext db, Response response, Guid actorId)
    {
        var pins = await RecalculationPins(db, response);
        if (pins.Count == 0) return;
        var ids = pins.Select(p => p.Id).ToList();
        var evaluations = await db.LegacyFormulaRepairEvaluations.AsNoTracking().Where(e => ids.Contains(e.PinId)).ToListAsync();
        var answers = await db.FormResponses.AsNoTracking().Where(a => a.ResponseId == response.Id).ToListAsync();
        var bases = await Bases(db, pins);
        var used = pins.Select(pin => CurrentEvaluation(evaluations, pin, SafeInputHash(answers
            .Where(a => a.FormFieldId == pin.FormFieldId).OrderByDescending(a => a.CreatedAt).FirstOrDefault()?.Value), bases[pin.Id]))
            .OfType<LegacyFormulaRepairEvaluation>().Select(e => e.Id).ToList();
        var already = await db.LegacyFormulaRepairFinalizations.Where(f => used.Contains(f.EvaluationId)).Select(f => f.EvaluationId).ToListAsync();
        var now = DateTime.UtcNow;
        db.LegacyFormulaRepairFinalizations.AddRange(used.Except(already).Select(id => new LegacyFormulaRepairFinalization
            { Id = Guid.NewGuid(), EvaluationId = id, ResponseId = response.Id, ActorId = actorId, FinalizedAt = now }));
    }

    public static async Task<bool> Pending(ApplicationDbContext db, Response response)
    {
        var pins = await RecalculationPins(db, response);
        if (pins.Count == 0) return false;
        var ids = pins.Select(p => p.Id).ToList();
        var evaluations = await db.LegacyFormulaRepairEvaluations.AsNoTracking().Where(e => ids.Contains(e.PinId)).ToListAsync();
        var answers = await db.FormResponses.AsNoTracking().Where(a => a.ResponseId == response.Id).ToListAsync();
        var bases = await Bases(db, pins);
        // A result calculated with a formula revision approved since then must be calculated again.
        return pins.Any(pin => CurrentEvaluation(evaluations, pin, SafeInputHash(answers
            .Where(a => a.FormFieldId == pin.FormFieldId).OrderByDescending(a => a.CreatedAt).FirstOrDefault()?.Value), bases[pin.Id]) is null);
    }

    /// <summary>
    /// Transaction-scoped lock per formula question. Draft saves take it shared so their configuration check and write
    /// cannot interleave with a repair, which takes it exclusively. Both take it before any table lock.
    /// </summary>
    public static Task LockQuestion(ApplicationDbContext db, Guid questionId, bool shared)
    {
        var key = "formula-question:" + questionId;
        return shared
            ? db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock_shared(hashtext({key}))")
            : db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({key}))");
    }
}
