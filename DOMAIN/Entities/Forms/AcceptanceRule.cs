using System.ComponentModel.DataAnnotations;

#nullable enable
namespace DOMAIN.Entities.Forms;

/// <summary>How a test's result is judged against its specification.</summary>
public enum AcceptanceRuleKind
{
    /// <summary>Between two limits: "95.0% to 110.0%".</summary>
    Range = 0,
    /// <summary>Not above a limit: "NMT 0.2%".</summary>
    Maximum = 1,
    /// <summary>Not below a limit: "NLT 3.0 kg/cm²".</summary>
    Minimum = 2,
    /// <summary>Close enough to a target: "850 mg ± 5%".</summary>
    Target = 3,
    /// <summary>Every unit close enough to the average of all units: "± 7.5% of the average".</summary>
    DeviationFromAverage = 4,
    /// <summary>Every unit within the limits, not only the average.</summary>
    EachUnit = 5,
    /// <summary>The sum of the results within the limits: "Total impurities NMT 1.0%".</summary>
    Total = 6,
    /// <summary>Something found or not found: "Absence of Escherichia coli in 1 g".</summary>
    Presence = 7,
    /// <summary>One of the approved answers: "White or off-white".</summary>
    ExpectedAnswer = 8,
    /// <summary>Wording only a person can judge; the analyst's recorded decision stands.</summary>
    Descriptive = 9,
    /// <summary>A count with its maximum acceptable count: "100 cfu/ml (Maximum acceptable count = 200 cfu/ml)".</summary>
    MicrobialCount = 10,
}

/// <summary>
/// One acceptance rule of a test. A test can have several, and all must be met. Only the settings its kind uses are read.
/// </summary>
public sealed record AcceptanceRule
{
    public required AcceptanceRuleKind Kind { get; init; }

    public decimal? Minimum { get; init; }
    public decimal? Maximum { get; init; }
    /// <summary>A result exactly on the minimum fails ("more than" instead of "not less than").</summary>
    public bool MinimumExclusive { get; init; }
    /// <summary>A result exactly on the maximum fails ("less than" instead of "not more than").</summary>
    public bool MaximumExclusive { get; init; }

    public decimal? Target { get; init; }
    public decimal? Tolerance { get; init; }
    /// <summary>The tolerance is a percentage of the target or average, not an amount in the unit.</summary>
    public bool ToleranceIsPercent { get; init; }

    /// <summary>The unit the limits are stated in. A result without a unit is taken to be in it.</summary>
    [StringLength(40)] public string? Unit { get; init; }
    /// <summary>Decimal places a result is rounded to before it is compared. Null compares it as recorded.</summary>
    public int? DecimalPlaces { get; init; }
    /// <summary>How many readings the test needs before it can be judged.</summary>
    public int? RequiredReadings { get; init; }

    public bool MustBePresent { get; init; }
    [StringLength(100)] public string? Organism { get; init; }
    public decimal? Quantity { get; init; }
    [StringLength(20)] public string? QuantityUnit { get; init; }

    public IReadOnlyList<string> ExpectedAnswers { get; init; } = [];
    /// <summary>Answers known to fail, such as "Negative". An answer in neither list is left to a person.</summary>
    public IReadOnlyList<string> FailingAnswers { get; init; } = [];

    /// <summary>The count the specification states.</summary>
    public decimal? StatedLimit { get; init; }
    /// <summary>The count that is still accepted. Never assumed when the specification does not give it.</summary>
    public decimal? MaximumAcceptable { get; init; }

    /// <summary>The result is reported but not judged.</summary>
    public bool InformationOnly { get; init; }
}

/// <summary>Where a limit comes from.</summary>
public enum LimitSource
{
    BritishPharmacopoeia = 0,
    UnitedStatesPharmacopeia = 1,
    EuropeanPharmacopoeia = 2,
    InternationalPharmacopoeia = 3,
    InHouse = 4,
    Other = 5,
}

/// <summary>The testing a limit applies to.</summary>
public enum LimitStage
{
    Release = 0,
    ShelfLife = 1,
    InProcess = 2,
}

/// <summary>One acceptance limit of a template's test: the question whose answer it checks, the rule, and where it comes from.</summary>
public record FormSectionLimit
{
    [Required] public Guid FormFieldId { get; init; }
    [Required] public required AcceptanceRule Rule { get; init; }
    public LimitStage AppliesTo { get; init; }
    public LimitSource? Source { get; init; }
    /// <summary>The edition of the source, such as "2026".</summary>
    [StringLength(50)] public string? Edition { get; init; }
    [StringLength(200)] public string? Monograph { get; init; }
}
