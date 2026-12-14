using System.Text.RegularExpressions;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndTestRequests;
using SHARED;

namespace APP.Services.Rnd;

/// <summary>
/// What each kind of document must contain. A draft may be saved half written; <see cref="Incomplete"/> is applied when it
/// is submitted, so a reviewer never receives an unfinished one.
/// </summary>
internal static partial class RndDocumentRules
{
    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{0,49}$")] private static partial Regex KeyPattern();

    /// <summary>Checked on every save: the right part is filled, and keys can be pointed at.</summary>
    internal static Error Malformed(RndDocumentKind kind, RndDocumentContent content)
    {
        object part = kind switch
        {
            RndDocumentKind.ProductDesign => content?.ProductDesign,
            RndDocumentKind.Procedure => content?.Procedure,
            RndDocumentKind.StabilityProtocol => content?.StabilityProtocol,
            RndDocumentKind.TransferProtocol => content?.TransferProtocol,
            RndDocumentKind.TransferReport => content?.TransferReport,
            RndDocumentKind.DevelopmentReport => content?.DevelopmentReport,
            _ => null,
        };
        if (part is null) return RndErrors.Invalid("Content", "The document's content is missing.");
        var filled = new object[] { content.ProductDesign, content.Procedure, content.StabilityProtocol, content.TransferProtocol, content.TransferReport, content.DevelopmentReport };
        if (filled.Count(item => item is not null) > 1) return RndErrors.Invalid("Content", "Send only the content that belongs to this kind of document.");

        foreach (var (what, keys) in Keys(content))
        {
            if (keys.FirstOrDefault(key => string.IsNullOrEmpty(key) || !KeyPattern().IsMatch(key)) is var bad && keys.Any(key => string.IsNullOrEmpty(key) || !KeyPattern().IsMatch(key)))
                return RndErrors.Invalid("Key", $"'{bad}' cannot name {what}. Use letters, digits and underscores, starting with a letter.");
            if (keys.GroupBy(key => key).FirstOrDefault(group => group.Count() > 1) is { } twice)
                return RndErrors.Invalid("KeyTwice", $"'{twice.Key}' is used twice for {what}.");
        }
        return null;
    }

    private static IEnumerable<(string What, List<string> Keys)> Keys(RndDocumentContent content)
    {
        if (content.ProductDesign is { } design)
        {
            yield return ("quality attributes", design.Attributes.Select(item => item.Key).ToList());
            yield return ("risks", design.Risks.Select(item => item.Key).ToList());
        }
        foreach (var stage in content.Procedure?.Stages ?? [])
        {
            // Calculations read parameters and earlier calculations by name, so these share one set of names.
            yield return ($"a value at {stage.Name}", stage.Parameters.Select(item => item.Key).Concat(stage.Calculations.Select(item => item.Key)).ToList());
            yield return ($"equipment at {stage.Name}", stage.Equipment.Select(item => item.Key).ToList());
        }
        if (content.StabilityProtocol is { } stability)
        {
            yield return ("conditions", stability.Conditions.Select(item => item.Key).ToList());
            yield return ("tests", stability.Tests.Select(item => item.Key).ToList());
        }
        if (content.TransferProtocol is { } transfer) yield return ("acceptance criteria", transfer.Criteria.Select(item => item.Key).ToList());
        if (content.TransferReport is { } report) yield return ("criteria", report.Results.Select(item => item.Key).ToList());
    }

    internal static Error Incomplete(RndDocumentKind kind, RndDocumentContent content) =>
        Problems(kind, content).FirstOrDefault() is { } problem ? RndErrors.State("Incomplete", problem) : null;

    private static IEnumerable<string> Problems(RndDocumentKind kind, RndDocumentContent content) => kind switch
    {
        RndDocumentKind.ProductDesign => Design(content.ProductDesign),
        RndDocumentKind.Procedure => Procedure(content.Procedure),
        RndDocumentKind.StabilityProtocol => Stability(content.StabilityProtocol),
        RndDocumentKind.TransferProtocol => Protocol(content.TransferProtocol),
        RndDocumentKind.TransferReport => Report(content.TransferReport),
        _ => Development(content.DevelopmentReport),
    };

    private static bool Empty(string text) => string.IsNullOrWhiteSpace(text);

    private static IEnumerable<string> Design(RndProductDesignContent design)
    {
        RndProfileElement[] needed =
        [
            RndProfileElement.IntendedUse, RndProfileElement.RouteOfAdministration, RndProfileElement.DosageForm, RndProfileElement.Strength,
            RndProfileElement.ContainerClosure, RndProfileElement.DrugRelease, RndProfileElement.QualityCriteria,
        ];
        foreach (var element in needed)
            if (!design.Profile.Any(item => item.Element == element && !Empty(item.Target)))
                yield return $"The target product profile has no entry for {Words(element.ToString())}.";
        if (!design.Attributes.Any(item => item.IsCritical)) yield return "Name at least one critical quality attribute.";
        foreach (var item in design.Attributes)
            if (Empty(item.Name) || Empty(item.Target) || Empty(item.Justification))
                yield return $"Attribute {item.Key} needs a name, a target and a reason for calling it {(item.IsCritical ? "critical" : "not critical")}.";
        var attributes = design.Attributes.Select(item => item.Key).ToHashSet();
        if (design.Risks.Count == 0) yield return "Add the risk assessment.";
        foreach (var risk in design.Risks)
        {
            if (Empty(risk.Cause) || Empty(risk.Effect)) yield return $"Risk {risk.Key} needs a cause and an effect.";
            if (new[] { risk.Severity, risk.Probability, risk.Detectability }.Any(score => score is < 1 or > 5)
                || risk.ResidualProbability is < 1 or > 5 || risk.ResidualDetectability is < 1 or > 5)
                yield return $"Score risk {risk.Key} from 1 to 5.";
            if (risk.AttributeKeys.Count == 0 || risk.AttributeKeys.Any(key => !attributes.Contains(key)))
                yield return $"Link risk {risk.Key} to the quality attributes it can harm.";
            if (risk.Severity * risk.Probability * risk.Detectability >= HighRisk && Empty(risk.Mitigation))
                yield return $"Risk {risk.Key} is high. Say how it is reduced.";
        }
        foreach (var attribute in design.Attributes.Where(item => item.IsCritical))
            if (!design.Controls.Any(item => item.AttributeKeys.Contains(attribute.Key)))
                yield return $"Nothing in the control strategy controls {attribute.Name}.";
        foreach (var control in design.Controls)
            if (Empty(control.Name) || Empty(control.Limit)) yield return "Every control needs a name and a limit.";
    }

    /// <summary>Severity x probability x detectability from which a mitigation is compulsory. Out of 125.</summary>
    internal const int HighRisk = 40;

    private static IEnumerable<string> Procedure(RndProcedureContent procedure)
    {
        if (procedure.Stages.Count == 0) yield return "Add at least one stage.";
        if (procedure.BatchSize is not > 0 || Empty(procedure.BatchSizeUnit)) yield return "Enter the batch size the procedure is written for.";
        foreach (var stage in procedure.Stages)
        {
            if (Empty(stage.Name)) { yield return "Every stage needs a name."; continue; }
            if (Empty(stage.Instructions)) yield return $"{stage.Name} has no instructions.";
            if (stage.MaxWaitHours <= 0) yield return $"The longest wait before {stage.Name} must be more than zero.";
            foreach (var item in stage.Parameters)
            {
                if (Empty(item.Name)) yield return $"A parameter at {stage.Name} has no name.";
                if (item.Lower > item.Upper || item.Target < item.Lower || item.Target > item.Upper) yield return $"The limits of {item.Name} at {stage.Name} do not fit together.";
                if (item.IsCritical && !item.IsText && item.Lower is null && item.Upper is null) yield return $"{item.Name} at {stage.Name} is critical, so it needs a limit.";
                if (item.IsText && (item.Lower ?? item.Upper ?? item.Target) is not null) yield return $"{item.Name} at {stage.Name} is recorded in words, so it cannot have number limits.";
            }
            foreach (var item in stage.Equipment.Where(item => Empty(item.Name))) yield return $"Equipment {item.Key} at {stage.Name} has no name.";
            if (stage.Yield is { } yield && (yield.Theoretical <= 0 || yield.LowerPercent > yield.UpperPercent || yield.UpperPercent <= 0))
                yield return $"The yield limits at {stage.Name} do not fit together.";
            var names = stage.Parameters.Where(item => !item.IsText).Select(item => item.Key).ToHashSet();
            if (stage.Yield is not null) names.Add(YieldName);
            foreach (var item in stage.Calculations)
            {
                if (Empty(item.Name)) yield return $"Calculation {item.Key} at {stage.Name} has no name.";
                if (item.Lower > item.Upper) yield return $"The limits of {item.Name} at {stage.Name} do not fit together.";
                if (RndArithmetic.Problem(item.Expression, names) is { } problem) yield return $"{item.Name} at {stage.Name} cannot be worked out: {problem}.";
                names.Add(item.Key);
            }
            if (stage.NeedsRelease && stage.Tests.Count == 0) yield return $"{stage.Name} needs a QC release, so list its tests.";
            foreach (var test in stage.Tests)
                if (RndTestRequestService.Limits(test) is { } wrong) yield return $"{stage.Name}: {wrong.Description}";
                else if (Empty(test.Method) && test.RndAnalyticalMethodId is null) yield return $"{stage.Name}: give the method for {test.Name}.";
        }
    }

    /// <summary>The name calculations use for the stage's recorded yield.</summary>
    internal const string YieldName = "yield";

    private static IEnumerable<string> Stability(RndStabilityProtocolContent protocol)
    {
        if (Empty(protocol.Objective)) yield return "Write the objective.";
        if (Empty(protocol.ContainerClosure)) yield return "Describe the container and closure.";
        if (protocol.Conditions.Count == 0) yield return "Add at least one storage condition.";
        if (protocol.Tests.Count == 0) yield return "Add at least one test.";
        foreach (var condition in protocol.Conditions)
        {
            if (condition.Months.Count < 2 || !condition.Months.Contains(0)) yield return $"{condition.Key} needs month 0 and at least one later month.";
            if (condition.Months.Any(month => month is < 0 or > 120) || condition.Months.Distinct().Count() != condition.Months.Count)
                yield return $"The months of {condition.Key} must be different numbers from 0 to 120.";
            if (condition.WindowDays is < 0 or > 60) yield return $"The window of {condition.Key} must be 0 to 60 days.";
            if (condition.Type == RndStabilityConditionType.Accelerated && condition.Months.Count < 3) yield return $"{condition.Key} is accelerated, so it needs at least three time points, such as 0, 3 and 6.";
        }
        foreach (var plan in protocol.Tests)
            if (plan.Test is null) yield return $"Test {plan.Key} is empty.";
            else if (RndTestRequestService.Limits(plan.Test) is { } wrong) yield return wrong.Description;
            else if (Empty(plan.Test.Method) && plan.Test.RndAnalyticalMethodId is null) yield return $"Give the method for {plan.Test.Name}.";
            else if (plan.SignificantChangePercent <= 0) yield return $"The significant change of {plan.Test.Name} must be more than zero.";
        if (protocol.Purpose == RndStabilityPurpose.Development) yield break;

        if (protocol.ProductionBatchSize is not > 0) yield return "A registration or commitment study needs the planned production batch size.";
        if (protocol.Tests.All(item => item.Test?.LimitType == RndTestLimitType.ReportOnly)) yield return "A registration or commitment study needs tests with limits.";
        var longTerm = protocol.Conditions.Where(item => item.Type == RndStabilityConditionType.LongTerm).ToList();
        if (longTerm.Count == 0) yield return "A registration or commitment study needs a long-term condition.";
        if (protocol.Purpose == RndStabilityPurpose.Registration && protocol.Conditions.All(item => item.Type != RndStabilityConditionType.Accelerated))
            yield return "A registration study needs an accelerated condition.";
        foreach (var condition in longTerm)
        {
            var last = condition.Months.DefaultIfEmpty().Max();
            if (last < 12) yield return $"{condition.Key} must run for at least 12 months.";
            // ICH Q1: every 3 months in the first year, every 6 in the second, then yearly.
            int[] expected = [0, 3, 6, 9, 12, 18, 24];
            var missing = expected.Concat(Enumerable.Range(3, 8).Select(year => year * 12)).Where(month => month <= last && !condition.Months.Contains(month)).ToList();
            if (missing.Count > 0 && Empty(protocol.Justification)) yield return $"{condition.Key} leaves out month {string.Join(", ", missing)}. Add them or justify it.";
        }
    }

    private static IEnumerable<string> Protocol(RndTransferProtocolContent protocol)
    {
        if (Empty(protocol.Objective) || Empty(protocol.Scope)) yield return "Write the objective and the scope.";
        if (Empty(protocol.SendingUnit) || Empty(protocol.ReceivingUnit)) yield return "Name the sending and the receiving unit.";
        if (protocol.BatchesRequired < 1) yield return "At least one transfer batch is required.";
        RndTransferArea[] areas = [RndTransferArea.Premises, RndTransferArea.Equipment, RndTransferArea.Process, RndTransferArea.Analytical, RndTransferArea.Materials, RndTransferArea.Documentation, RndTransferArea.Training];
        foreach (var area in areas)
            if (protocol.Gaps.All(item => item.Area != area)) yield return $"The gap assessment says nothing about {area.ToString().ToLowerInvariant()}. Record the finding even when there is no gap.";
        foreach (var gap in protocol.Gaps)
        {
            if (Empty(gap.Finding)) yield return "Every gap line needs its finding.";
            if (gap.Risk != RndRiskLevel.Low && Empty(gap.Action)) yield return $"The {gap.Risk.ToString().ToLowerInvariant()} risk under {gap.Area.ToString().ToLowerInvariant()} needs an action.";
            if (gap.Risk == RndRiskLevel.High && Empty(gap.Evidence)) yield return $"The high risk under {gap.Area.ToString().ToLowerInvariant()} must be dealt with before approval. Give the evidence.";
        }
        if (protocol.Comparisons.Count == 0) yield return "Compare the equipment, batch size and critical parameters of the two units.";
        foreach (var item in protocol.Comparisons)
        {
            if (Empty(item.Item) || Empty(item.Sending) || Empty(item.Receiving)) yield return "Every comparison needs both sides.";
            if (!item.IsEquivalent && Empty(item.Justification)) yield return $"{item.Item} is not equivalent. Say why the transfer can still go on.";
        }
        RndUnitRole[] roles = [RndUnitRole.ResearchAndDevelopment, RndUnitRole.Production, RndUnitRole.QualityAssurance, RndUnitRole.QualityControl];
        foreach (var role in roles)
            if (!protocol.Responsibilities.Any(item => item.Unit == role && !Empty(item.Responsibility))) yield return $"Write what {Words(role.ToString())} is responsible for.";
        if (protocol.Criteria.Count == 0) yield return "Set the acceptance criteria before the work starts.";
        if (protocol.Criteria.Any(item => Empty(item.Name) || Empty(item.Requirement))) yield return "Every acceptance criterion needs a name and a requirement.";
    }

    private static IEnumerable<string> Report(RndTransferReportContent report)
    {
        if (Empty(report.Summary) || Empty(report.Conclusion)) yield return "Write the summary and the conclusion.";
        if (Empty(report.DeviationSummary)) yield return "Summarise the deviations, or say there were none.";
        foreach (var result in report.Results)
            if (Empty(result.Result) || Empty(result.Evidence)) yield return $"Criterion {result.Key} needs its result and evidence.";
        if (report.IsComplete && report.Results.Any(item => !item.Met)) yield return "The transfer cannot be complete while a criterion is not met.";
    }

    private static IEnumerable<string> Development(RndDevelopmentReportContent report)
    {
        (string Name, string Text)[] sections =
        [
            ("the active ingredient", report.ActiveIngredient), ("the excipients", report.Excipients), ("formulation development", report.FormulationDevelopment),
            ("overages", report.Overages), ("physicochemical and biological properties", report.PhysicochemicalAndBiological),
            ("process development", report.ProcessDevelopment), ("the container closure system", report.ContainerClosure),
            ("microbiological attributes", report.Microbiological), ("compatibility", report.Compatibility),
        ];
        foreach (var (name, text) in sections)
            if (Empty(text)) yield return $"The section on {name} is empty. If it does not apply, say why.";
    }

    internal static string Words(string name) => Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ").ToLowerInvariant();
}
