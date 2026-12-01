using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using DOMAIN.Entities.Forms;

#nullable enable

namespace APP.Services.Forms;

/// <summary>Input completeness only; governed formula execution remains authoritative.</summary>
internal static class FormAnswerCompleteness
{
    public static bool IsComplete(string? value, QuestionType type, string? definition)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        if (Microbial.MicrobialValues.IsMicrobial(type)) return Microbial.MicrobialValues.IsComplete(type, value);
        if (type is not (QuestionType.Formula or QuestionType.Table
            or QuestionType.Checkbox or QuestionType.Instrument)) return true;
        try
        {
            using var document = JsonDocument.Parse(value);
            var answer = document.RootElement;
            if (type is QuestionType.Checkbox or QuestionType.Instrument)
                return answer.ValueKind == JsonValueKind.Array && answer.GetArrayLength() > 0
                    && answer.EnumerateArray().All(item => Text(Get(item, "value")) || Text(item));
            using var configDocument = JsonDocument.Parse(definition ?? "null");
            var config = Unwrap(configDocument.RootElement);
            if (type == QuestionType.Table)
                return config.ValueKind == JsonValueKind.Object && answer.ValueKind == JsonValueKind.Object && Properties(answer).Any()
                    && Properties(Get(config, "cellConfigs")).All(cell =>
                        Get(cell.Value, "isMerged").ValueKind == JsonValueKind.True
                        || Get(cell.Value, "type").ToString() is not ("input" or "select")
                        || Text(Get(answer, cell.Name)));
            if (answer.ValueKind != JsonValueKind.Object || !Properties(answer).Any()) return false;
            var mode = Get(config, "mode").ToString();
            if (IsUniformity(config))
            {
                var inputs = Get(answer, "inputs");
                _ = int.TryParse(Get(config, "sampleCount").ToString().Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var count);
                return count is > 0 and <= 1000 && (mode == "capsule"
                    ? Numeric(Get(inputs, "bulkCapsules")) && Numeric(Get(inputs, "bulkShells"))
                        && Numbers(Get(inputs, "capsWts"), count) && Numbers(Get(inputs, "shellWts"), count)
                    : Numeric(Get(inputs, "bulkTotal")) && Numbers(Get(inputs, "indWts"), count));
            }
            if (!Text(Get(config, "expression"))) return false;
            var formulaType = Get(config, "type").ToString();
            if (formulaType == "2") return false;
            if (formulaType != "3")
            {
                var constants = Get(config, "constants");
                return Regex.Matches(Get(config, "expression").GetString()!, @":([A-Za-z0-9_]+)")
                    .All(match => Numeric(Get(constants, match.Groups[1].Value))
                        || Numeric(Get(answer, match.Groups[1].Value)))
                    && Properties(answer).All(item => Numeric(item.Value));
            }
            var standard = Get(answer, "standardInputs");
            // Only the inputs the worksheet shows are required. A formula whose standard (or sample) inputs are switched
            // off can still list them in its settings; the analyst never sees those boxes, so they can never be filled.
            var standardShown = Shown(config, "standardInput", "standardInputs") && Get(config, "standardInTable").ValueKind == JsonValueKind.True;
            if (!Inputs(standardShown ? Get(config, "standardInputs") : default, standard)) return false;
            var samples = Items(Get(answer, "sampleInputs")).ToList();
            var configuredSamples = Shown(config, "sampleInput", "sampleInputs") ? Items(Get(config, "sampleInputs")).ToList() : [];
            if (samples.Count < configuredSamples.Count || samples.Where((sample, index) =>
                !Inputs(index < configuredSamples.Count ? configuredSamples[index] : default, sample)).Any()) return false;
            var manual = Get(answer, "manualVars");
            var expressions = Get(config, "expression").ToString() + " "
                + string.Join(" ", Items(Get(config, "namedExpressions")).Select(item => Get(item, "expression").ToString()));
            var referenced = Regex.Matches(expressions, @":([A-Za-z0-9_.]+)")
                .Select(match => match.Groups[1].Value).ToHashSet();
            var manualKeys = Properties(Get(config, "manualVars")).Select(item => item.Name)
                .Concat(Properties(Get(config, "manualVarLabels")).Select(item => item.Name))
                .Concat(Properties(manual).Select(item => item.Name)).Where(referenced.Contains).Distinct().ToList();
            if (manualKeys.Any(key =>
            {
                var entry = Get(manual, key);
                return !Numeric(entry) && !Numeric(Get(entry, "value"))
                    && !(Text(Get(entry, "raw")) && Numeric(Get(entry, "evaluated")));
            })) return false;
            var rows = Count(First(config, "numberOfReadings", "noOfReadings"), Items(Get(config, "rowHeaders")).Count());
            var columns = Items(Get(config, "headers")).Count();
            if (columns == 0) columns = Count(First(config, "numberOfSamples", "noOfSamples"))
                + (Get(config, "standardInTable").ValueKind == JsonValueKind.True ? 1 : 0);
            var table = Items(Get(answer, "tableData")).ToList();
            // A formula without sample or standard columns has no readings table (the worksheet shows none), however
            // many readings its settings default to; only its manual and input values are required.
            // Calculated table columns evaluate cell by cell, so a worksheet with them needs every reading.
            var everyCell = Get(config, "formulaInTable").ValueKind == JsonValueKind.True;
            if (columns > 0 && (everyCell
                    ? table.Count < rows || table.Any(row => !Numbers(row, columns))
                    : !Readings(table, rows, columns))) return false;
            return Properties(standard).Any() || samples.Any(sample => Properties(sample).Any())
                || manualKeys.Count > 0 || table.Any(row => Items(row).Any());
        }
        catch (JsonException)
        {
            // Older clients persisted these choices as comma-separated option text.
            return type is QuestionType.Checkbox or QuestionType.Instrument
                && value.TrimStart()[0] is not ('[' or '{' or '"')
                && value.Split(',').All(item => !string.IsNullOrWhiteSpace(item));
        }
    }

    private static JsonElement Unwrap(JsonElement value)
    {
        for (var depth = 0; depth < 4 && value.ValueKind == JsonValueKind.String; depth++)
        {
            using var nested = JsonDocument.Parse(value.GetString()!);
            value = nested.RootElement.Clone();
        }
        foreach (var key in new[] { "schema", "data", "value", "settings", "formula" })
        {
            if (Text(Get(value, "expression")) || Text(Get(value, "mode"))) break;
            var nested = ReadSettingsObject(Get(value, key));
            if (nested.ValueKind != JsonValueKind.Object) continue;
            value = Merge(value, nested);
            break;
        }
        // The option can wrap the builder settings under expression. Uniformity settings have no equation.
        var expression = ReadSettingsObject(Get(value, "expression"));
        return Text(Get(expression, "expression")) || IsUniformity(expression) ? Merge(value, expression) : value;
    }

    private static bool IsUniformity(JsonElement config) => Get(config, "mode").ToString() is "capsule" or "tablet" or "tube";

    private static JsonElement ReadSettingsObject(JsonElement value)
    {
        for (var depth = 0; depth < 4 && value.ValueKind == JsonValueKind.String; depth++)
        {
            var text = value.GetString()!.TrimStart();
            if (text.Length == 0 || text[0] is not ('{' or '"')) return default;
            try
            {
                using var nested = JsonDocument.Parse(text);
                value = nested.RootElement.Clone();
            }
            catch (JsonException) { return default; }
        }
        return value.ValueKind == JsonValueKind.Object ? value : default;
    }

    private static JsonElement Merge(JsonElement wrapper, JsonElement settings)
    {
        var result = Properties(wrapper).ToDictionary(item => item.Name, item => item.Value);
        foreach (var item in Properties(settings)) result[item.Name] = item.Value;
        return JsonSerializer.SerializeToElement(result);
    }

    private static bool Shown(JsonElement config, string flag, string inputs) => Get(config, flag).ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => Items(Get(config, inputs)).Any(),
    };
    private static JsonElement Get(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var item) ? item : default;
    private static JsonElement First(JsonElement value, string first, string second) =>
        Get(value, first).ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? Get(value, second) : Get(value, first);
    private static IEnumerable<JsonProperty> Properties(JsonElement value) =>
        value.ValueKind == JsonValueKind.Object ? value.EnumerateObject() : [];
    private static IEnumerable<JsonElement> Items(JsonElement value) =>
        value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : [];
    private static bool Text(JsonElement value) => value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString());
    private static bool Numeric(JsonElement value) => value.ValueKind is JsonValueKind.Number or JsonValueKind.String
        && double.TryParse(value.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number);
    private static int Count(JsonElement value, int fallback = 0) => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var count) ? count : fallback;
    private static bool Numbers(JsonElement value, int count) => value.ValueKind == JsonValueKind.Array
        && value.GetArrayLength() >= count && value.EnumerateArray().All(Numeric);
    /// <summary>
    /// The readings table is complete when every column has at least two readings (or every row, when the table has
    /// fewer than two) and every filled cell is a number. The remaining rows are optional: for example five standard
    /// injections and two per sample. The formula's column statistics are taken over the filled cells, so blanks are
    /// not values.
    /// Not used for worksheets with calculated table columns, which need every cell.
    /// </summary>
    /// <summary>Fewest readings a column needs before its average is taken.</summary>
    internal const int MinimumReadings = 2;
    private static bool Readings(IReadOnlyList<JsonElement> table, int rows, int columns)
    {
        if (table.Count < rows || table.Any(row => row.ValueKind != JsonValueKind.Array)) return false;
        var required = Math.Min(MinimumReadings, rows);
        var filled = new int[columns];
        foreach (var row in table)
        {
            var index = 0;
            foreach (var cell in row.EnumerateArray())
            {
                if (index >= columns) break;
                var blank = cell.ValueKind == JsonValueKind.Null
                    || cell.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(cell.GetString());
                if (!blank)
                {
                    if (!Numeric(cell)) return false;
                    filled[index]++;
                }
                index++;
            }
        }
        return filled.All(count => count >= Math.Max(required, 1));
    }
    private static bool Inputs(JsonElement configured, JsonElement entered) => Items(configured).All(input =>
        Text(Get(input, "key")) && Numeric(Get(entered, Get(input, "key").GetString()!)))
        && Properties(entered).All(item => Numeric(item.Value));
}
