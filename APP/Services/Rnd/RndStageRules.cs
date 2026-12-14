using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndTrialBatches;

namespace APP.Services.Rnd;

/// <summary>Reads a stage's recorded entries against what its procedure asks for.</summary>
internal static class RndStageRules
{
    internal static RndProcedureStage Definition(RndTrialStage stage) => RndJson.Read<RndProcedureStage>(stage.DefinitionJson);

    /// <summary>The entries in force: the newest for each thing recorded, and every note.</summary>
    internal static List<RndStageEntry> Current(IEnumerable<RndStageEntry> entries)
    {
        var all = entries.OrderBy(item => item.Number).ToList();
        var replaced = all.Where(item => item.CorrectsId.HasValue).Select(item => item.CorrectsId.Value).ToHashSet();
        return all.Where(item => !replaced.Contains(item.Id)).ToList();
    }

    internal static RndStageEntry Find(IEnumerable<RndStageEntry> entries, RndStageEntryKind kind, string key = null) =>
        Current(entries).LastOrDefault(item => item.Kind == kind && (item.Key ?? "") == (key ?? ""));

    /// <summary>
    /// What the procedure asks for and nobody has recorded, in words. The second person's check counts only when nothing
    /// was recorded after it.
    /// </summary>
    internal static List<string> Outstanding(RndTrialStage stage, RndProcedureStage definition, bool includeCheck = true)
    {
        var missing = new List<string>();
        if (definition is null) return missing;
        if (definition.NeedsLineClearance && Find(stage.Entries, RndStageEntryKind.LineClearance) is null) missing.Add("line clearance");
        missing.AddRange(definition.Equipment.Where(item => Find(stage.Entries, RndStageEntryKind.Equipment, item.Key) is null).Select(item => item.Name));
        missing.AddRange(definition.Parameters.Where(item => Find(stage.Entries, RndStageEntryKind.Parameter, item.Key) is null).Select(item => item.Name));
        if (definition.Yield is not null && Find(stage.Entries, RndStageEntryKind.Yield) is null) missing.Add("yield");
        if (includeCheck && definition.NeedsSecondCheck && !IsChecked(stage)) missing.Add("a second person's check");
        return missing;
    }

    internal static bool IsChecked(RndTrialStage stage) =>
        stage.Entries.Where(item => item.Kind == RndStageEntryKind.Check).MaxBy(item => item.Number) is { } check
        && stage.Entries.All(item => item.Number <= check.Number || item.Kind == RndStageEntryKind.Note);

    internal static bool? Within(decimal value, decimal? lower, decimal? upper) =>
        lower is null && upper is null ? null : !(value < lower) && !(value > upper);

    internal static string Limits(decimal? lower, decimal? upper, string unit)
    {
        var range = (lower, upper) switch
        {
            ({ } low, { } high) => $"{Number(low)} to {Number(high)}",
            ({ } low, null) => $"at least {Number(low)}",
            (null, { } high) => $"at most {Number(high)}",
            _ => "no limit",
        };
        return string.IsNullOrWhiteSpace(unit) ? range : $"{range} {unit}";
    }

    internal static string Number(decimal value) => value.ToString("0.############################", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Works out every calculation from the values in force. Null with a reason when one cannot be done.</summary>
    internal static (List<(RndStageCalculation Calculation, decimal Value)> Answers, string Problem) Calculate(RndTrialStage stage, RndProcedureStage definition)
    {
        var values = Current(stage.Entries).Where(item => item.Kind == RndStageEntryKind.Parameter && item.Value.HasValue).ToDictionary(item => item.Key, item => item.Value.Value);
        if (Find(stage.Entries, RndStageEntryKind.Yield)?.Value is { } made) values[RndDocumentRules.YieldName] = made;
        var answers = new List<(RndStageCalculation, decimal)>();
        foreach (var item in definition?.Calculations ?? [])
        {
            var (answer, problem) = RndArithmetic.Evaluate(item.Expression, name => values.TryGetValue(name, out var value) ? value : null);
            if (answer is not { } exact) return (null, $"{item.Name} cannot be worked out: {problem}. Correct the values recorded.");
            // Twelve decimals is far finer than any balance, and keeps thirds from filling the column.
            var rounded = Math.Round(exact, 12, MidpointRounding.AwayFromZero);
            values[item.Key] = rounded;
            answers.Add((item, rounded));
        }
        return (answers, null);
    }
}
