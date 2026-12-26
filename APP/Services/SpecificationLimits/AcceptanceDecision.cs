#nullable enable
namespace APP.Services.SpecificationLimits;

/// <summary>What the laboratory recorded for a rule.</summary>
/// <param name="Readings">The recorded results as written, one per unit, sample or component.</param>
/// <param name="AnalystComplies">The analyst's decision, for a descriptive rule.</param>
/// <param name="DecidedBy">Who made that decision.</param>
public sealed record RecordedResult(IReadOnlyList<string?> Readings, bool? AnalystComplies = null, string? DecidedBy = null)
{
    public static RecordedResult Of(params string?[] readings) => new(readings);
}

public enum AcceptanceVerdict
{
    Complies = 0,
    DoesNotComply = 1,
    /// <summary>The result cannot be judged safely, so a person decides. Never a pass.</summary>
    NeedsReview = 2,
    /// <summary>A result is still missing.</summary>
    Pending = 3,
    /// <summary>Reported for information; not judged.</summary>
    Informational = 4,
}

/// <param name="LimitText">The limit as printed.</param>
/// <param name="Reason">Why, in words.</param>
/// <param name="Note">Something QC should notice although the result complies.</param>
public sealed record AcceptanceDecision(AcceptanceVerdict Verdict, string LimitText, string Reason, string? Note = null);
