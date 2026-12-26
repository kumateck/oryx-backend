using System.Text.Json;
using APP.Services.Forms;
using APP.Services.Forms.CoaReporting;
using APP.Services.Forms.Microbial;
using APP.Services.Formulas;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Forms;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

#nullable enable
namespace APP.Services.SpecificationLimits;

/// <summary>
/// Judges a certificate's tests against typed limits: the specification's own, else the template's. A test with neither keeps the
/// certificate's usual check. Assay reporting and the specification's microbial limits keep deciding the questions they cover.
/// </summary>
internal static class CertificateAcceptance
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static CertificateAcceptanceDto? Recorded(Response response) =>
        string.IsNullOrWhiteSpace(response.AcceptanceSnapshotJson) ? null : JsonSerializer.Deserialize<CertificateAcceptanceDto>(response.AcceptanceSnapshotJson, Json);

    /// <summary>The certificate's limit texts that come from its specification, by question. They print instead of the template's wording.</summary>
    internal static Dictionary<Guid, string> SpecificationTexts(Response response) =>
        (Recorded(response)?.Tests ?? []).Where(test => test.Origin == LimitOrigin.Specification).SelectMany(test => test.Limits.Where(limit => limit.Printed))
            .GroupBy(limit => limit.FormFieldId).ToDictionary(group => group.Key, group => string.Join("; ", group.Select(limit => limit.Text)));

    /// <summary>How the tests are judged now. Null when no test has a typed limit.</summary>
    internal static async Task<CertificateAcceptanceDto?> Judge(ApplicationDbContext db, Response response, IFormulaCalculationClient? client)
    {
        // Certificates are for material batches and product test stages; routine monitoring has its own acceptance rules.
        if (response.RoutineTrackId.HasValue || !response.MaterialBatchId.HasValue && !response.BatchManufacturingRecordId.HasValue) return null;
        var (product, material) = await CoaReportingRuntime.Specification(db, response);
        var template = await FormSectionLimitService.Latest(db, [response.FormId]);
        var own = product is { } productId ? await SpecificationLimitService.Latest(db, SpecificationLimitService.Subject.Product, productId)
            : material is { } materialId ? await SpecificationLimitService.Latest(db, SpecificationLimitService.Subject.Material, materialId) : [];
        if (template.Count == 0 && own.Count == 0) return null;

        var stage = response.BatchManufacturingRecordId.HasValue ? await db.AnalyticalTestRequests.AsNoTracking()
            .Where(item => item.BatchManufacturingRecordId == response.BatchManufacturingRecordId && item.ProductionActivityStepId == response.ProductionActivityStepId)
            .OrderByDescending(item => item.CreatedAt).Select(item => (TestStage?)item.Stage).FirstOrDefaultAsync() : null;
        var microbial = (await SpecificationMicrobialLimitService.ForResponse(db, response)).Select(limit => limit.FormFieldId).ToHashSet();
        var microbialVerdicts = await MicrobialLimitRuntime.Verdicts(db, response);
        var sections = await db.FormSections.AsNoTracking().Where(section => section.FormId == response.FormId).OrderBy(section => section.Order).Select(section => section.Id).ToListAsync();
        var chosen = new List<(Guid SectionId, LimitOrigin Origin, int Revision, List<FormSectionLimit> Limits)>();
        foreach (var section in sections)
        {
            var mine = own.TryGetValue(section, out var set) ? Applying(LimitRules.Read(set.LimitsJson), stage) : [];
            var (origin, revision, limits) = mine.Count > 0 ? (LimitOrigin.Specification, set!.Number, mine)
                : template.TryGetValue(section, out var shared) ? (LimitOrigin.Template, shared.Number, Applying(LimitRules.Read(shared.LimitsJson), stage)) : (LimitOrigin.Template, 0, []);
            limits = limits.Where(limit => !microbial.Contains(limit.FormFieldId)).ToList();
            if (limits.Count > 0) chosen.Add((section, origin, revision, limits));
        }
        if (chosen.Count == 0) return null;

        var fieldIds = chosen.SelectMany(test => test.Limits).Select(limit => limit.FormFieldId).Distinct().ToList();
        var fields = await db.FormFields.AsNoTracking().Include(field => field.Question).ThenInclude(question => question.Options)
            .Where(field => fieldIds.Contains(field.Id) && field.FormSection.FormId == response.FormId).ToDictionaryAsync(field => field.Id);
        var answers = (await db.FormResponses.AsNoTracking().Where(answer => answer.ResponseId == response.Id && fieldIds.Contains(answer.FormFieldId)).ToListAsync())
            .GroupBy(answer => answer.FormFieldId).ToDictionary(group => group.Key, group => group.OrderByDescending(answer => answer.CreatedAt).ThenByDescending(answer => answer.Id).First());
        var projected = await Project(db, fields, answers, client);
        var choices = await CoaReportingRuntime.OutputChoices(db, response);

        var tests = new List<CertificateTestDecisionDto>();
        foreach (var test in chosen)
        {
            var decisions = new List<CertificateLimitDecisionDto>();
            foreach (var limit in test.Limits)
            {
                // A limit whose question left the template checks nothing here, so the test goes to a person instead of passing without it.
                if (!fields.TryGetValue(limit.FormFieldId, out var field))
                {
                    decisions.Add(new() { FormFieldId = limit.FormFieldId, Text = AcceptanceRuleText.Describe(limit.Rule), Verdict = AcceptanceVerdict.NeedsReview, Reason = "The question this limit checks is no longer on the template." });
                    continue;
                }
                var dto = projected.GetValueOrDefault(limit.FormFieldId);
                if (dto is not null && Assayed(dto)) continue;
                var readings = await CertificateReadings.Read(db, limit.Rule.Kind, field, answers.GetValueOrDefault(limit.FormFieldId), dto, choices.GetValueOrDefault(limit.FormFieldId), client);
                var decision = readings.Problem is { } problem && !limit.Rule.InformationOnly
                    ? new AcceptanceDecision(AcceptanceVerdict.NeedsReview, AcceptanceRuleText.Describe(limit.Rule), problem)
                    : AcceptanceChecker.Evaluate(limit.Rule, new RecordedResult(readings.Values));
                decisions.Add(new()
                {
                    FormFieldId = limit.FormFieldId, Text = decision.LimitText, Verdict = decision.Verdict, Reason = decision.Reason, Note = decision.Note,
                    Printed = limit.Rule.Kind != AcceptanceRuleKind.Descriptive,
                    Results = readings.Values.Select(value => value ?? "").ToList(),
                });
            }
            if (decisions.Count == 0) continue;
            // The test must also meet the microbial limit the specification sets on another of its questions.
            if (microbialVerdicts.IsSuccess && microbialVerdicts.Value.TryGetValue(test.SectionId, out var met) && !met)
                decisions.Add(new() { Text = "Microbial limit", Verdict = AcceptanceVerdict.DoesNotComply, Reason = "The result does not meet the specification's microbial limit." });
            var verdict = AcceptanceChecker.Combine(decisions.Select(item => new AcceptanceDecision(item.Verdict, item.Text, item.Reason)).ToList());
            tests.Add(new()
            {
                FormSectionId = test.SectionId, Origin = test.Origin, Revision = test.Revision, Verdict = verdict, Limits = decisions,
                Complies = verdict switch { AcceptanceVerdict.Complies => true, AcceptanceVerdict.DoesNotComply => false, _ => null },
            });
        }
        if (tests.Count == 0) return null;
        var specification = product is not null
            ? await db.ProductSpecifications.AsNoTracking().Where(spec => spec.Id == product).Select(spec => new { spec.Id, spec.RevisionNumber, spec.IsVerified }).SingleAsync()
            : material is not null
                ? await db.MaterialSpecifications.AsNoTracking().Where(spec => spec.Id == material).Select(spec => new { spec.Id, spec.RevisionNumber, spec.IsVerified }).SingleAsync() : null;
        return new CertificateAcceptanceDto
        {
            SpecificationId = specification?.Id, SpecificationRevision = specification?.RevisionNumber, SpecificationUnapproved = specification is { IsVerified: false }, Tests = tests,
        };
    }

    /// <summary>
    /// Judges the certificate being submitted, writes each decision on its answers and keeps the limits that were used.
    /// Call it after assay reporting and microbial limits are applied; the caller saves. <paramref name="decisions"/> are the
    /// person's choices, used only for tests the limits leave to a person.
    /// </summary>
    internal static async Task<Result> Apply(ApplicationDbContext db, Response response, Guid actorId, IReadOnlyDictionary<Guid, bool> decisions, IFormulaCalculationClient? client)
    {
        var judged = await Judge(db, response, client);
        if (judged is null) { response.AcceptanceSnapshotJson = null; return Result.Success(); }
        if (judged.SpecificationUnapproved)
            return Error.Conflict("Acceptance.SpecificationUnapproved", "Approve this item's specification before submitting its certificate. Its acceptance limits changed or were never approved.");
        var sectionIds = judged.Tests.Select(test => test.FormSectionId).ToList();
        var answers = await db.FormResponses.Include(answer => answer.FormField)
            .Where(answer => answer.ResponseId == response.Id && sectionIds.Contains(answer.FormField.FormSectionId)).ToListAsync();
        var hidden = await CoaReportingRuntime.HiddenFields(db, response);
        var assays = response.AssayReportingSnapshotJson is null ? []
            : JsonSerializer.Deserialize<DOMAIN.Entities.ProductSpecifications.AssayReportingSnapshot>(response.AssayReportingSnapshotJson)!.Fields;
        foreach (var test in judged.Tests)
        {
            var saved = answers.Where(answer => answer.FormField.FormSectionId == test.FormSectionId).ToList();
            if (test.Complies is null)
            {
                if (decisions.TryGetValue(test.FormSectionId, out var decided)) { test.Complies = decided; test.DecidedById = actorId; }
                // A test left off the certificate needs no decision to issue it.
                else if (test.Limits.Any(limit => !hidden.Contains(limit.FormFieldId)))
                {
                    var name = FormErrors.PlainName(await db.FormSections.Where(section => section.Id == test.FormSectionId).Select(section => section.Name).SingleAsync());
                    return Error.Conflict("Acceptance.Undecided", $"Choose whether {name} complies. {test.Limits.First(limit => limit.Verdict == test.Verdict).Reason}");
                }
                else continue;
            }
            foreach (var answer in saved)
                answer.Complies = assays.SingleOrDefault(field => field.FormFieldId == answer.FormFieldId) is { } assay
                    ? ProductAssayReportingRuntime.EffectiveCompliance(assay, test.Complies.Value) : test.Complies;
        }
        judged.RecordedAt = DateTime.UtcNow;
        response.AcceptanceSnapshotJson = JsonSerializer.Serialize(judged, Json);
        return Result.Success();
    }

    /// <summary>
    /// The limits this certificate must meet. In-process stages use their in-process limits when the test has any; otherwise the
    /// release limits apply. Shelf-life limits are for stability testing and never judge a release certificate.
    /// </summary>
    internal static List<FormSectionLimit> Applying(List<FormSectionLimit> limits, TestStage? stage)
    {
        var inProcess = stage is TestStage.Intermediate or TestStage.Bulk ? limits.Where(limit => limit.AppliesTo == LimitStage.InProcess).ToList() : [];
        return inProcess.Count > 0 ? inProcess : limits.Where(limit => limit.AppliesTo == LimitStage.Release).ToList();
    }

    /// <summary>Assay reporting already converted and judged every result this question prints.</summary>
    private static bool Assayed(FormResponseDto answer)
    {
        if (answer.CoaReportedResults.Count == 0) return false;
        var averages = answer.CoaReportedResults.Where(result => result.Key.Equals("average", StringComparison.OrdinalIgnoreCase)
            || result.Label.StartsWith("Average", StringComparison.OrdinalIgnoreCase)).ToList();
        return (averages.Count > 0 ? averages : answer.CoaReportedResults).All(result => result.Converted);
    }

    /// <summary>The calculated results of the formula answers, as every reader of the worksheet receives them.</summary>
    private static async Task<Dictionary<Guid, FormResponseDto>> Project(ApplicationDbContext db, Dictionary<Guid, FormField> fields, Dictionary<Guid, FormResponse> answers, IFormulaCalculationClient? client)
    {
        var formulas = answers.Values.Where(answer => fields.TryGetValue(answer.FormFieldId, out var field) && field.Question.Type == QuestionType.Formula && !string.IsNullOrWhiteSpace(answer.Value)).ToList();
        if (formulas.Count == 0) return [];
        var projected = formulas.ToDictionary(answer => answer.FormFieldId, answer =>
        {
            var question = fields[answer.FormFieldId].Question;
            return new FormResponseDto
            {
                Id = answer.Id, ResponseId = answer.ResponseId, Value = answer.Value,
                FormField = new FormFieldDto { Id = answer.FormFieldId, Question = new QuestionDto { Id = question.Id, Label = question.Label, Type = question.Type,
                    Options = question.Options.Take(1).Select(option => new QuestionOptionDto { Name = option.Name }).ToList() } },
            };
        });
        await FormulaResultProjectionService.AttachAsync(db, formulas, projected.Values, calculationClient: client);
        return projected;
    }
}
