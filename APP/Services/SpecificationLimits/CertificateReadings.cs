using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using APP.Services.Forms;
using APP.Services.Forms.Microbial;
using APP.Services.Formulas;
using DOMAIN.Entities.Forms;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

#nullable enable
namespace APP.Services.SpecificationLimits;

/// <summary>The results of one answer that a limit compares, or why they cannot be compared.</summary>
internal sealed record AnswerReadings(IReadOnlyList<string?> Values, string? Problem = null);

/// <summary>Reads worksheet answers as the results a limit compares. Calculated results come from the server's own calculation, never from the browser.</summary>
internal static class CertificateReadings
{
    private sealed record Output(string Key, string Label, string Value, string? Unit)
    {
        public bool IsAverage => Average.IsMatch(Key.Trim()) || Average.IsMatch(Label.Trim());
        public string Text => string.IsNullOrWhiteSpace(Unit) ? Value : $"{Value} {Unit}";
    }

    private static readonly Regex Average = new("^average(?: content)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    // These judge the single units or samples; the others judge the reported result.
    private static bool PerUnit(AcceptanceRuleKind kind) => kind is AcceptanceRuleKind.EachUnit or AcceptanceRuleKind.DeviationFromAverage or AcceptanceRuleKind.Total;

    internal static async Task<AnswerReadings> Read(ApplicationDbContext db, AcceptanceRuleKind rule, FormField field, FormResponse? answer, FormResponseDto? projected,
        CoaOutputChoiceDto? choice, IFormulaCalculationClient? client)
    {
        if (answer is null || string.IsNullOrWhiteSpace(answer.Value)) return new([]);
        switch (field.Question.Type)
        {
            case QuestionType.Table:
                return new([], "A table holds more than one kind of value, so a person decides.");
            case QuestionType.CfuCalculation:
                return MicrobialValues.ReadCfu(answer.Value) is { } count
                    ? new([count.TooNumerousToCount ? "TNTC" : Join(Number(count.Result!.Value), count.Unit)]) : new([]);
            case QuestionType.SingleChoice or QuestionType.Dropdown or QuestionType.Checkbox:
                return new(Choices(answer.Value, field.Question.Type == QuestionType.Checkbox));
            case QuestionType.Formula:
                var (outputs, problem) = await Outputs(db, field, answer, projected, client);
                return problem is not null ? new([], problem) : Chosen(rule, outputs, choice);
            default:
                return new([Plain(answer.Value)]);
        }
    }

    private static AnswerReadings Chosen(AcceptanceRuleKind rule, List<Output> outputs, CoaOutputChoiceDto? choice)
    {
        var units = outputs.Where(output => !output.IsAverage).ToList();
        if (PerUnit(rule)) return new(units.Select(output => output.Text).ToList());
        if (!string.IsNullOrWhiteSpace(choice?.ComparedOutputKey))
        {
            if (outputs.SingleOrDefault(output => output.Key == choice.ComparedOutputKey) is not { } compared)
                return new([], "The result chosen for the certificate is not in this worksheet.");
            if (choice.ComparedUnit == CoaUnitConversion.AsRecorded) return new([compared.Text]);
            if (!decimal.TryParse(compared.Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var value))
                return new([], $"\"{compared.Text}\" cannot be converted to the certificate's unit.");
            return new([choice.ComparedUnit == CoaUnitConversion.GramsToMilligrams ? Join(Number(value * 1000m), "mg") : Join(Number(value / 1000m), "g")]);
        }
        var averages = outputs.Where(output => output.IsAverage).ToList();
        // Without an average the certificate lists every sample, so every sample must meet the limit.
        return new((averages.Count > 0 ? averages : units).Select(output => output.Text).ToList());
    }

    private static async Task<(List<Output> Outputs, string? Problem)> Outputs(ApplicationDbContext db, FormField field, FormResponse answer, FormResponseDto? projected, IFormulaCalculationClient? client)
    {
        if (projected is { FormulaGoverned: true } or { FormulaRepairPending: true } or { FormulaRepairEvaluated: true })
        {
            if (projected.FormulaRepairPending || string.IsNullOrWhiteSpace(projected.FormulaDisplayResultsJson)) return ([], "Recalculate this result with its current formula.");
            using var stored = JsonDocument.Parse(projected.FormulaDisplayResultsJson);
            return (stored.RootElement.EnumerateArray().Select(item => new Output(Text(item, "key") ?? "", Text(item, "label") ?? "", Text(item, "value") ?? "", Text(item, "unit"))).ToList(), null);
        }
        try
        {
            var source = await AssayFormulaSource.Load(db, field, projected?.FormField?.Question?.Options.FirstOrDefault()?.Name);
            var calculated = await source.Evaluate(db, client, answer.Value);
            if (calculated.IsFailure) return ([], calculated.Errors[0].Description);
            return (calculated.Value.Select(pair =>
            {
                var output = source.Outputs.Single(item => item.Key == pair.Key);
                return new Output(pair.Key, output.Label ?? "", Number(pair.Value), string.IsNullOrWhiteSpace(output.Unit) && source.Percentage ? "%" : output.Unit);
            }).ToList(), null);
        }
        catch (Exception error) when (error is ArgumentException or JsonException or InvalidOperationException or FormatException or KeyNotFoundException)
        { return ([], "This formula's result could not be calculated: " + error.Message); }
    }

    /// <summary>A choice is stored as its text, or as a JSON option or list of options.</summary>
    private static List<string?> Choices(string value, bool several)
    {
        try
        {
            using var stored = JsonDocument.Parse(value);
            var root = stored.RootElement;
            var items = root.ValueKind == JsonValueKind.Array ? root.EnumerateArray().ToList() : [root];
            return items.Select(item => item.ValueKind == JsonValueKind.Object ? Text(item, "value") ?? Text(item, "label") : item.ToString())
                .Select(text => (string?)Plain(text ?? "")).ToList();
        }
        catch (JsonException)
        {
            return (several ? value.Split(',', StringSplitOptions.RemoveEmptyEntries) : [value]).Select(text => (string?)Plain(text)).ToList();
        }
    }

    private static string Plain(string value) => Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(value, @"</?[a-zA-Z][^>]*>", " ")).Replace('\u00a0', ' '), @"\s+", " ").Trim();
    // A repeating decimal such as 1/3 × 3 must not miss its limit by its last digit.
    private static string Number(decimal value) => decimal.Round(value, 12, MidpointRounding.AwayFromZero).ToString("0.############", CultureInfo.InvariantCulture);
    private static string Join(string value, string? unit) => string.IsNullOrWhiteSpace(unit) ? value : $"{value} {unit}";
    private static string? Text(JsonElement item, string name) => item.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value.ToString() : null;
}
