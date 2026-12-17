using System.Globalization;
using System.Text.Json.Nodes;

#nullable enable
namespace APP.Services.Formulas;

internal static class UniformityFormulaInputs
{
    internal static Dictionary<string, string?> Resolve(JsonObject config, JsonObject answer)
    {
        var inputs = answer["inputs"] as JsonObject;
        var count = int.TryParse(config["sampleCount"]?.ToString().Trim(), NumberStyles.None,
            CultureInfo.InvariantCulture, out var parsed) && parsed is > 0 and <= 1000 ? parsed : 0;
        if (LegacyFormulaRepairDefinition.Text(config, "mode") == "capsule")
        {
            var capsules = Readings(inputs?["capsWts"], count);
            var shells = Readings(inputs?["shellWts"], count);
            // Content extrema come from paired readings for each capsule and its own shell.
            var contents = capsules is not null && shells is not null
                ? capsules.Zip(shells, (capsule, shell) => capsule - shell).ToArray() : null;
            return new()
            {
                ["capsulesWeight"] = Format(Weight(inputs?["bulkCapsules"])),
                ["shellsWeight"] = Format(Weight(inputs?["bulkShells"])),
                ["minimumContentWeight"] = Format(contents?.Min()),
                ["maximumContentWeight"] = Format(contents?.Max()),
                ["minimumCapsuleWeight"] = Format(capsules?.Min()),
                ["maximumCapsuleWeight"] = Format(capsules?.Max())
            };
        }

        var individuals = Readings(inputs?["indWts"], count);
        return new()
        {
            ["combinedWeight"] = Format(Weight(inputs?["bulkTotal"])),
            ["minimumWeight"] = Format(individuals?.Min()),
            ["maximumWeight"] = Format(individuals?.Max())
        };
    }

    private static decimal[]? Readings(JsonNode? node, int count)
    {
        if (count == 0 || node is not JsonArray readings || readings.Count < count) return null;
        var values = new decimal[count];
        for (var index = 0; index < count; index++)
        {
            if (Weight(readings[index]) is not { } weight) return null;
            values[index] = weight;
        }
        return values;
    }

    private static decimal? Weight(JsonNode? node) =>
        node is JsonValue value && decimal.TryParse(value.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var weight)
            ? weight : null;

    private static string? Format(decimal? value) => value?.ToString(CultureInfo.InvariantCulture);
}
