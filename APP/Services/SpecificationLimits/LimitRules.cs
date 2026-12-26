using System.Text.Json;
using DOMAIN.Entities.Forms;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

#nullable enable
namespace APP.Services.SpecificationLimits;

internal sealed record LimitQuestion(Guid Id, Guid SectionId, string Label, QuestionType Type, List<string> Options);

/// <summary>What the limits of a template and of a single specification have in common: how they are stored, printed and checked.</summary>
internal static class LimitRules
{
    private const int MostLimits = 20;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static List<FormSectionLimit> Read(string json) => JsonSerializer.Deserialize<List<FormSectionLimit>>(json, Json) ?? [];
    internal static string Write(List<FormSectionLimit> limits) => JsonSerializer.Serialize(limits, Json);

    internal static List<FormSectionLimitDto> Print(IEnumerable<FormSectionLimit> limits) =>
        limits.Select(limit => new FormSectionLimitDto { Limit = limit, Text = AcceptanceRuleText.Describe(limit.Rule) }).ToList();

    /// <summary>The questions of the templates' tests, in template order.</summary>
    internal static async Task<Dictionary<Guid, LimitQuestion>> Questions(ApplicationDbContext db, IReadOnlyCollection<Guid> formIds) =>
        (await db.FormFields.AsNoTracking().Where(field => formIds.Contains(field.FormSection.FormId)).OrderBy(field => field.Rank)
            .Select(field => new { field.Id, field.FormSectionId, field.Question.Label, field.Question.Type, Options = field.Question.Options.Where(option => option.DeletedAt == null).Select(option => option.Name).ToList() })
            .ToListAsync())
        .ToDictionary(field => field.Id, field => new LimitQuestion(field.Id, field.FormSectionId, field.Label, field.Type, field.Options));

    internal static string? Problem(List<FormSectionLimit> limits, Guid sectionId, IReadOnlyDictionary<Guid, LimitQuestion> questions)
    {
        if (limits.Count > MostLimits) return $"A test can have at most {MostLimits} limits.";
        foreach (var limit in limits)
        {
            if (limit is null || limit.Rule is null) return "A limit has no rule.";
            if (!questions.TryGetValue(limit.FormFieldId, out var field) || field.SectionId != sectionId) return "Choose the question of this test that the limit checks.";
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
    private static string? Unlisted(AcceptanceRule rule, LimitQuestion field)
    {
        if (field.Type is not (QuestionType.SingleChoice or QuestionType.Dropdown or QuestionType.Checkbox) || field.Options.Count == 0) return null;
        var options = field.Options.Select(AcceptanceChecker.Plain).ToHashSet();
        return rule.ExpectedAnswers.Concat(rule.FailingAnswers).FirstOrDefault(answer => !options.Contains(AcceptanceChecker.Plain(answer)));
    }
}
