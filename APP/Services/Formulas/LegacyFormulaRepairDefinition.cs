using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

#nullable enable
namespace APP.Services.Formulas;

/// <summary>Bounded legacy arithmetic adapter. It validates expressions, not scientific release evidence.</summary>
public static class LegacyFormulaRepairDefinition
{
    public const string Policy = "oryx-decimal-v1-half-up";
    private static readonly Regex Token = new(@":([A-Za-z][A-Za-z0-9_.]*)|(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?|[()+*/^\-]", RegexOptions.CultureInvariant);
    public static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    public static JsonObject Payload(string raw)
    {
        if (Encoding.UTF8.GetByteCount(raw) > 262144) throw new ArgumentException("Formula configuration is too large.");
        JsonNode? value = JsonNode.Parse(raw, documentOptions: new JsonDocumentOptions { MaxDepth = 32 });
        for (var depth = 0; depth < 6; depth++)
        {
            if (value is JsonValue scalar && scalar.TryGetValue<string>(out var text)) { value = JsonNode.Parse(text); continue; }
            if (value is not JsonObject obj) break;
            if (obj["expression"] is JsonValue expression && expression.TryGetValue<string>(out var nested) && nested.TrimStart().StartsWith('{'))
            { value = JsonNode.Parse(nested); continue; }
            if (obj.ContainsKey("expression") || obj.ContainsKey("mode")) return obj;
            value = new[] { "settings", "formula", "schema", "data", "value" }.Select(key => obj[key]).FirstOrDefault(node => node is not null);
        }
        throw new ArgumentException("A supported formula configuration is required.");
    }

    /// <summary>
    /// Checks a repaired configuration. A hand-typed repair may change only the expression and manual-input labels of the one
    /// it replaces. An <paramref name="approvedRevision"/> was itself reviewed and approved, so it replaces the test's formula
    /// whatever that was: it is not compared with the old one at all, only checked as a formula this repair can calculate.
    /// Readings that no longer fit are reported as missing inputs and must be entered again before recalculation.
    /// </summary>
    public static string? Validate(string before, string after, bool approvedRevision = false)
    {
        try
        {
            var next = Payload(after);
            // An approved revision replaces the test's formula and readings and is calculated with its own reviewed
            // definition, so neither the old formula nor this repair's calculator limits it.
            if (approvedRevision) return null;
            if (Number(next, "type", 0) is not (0 or 3)) return "This repair supports Simple and Universal arithmetic formulas. Other formula types need their own repair adapter.";
            var old = approvedRevision ? null : Payload(before);
            var stableOld = (JsonObject?)old?.DeepClone(); var stableNext = (JsonObject)next.DeepClone();
            foreach (var key in new[] { "expression", "manualVarLabels" }) { stableOld?.Remove(key); stableNext.Remove(key); }
            if (stableOld is not null && !JsonNode.DeepEquals(stableOld, stableNext))
            {
                var changed = stableOld.Select(pair => pair.Key).Union(stableNext.Select(pair => pair.Key))
                    .Where(key => !JsonNode.DeepEquals(stableOld[key], stableNext[key])).Order(StringComparer.Ordinal);
                return "Only the expression and manual-input labels can change in this repair. Table shape, units, inputs, constants and precision must stay unchanged. Changed: "
                    + string.Join(", ", changed) + ".";
            }
            if (next["namedExpressions"] is JsonArray named && named.Count > 0 || next["formulaInTable"]?.GetValue<bool>() == true || next["averageAllResults"]?.GetValue<bool>() == true)
                return "Named expressions, derived table columns and averaged result sets require their own repair adapter.";
            var expression = Text(next, "expression");
            if (expression.Length is < 1 or > 4000) return "Enter an expression of 1–4000 characters.";
            var compact = Regex.Replace(expression, @"\s", "");
            if (string.Concat(Token.Matches(compact).Select(m => m.Value)) != compact) return "Use numeric arithmetic and colon-prefixed variables; bare names and functions are unsupported.";
            _ = new LegacyFormulaRepairExpression(expression).Parse();
            if (next["manualVarLabels"] is JsonObject labels && (labels.Count > 100 || labels.Any(x => !Regex.IsMatch(x.Key, @"^[A-Za-z][A-Za-z0-9_]{0,99}$") || x.Value is not JsonValue v || !v.TryGetValue<string>(out var label) || label.Length is < 1 or > 200)))
                return "Manual inputs need plain variable keys and labels of 1–200 characters.";
            if (Number(next, "noOfSamples", Number(next, "numberOfSamples", 2)) is < 1 or > 100) return "Unsupported sample count.";
            foreach (var key in Variables(LegacyFormulaInputKeys.Normalize(next, expression)))
                if (!Known(next, key)) return $"Variable :{key} has no input, constant or table binding. Add its manual-input label or correct the reference.";
            return null;
        }
        catch (Exception error) when (error is JsonException or ArgumentException or InvalidOperationException or FormatException)
        { return "Invalid formula configuration: " + error.Message; }
    }

    public static IEnumerable<string> Variables(string expression) => Token.Matches(expression)
        .Where(m => m.Groups[1].Success).Select(m => m.Groups[1].Value).Distinct();
    public static int Number(JsonObject value, string key, int fallback) => value[key] is JsonValue node && node.TryGetValue<int>(out var number) ? number : fallback;
    public static string Text(JsonObject value, string key) => value[key] is JsonValue node && node.TryGetValue<string>(out var text) ? text : "";
    private static bool Known(JsonObject config, string key)
    {
        if (Number(config, "type", 0) == 0) return true;
        if (config["constants"] is JsonObject constants && constants.ContainsKey(key) || config["manualVarLabels"] is JsonObject labels && labels.ContainsKey(key)) return true;
        if (Regex.IsMatch(key, @"^(standard|sample\d*)(Avg|SD|RSD)$") || Regex.IsMatch(key, @"^R\d+(standard|sample\d*)$")) return true;
        if (LegacyFormulaInputKeys.TryBinding(config, key, out _, out _)) return true;
        var match = Regex.Match(key, @"^(standardInput|sampleInput\d*)\.([A-Za-z][A-Za-z0-9_]*)$");
        if (!match.Success) return false;
        var inputs = match.Groups[1].Value == "standardInput" ? config["standardInputs"] as JsonArray
            : (config["sampleInputs"] as JsonArray)?.FirstOrDefault() as JsonArray;
        return inputs?.OfType<JsonObject>().Any(input => Text(input, "key") == match.Groups[2].Value) == true;
    }

    /// <summary>Whether the legacy settings report the result in percent ("Percentage" switched on).</summary>
    public static bool Percentage(JsonObject config) =>
        config["percentageResults"]?.ToString() is "true" or "True" || config["percent"]?.ToString() is "true" or "True";

    public static (JsonElement Definition, string Hash) Compile(string raw)
    {
        var config = Payload(raw); var universal = Number(config, "type", 0) == 3;
        var count = universal ? Number(config, "numberOfSamples", Number(config, "noOfSamples", 2)) : 1;
        var normalized = universal ? LegacyFormulaInputKeys.Normalize(config, Text(config, "expression")) : Text(config, "expression");
        var expressions = Enumerable.Range(1, count).Select(sample => universal
            ? LegacyFormulaInputKeys.Expand(config, Regex.Replace(normalized, @":sample(Avg|SD|RSD)\b|:sampleInput\.|:R(\d+)sample\b", m => m.Value.StartsWith(":sampleInput", StringComparison.Ordinal)
                ? $":sampleInput{sample}." : m.Groups[2].Success ? $":R{m.Groups[2].Value}sample{sample}" : $":sample{sample}{m.Groups[1].Value}"), sample)
            : normalized).ToArray();
        // "Percentage" means the formula gives a fraction reported in percent, as Oryx Next showed it: the result is the
        // expression times 100. Without this a 103% assay was stored as 1.03.
        var percentage = Percentage(config);
        if (percentage) expressions = expressions.Select(expression => $"({expression}) * 100").ToArray();
        var definition = JsonSerializer.SerializeToElement(new
        {
            formulaLanguageVersion = "oryx-formula-v1", numericPolicyVersion = Policy,
            variables = expressions.SelectMany(Variables).Distinct().Order(StringComparer.Ordinal).Select(key => new
            { key, label = key, dataType = 0, valueShape = 0, scope = 0, unit = (string?)null, required = true }).ToArray(),
            results = expressions.Select((expression, i) => new
            {
                key = $"sample{i + 1}", label = $"Sample {i + 1}", expression, unit = (string?)null,
                numericScale = percentage ? 2 : 0,
                rounding = new { kind = 0, digits = Number(config, "finalResultDecimalPlaces", Number(config, "decimalPlaces", 2)) }
            }).ToArray()
        });
        var executable = JsonNode.Parse(definition.GetRawText())!.AsObject();
        foreach (var variable in executable["variables"]!.AsArray().OfType<JsonObject>()) variable.Remove("label");
        var results = executable["results"]!.AsArray().OfType<JsonObject>().OrderBy(r => Text(r, "key"), StringComparer.Ordinal).ToList();
        foreach (var result in results) { result.Remove("label"); result["expression"] = new LegacyFormulaRepairExpression(Text(result, "expression")).Parse(); }
        executable["results"] = new JsonArray(results.Select(r => r.DeepClone()).ToArray());
        return (definition, FormulaCanonicalJson.HashJson("oryx:formula-definition:v1", executable.ToJsonString(), 262144));
    }

    public static JsonElement ValidationRequest(string raw)
    {
        var compiled = Compile(raw);
        return JsonSerializer.SerializeToElement(new { schemaVersion = "oryx-formula-service-validate-request-v1",
            requestId = Guid.NewGuid().ToString("N"), formulaLanguageVersion = "oryx-formula-v1", numericPolicyVersion = Policy,
            definitionHash = compiled.Hash, definition = compiled.Definition, testCases = Array.Empty<object>() });
    }

    public static string InputHash(string raw)
    {
        var value = JsonNode.Parse(raw) as JsonObject ?? throw new ArgumentException("Saved readings must be an object.");
        foreach (var key in new[] { "settings", "results", "result", "averageResult", "stats" }) value.Remove(key);
        return Hash(value.ToJsonString());
    }

    /// <summary>
    /// The name an analyst knows an input by: its manual-input label, its standard or sample input label, the readings
    /// table column a statistic comes from, or the variable key when nothing better is recorded.
    /// </summary>
    public static string InputLabel(string definition, string key)
    {
        try
        {
            var config = Payload(definition);
            if (config["manualVarLabels"] is JsonObject labels && labels[key] is JsonValue label && label.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text))
                return $"{text.Trim()} ({key})";
            if (LegacyFormulaInputKeys.TryBinding(config, key, out var sample, out var inputKey))
            {
                var inputs = sample is null ? config["standardInputs"] as JsonArray : (config["sampleInputs"] as JsonArray)?.FirstOrDefault() as JsonArray;
                var name = inputs?.OfType<JsonObject>().FirstOrDefault(input => Text(input, "key") == inputKey) is { } input && Text(input, "label") is { Length: > 0 } inputLabel ? inputLabel : inputKey;
                return sample is null ? $"standard {name}" : $"sample {sample} {name}";
            }
            var table = Regex.Match(key, @"^(standard|sample(\d+))(Avg|SD|RSD)$");
            if (table.Success) return table.Groups[1].Value == "standard" ? "the standard column of the readings table" : $"the Sample {table.Groups[2].Value} column of the readings table";
            var cell = Regex.Match(key, @"^R(\d+)(standard|sample(\d+))$");
            if (cell.Success) return $"reading {cell.Groups[1].Value} of {(cell.Groups[2].Value == "standard" ? "the standard" : $"Sample {cell.Groups[3].Value}")}";
        }
        catch (Exception error) when (error is JsonException or ArgumentException or InvalidOperationException) { }
        return key;
    }

    private static JsonNode? Present(JsonNode? node) => node is null || string.IsNullOrWhiteSpace(node.ToString()) ? null : node;

    private static string? NullIfBlank(string text) => string.IsNullOrWhiteSpace(text) ? null : text;

    public static Dictionary<string, string?> ResolveInputs(string definition, string value) =>
        ResolveInputs(definition, value, Compile(definition).Definition.GetProperty("variables").EnumerateArray()
            .Select(variable => variable.GetProperty("key").GetString() ?? ""), null);

    /// <summary>
    /// Reads each variable's value from a saved worksheet answer. <paramref name="calculatedCells"/> are table cells a
    /// derived column computed; they replace the stored cell when the column statistics are taken.
    /// </summary>
    public static Dictionary<string, string?> ResolveInputs(string definition, string value, IEnumerable<string> keys,
        IReadOnlyDictionary<(int Row, int Column), string>? calculatedCells)
    {
        var config = Payload(definition); var answer = JsonNode.Parse(value) as JsonObject ?? new();
        if (Text(config, "mode") is "capsule" or "tablet" or "tube")
        {
            var weights = UniformityFormulaInputs.Resolve(config, answer);
            return keys.ToDictionary(key => key, key => weights.GetValueOrDefault(key));
        }
        var result = new Dictionary<string, string?>();
        string Cell(JsonArray rows, int row, int column) => calculatedCells is not null && calculatedCells.TryGetValue((row, column), out var computed)
            ? computed : (rows.ElementAtOrDefault(row) as JsonArray)?.ElementAtOrDefault(column)?.ToString() ?? "";
        foreach (var key in keys)
        {
            JsonNode? input = null;
            if (Number(config, "type", 0) == 0) input = answer[key];
            if (config["constants"] is JsonObject constants && constants[key] is { } constant) input = constant;
            if (answer["manualVars"] is JsonObject manual && manual[key] is { } entry)
                // As the normal formula runtime does: the worksheet's evaluated number, not the text the analyst typed
                // (which may be an expression such as "25 x 4" or carry separators the engine refuses).
                input = entry is JsonObject obj ? Present(obj["evaluated"]) ?? Present(obj["value"]) ?? obj["raw"] : entry;
            var match = Regex.Match(key, @"^(standardInput|sampleInput(\d+))\.(.+)$");
            if (match.Success)
            {
                var group = match.Groups[1].Value == "standardInput" ? answer["standardInputs"] as JsonObject
                    : (answer["sampleInputs"] as JsonArray)?.ElementAtOrDefault(int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) - 1) as JsonObject;
                input = group?[match.Groups[3].Value];
            }
            if (LegacyFormulaInputKeys.TryBinding(config, key, out var sample, out var inputKey))
            {
                var group = sample is null ? answer["standardInputs"] as JsonObject
                    : (answer["sampleInputs"] as JsonArray)?.ElementAtOrDefault(sample.Value - 1) as JsonObject;
                input = group?[inputKey];
            }
            var table = Regex.Match(key, @"^(standard|sample(\d+))(Avg|SD|RSD)$");
            if (table.Success && answer["tableData"] is JsonArray rows)
            {
                var column = table.Groups[1].Value == "standard" ? 0 : int.Parse(table.Groups[2].Value, CultureInfo.InvariantCulture) - (config["standardInTable"]?.ToString() == "false" ? 1 : 0);
                var values = Enumerable.Range(0, rows.Count).Select(row => Cell(rows, row, column));
                result[key] = FormulaDecimalStatistics.Calculate(values, table.Groups[3].Value == "Avg" ? 0 : table.Groups[3].Value == "SD" ? 1 : 3,
                    Number(config, "inputDecimalPlaces", 12), Number(config, "tableCalculationDecimalPlaces", Number(config, "decimalPlaces", 2)));
                continue;
            }
            var cell = Regex.Match(key, @"^R(\d+)(standard|sample(\d+))$");
            if (cell.Success && answer["tableData"] is JsonArray tableRows)
            {
                var row = int.Parse(cell.Groups[1].Value, CultureInfo.InvariantCulture) - 1;
                var col = cell.Groups[2].Value == "standard" ? 0 : int.Parse(cell.Groups[3].Value, CultureInfo.InvariantCulture) - (config["standardInTable"]?.ToString() == "false" ? 1 : 0);
                result[key] = row >= 0 && row < tableRows.Count ? NullIfBlank(Cell(tableRows, row, col)) : null;
                continue;
            }
            result[key] = input?.ToString();
        }
        return result;
    }
}
