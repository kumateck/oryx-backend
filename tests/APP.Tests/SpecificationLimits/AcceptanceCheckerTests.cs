using APP.Services.SpecificationLimits;
using DOMAIN.Entities.Forms;
using Xunit;
using static APP.Services.SpecificationLimits.AcceptanceVerdict;

namespace APP.Tests.SpecificationLimits;

/// <summary>Each acceptance rule at, inside and outside its limits, and every result that must be left to a person.</summary>
public class AcceptanceCheckerTests
{
    private static AcceptanceVerdict Check(AcceptanceRule rule, params string[] readings) =>
        AcceptanceChecker.Evaluate(rule, RecordedResult.Of(readings)).Verdict;

    private static AcceptanceRule Range(decimal min, decimal max, string unit = null, int? places = null) =>
        new() { Kind = AcceptanceRuleKind.Range, Minimum = min, Maximum = max, Unit = unit, DecimalPlaces = places };
    private static AcceptanceRule Maximum(decimal max, string unit = null, bool exclusive = false) =>
        new() { Kind = AcceptanceRuleKind.Maximum, Maximum = max, Unit = unit, MaximumExclusive = exclusive };
    private static AcceptanceRule Minimum(decimal min, string unit = null, bool exclusive = false) =>
        new() { Kind = AcceptanceRuleKind.Minimum, Minimum = min, Unit = unit, MinimumExclusive = exclusive };
    private static AcceptanceRule Target(decimal target, decimal tolerance, bool percent, string unit) =>
        new() { Kind = AcceptanceRuleKind.Target, Target = target, Tolerance = tolerance, ToleranceIsPercent = percent, Unit = unit };
    private static AcceptanceRule Count(decimal stated, decimal? maximum, string unit = "cfu/ml") =>
        new() { Kind = AcceptanceRuleKind.MicrobialCount, StatedLimit = stated, MaximumAcceptable = maximum, Unit = unit };

    [Theory]
    [InlineData("95.0", Complies)]
    [InlineData("110.0", Complies)]
    [InlineData("98.6%", Complies)]
    [InlineData("94.9", DoesNotComply)]
    [InlineData("120", DoesNotComply)]
    [InlineData("96 to 99%", Complies)]
    [InlineData("94 to 96%", NeedsReview)]
    [InlineData(">100", NeedsReview)]
    [InlineData("<95", DoesNotComply)]
    public void Range_includes_both_limits(string result, AcceptanceVerdict expected) => Assert.Equal(expected, Check(Range(95, 110, "%"), result));

    [Theory]
    [InlineData("0.1", Complies)]
    [InlineData("-0.2°", Complies)]
    [InlineData("+0.2o", Complies)]
    [InlineData("−0.3", DoesNotComply)]
    [InlineData("<0.1", NeedsReview)] // an angle can be below zero, so this could be under the lower limit
    public void Range_may_cross_zero(string result, AcceptanceVerdict expected) => Assert.Equal(expected, Check(Range(-0.2m, 0.2m, "°"), result));

    [Fact]
    public void A_result_on_the_limit_follows_the_rule()
    {
        Assert.Equal(Complies, Check(Maximum(0.2m, "%"), "0.2"));
        Assert.Equal(DoesNotComply, Check(Maximum(0.2m, "%", exclusive: true), "0.2"));
        Assert.Equal(Complies, Check(Maximum(0.2m, "%", exclusive: true), "<0.2"));
        Assert.Equal(NeedsReview, Check(Maximum(0.2m, "%", exclusive: true), "≤0.2"));
        Assert.Equal(Complies, Check(Minimum(3, "kg/cm²"), "3.0 kg/cm2"));
        Assert.Equal(DoesNotComply, Check(Minimum(3, "kg/cm²", exclusive: true), "3.0"));
        Assert.Equal(DoesNotComply, Check(Minimum(85, "%"), "<85"));
    }

    [Fact]
    public void Results_are_rounded_only_when_the_rule_says_so()
    {
        Assert.Equal(DoesNotComply, Check(Range(95, 105, "%"), "94.996"));
        Assert.Equal(Complies, Check(Range(95, 105, "%", places: 2), "94.996"));
        Assert.Equal(DoesNotComply, Check(Range(95, 105, "%", places: 3), "94.996"));
    }

    [Theory]
    [InlineData("807.5", Complies)]
    [InlineData("892.5 mg", Complies)]
    [InlineData("0.85 g", Complies)]
    [InlineData("807.4", DoesNotComply)]
    [InlineData("0.9 g", DoesNotComply)]
    [InlineData("850 ml", NeedsReview)]
    public void Target_with_a_percentage_tolerance(string result, AcceptanceVerdict expected) => Assert.Equal(expected, Check(Target(850, 5, true, "mg"), result));

    [Fact]
    public void Target_with_an_amount_or_no_tolerance()
    {
        Assert.Equal(Complies, Check(Target(34, 1, false, "°C"), "33 ºC"));
        Assert.Equal(DoesNotComply, Check(Target(34, 1, false, "°C"), "35.1"));
        Assert.Equal(Complies, Check(Target(34, 0, false, "°C"), "34.0oC"));
        // "About 34 °C" without a tolerance is not a finished limit.
        Assert.Equal(NeedsReview, Check(new AcceptanceRule { Kind = AcceptanceRuleKind.Target, Target = 34, Unit = "°C" }, "34"));
    }

    [Fact]
    public void Deviation_compares_every_unit_with_the_average()
    {
        var rule = new AcceptanceRule { Kind = AcceptanceRuleKind.DeviationFromAverage, Tolerance = 7.5m, ToleranceIsPercent = true, RequiredReadings = 3 };
        Assert.Equal(Complies, Check(rule, "500 mg", "510 mg", "0.495 g"));
        Assert.Equal(Complies, Check(rule, "92.5", "100", "107.5")); // exactly on the limit
        Assert.Equal(DoesNotComply, Check(rule, "92.4", "100", "107.6"));
        Assert.Equal(Pending, Check(rule, "500", "510"));
        Assert.Equal(Pending, Check(rule, "500", "510", ""));
        Assert.Equal(NeedsReview, Check(rule, "500", "510", "<500"));
        Assert.Equal(NeedsReview, Check(rule, "0", "0", "0"));
        Assert.Contains("reading 1, 3", AcceptanceChecker.Evaluate(rule, RecordedResult.Of("90", "100", "110")).Reason);
        // The average of 1, 1 and 2 repeats, and the last unit is exactly 50% above it.
        Assert.Equal(Complies, Check(rule with { Tolerance = 50 }, "1", "1", "2"));
        Assert.Equal(DoesNotComply, Check(rule with { ToleranceIsPercent = false, Tolerance = 5, Unit = "mg" }, "90", "100", "110"));
    }

    [Fact]
    public void Each_unit_must_pass_even_when_the_average_does()
    {
        var rule = new AcceptanceRule { Kind = AcceptanceRuleKind.EachUnit, Minimum = 90, Maximum = 110, Unit = "mg", RequiredReadings = 3 };
        Assert.Equal(Complies, Check(rule, "90", "100", "110"));
        var failed = AcceptanceChecker.Evaluate(rule, RecordedResult.Of("98", "90", "112"));
        Assert.Equal(DoesNotComply, failed.Verdict);
        Assert.Contains("Reading 3", failed.Reason);
        Assert.Equal(Pending, Check(rule, "98", "101"));
    }

    [Fact]
    public void Total_adds_the_results()
    {
        var rule = new AcceptanceRule { Kind = AcceptanceRuleKind.Total, Maximum = 1, Unit = "%" };
        Assert.Equal(Complies, Check(rule, "0.3", "0.3", "0.4"));
        Assert.Equal(DoesNotComply, Check(rule, "0.4", "0.4", "0.3"));
        Assert.Equal(Complies, Check(rule, "0.3", "<0.1"));
        Assert.Equal(NeedsReview, Check(rule, "0.95", "<0.1"));
        Assert.Equal(DoesNotComply, Check(rule, "1.1", "<0.1"));
        Assert.Equal(NeedsReview, Check(rule, "0.3", "Not detected"));
    }

    [Theory]
    [InlineData("Absent", Complies)]
    [InlineData("Not detected", Complies)]
    [InlineData("Absence of Escherichia coli in 1 ml", Complies)]
    [InlineData("Absent in 10 ml", Complies)]
    [InlineData("Absent in 0.5 ml", NeedsReview)]
    [InlineData("Absence of Salmonella", NeedsReview)]
    [InlineData("Present", DoesNotComply)]
    [InlineData("Detected", DoesNotComply)]
    [InlineData("0", NeedsReview)]
    [InlineData("<10", NeedsReview)]
    [InlineData("Absent, retest present", NeedsReview)]
    public void Absence_of_an_organism(string result, AcceptanceVerdict expected) => Assert.Equal(expected, Check(
        new() { Kind = AcceptanceRuleKind.Presence, Organism = "Escherichia coli", Quantity = 1, QuantityUnit = "ml" }, result));

    [Fact]
    public void Presence_can_be_the_requirement()
    {
        var rule = new AcceptanceRule { Kind = AcceptanceRuleKind.Presence, MustBePresent = true };
        Assert.Equal(Complies, Check(rule, "Present"));
        Assert.Equal(DoesNotComply, Check(rule, "Not detected"));
    }

    [Theory]
    [InlineData("off white", Complies)]
    [InlineData("WHITE.", Complies)]
    [InlineData("Yellow", DoesNotComply)]
    [InlineData("Cream", NeedsReview)]
    [InlineData("Not white", NeedsReview)]
    public void Expected_answer_from_a_list(string result, AcceptanceVerdict expected) => Assert.Equal(expected, Check(
        new() { Kind = AcceptanceRuleKind.ExpectedAnswer, ExpectedAnswers = ["White", "Off-white"], FailingAnswers = ["Yellow"] }, result));

    [Fact]
    public void Signs_in_an_answer_are_kept() => Assert.Equal(DoesNotComply, Check(
        new() { Kind = AcceptanceRuleKind.ExpectedAnswer, ExpectedAnswers = ["+ve"], FailingAnswers = ["-ve"] }, "-ve"));

    [Fact]
    public void Descriptive_needs_a_decision_and_who_made_it()
    {
        var rule = new AcceptanceRule { Kind = AcceptanceRuleKind.Descriptive };
        AcceptanceVerdict Decided(bool? complies, string by) => AcceptanceChecker.Evaluate(rule, new RecordedResult(["Soluble"], complies, by)).Verdict;
        Assert.Equal(Complies, Decided(true, "Ama Mensah"));
        Assert.Equal(DoesNotComply, Decided(false, "Ama Mensah"));
        Assert.Equal(NeedsReview, Decided(true, " "));
        Assert.Equal(NeedsReview, Decided(null, "Ama Mensah"));
    }

    /// <summary>The counts of the reported certificate, and the results around them.</summary>
    [Theory]
    [InlineData("<10", Complies, false)]
    [InlineData("100", Complies, false)]
    [InlineData("150 cfu/ml", Complies, true)]
    [InlineData("<150", Complies, true)]
    [InlineData("200", Complies, true)]
    [InlineData("201", DoesNotComply, false)]
    [InlineData(">200", DoesNotComply, false)]
    [InlineData("<250", NeedsReview, false)]
    [InlineData("TNTC", DoesNotComply, false)]
    [InlineData("Too numerous to count", DoesNotComply, false)]
    [InlineData("2.1 x 10^2", DoesNotComply, false)]
    [InlineData("10² cfu", Complies, false)]
    [InlineData("10 cfu/g", NeedsReview, false)]
    [InlineData("-5", NeedsReview, false)]
    public void Microbial_count_uses_the_maximum_acceptable_count(string result, AcceptanceVerdict expected, bool noted)
    {
        var decision = AcceptanceChecker.Evaluate(Count(100, 200), RecordedResult.Of(result));
        Assert.Equal(expected, decision.Verdict);
        Assert.Equal(noted, decision.Note is not null);
    }

    [Fact]
    public void A_maximum_acceptable_count_is_never_assumed()
    {
        Assert.Equal(Complies, Check(Count(100, null), "100"));
        Assert.Equal(NeedsReview, Check(Count(100, null), "150"));
    }

    [Theory]
    [InlineData("not done")]
    [InlineData("98.5 (retest 80)")]
    [InlineData("0,5")]
    [InlineData("98.5 98.7")]
    [InlineData("99999999999999999999999999999999")]
    public void A_result_that_is_not_one_number_is_left_to_a_person(string result) => Assert.Equal(NeedsReview, Check(Range(0, 200, "%"), result));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void A_missing_result_is_pending(string result) => Assert.Equal(Pending, Check(Maximum(1), result));

    [Fact]
    public void No_readings_are_pending() => Assert.Equal(Pending, Check(Maximum(1)));

    [Fact]
    public void Percentages_on_different_bases_are_not_compared()
    {
        Assert.Equal(Complies, Check(Range(95, 105, "% of label claim"), "98.5%"));
        Assert.Equal(NeedsReview, Check(Range(95, 105, "% of label claim"), "98.5% w/w"));
        Assert.Equal(NeedsReview, Check(Range(5, 7), "6%"));
    }

    [Fact]
    public void Several_rules_must_all_be_met()
    {
        AcceptanceVerdict All(params (AcceptanceRule Rule, string Result)[] checks) =>
            AcceptanceChecker.Combine(checks.Select(item => AcceptanceChecker.Evaluate(item.Rule, RecordedResult.Of(item.Result))).ToList());
        var information = Maximum(1) with { InformationOnly = true };
        Assert.Equal(Complies, All((Minimum(50, "%"), "55"), (Minimum(70, "%"), "72")));
        Assert.Equal(DoesNotComply, All((Minimum(50, "%"), ""), (Minimum(70, "%"), "60")));
        Assert.Equal(NeedsReview, All((Minimum(50, "%"), "55"), (Minimum(70, "%"), "unclear")));
        Assert.Equal(Pending, All((Minimum(50, "%"), "55"), (Minimum(70, "%"), "")));
        Assert.Equal(Complies, All((Minimum(50, "%"), "55"), (information, "9")));
        Assert.Equal(Informational, All((information, "9")));
        Assert.Equal(NeedsReview, AcceptanceChecker.Combine([]));
    }

    public static TheoryData<AcceptanceRule> Unfinished => new()
    {
        new AcceptanceRule { Kind = AcceptanceRuleKind.Range, Minimum = 1 },
        Range(5, 1),
        new AcceptanceRule { Kind = AcceptanceRuleKind.Maximum },
        new AcceptanceRule { Kind = AcceptanceRuleKind.Minimum },
        Target(5, -1, false, null),
        new AcceptanceRule { Kind = AcceptanceRuleKind.DeviationFromAverage, Tolerance = 5, RequiredReadings = 1 },
        new AcceptanceRule { Kind = AcceptanceRuleKind.EachUnit, Maximum = 5 },
        new AcceptanceRule { Kind = AcceptanceRuleKind.Total },
        new AcceptanceRule { Kind = AcceptanceRuleKind.Presence, Quantity = 1 },
        new AcceptanceRule { Kind = AcceptanceRuleKind.ExpectedAnswer },
        new AcceptanceRule { Kind = AcceptanceRuleKind.ExpectedAnswer, ExpectedAnswers = ["White"], FailingAnswers = ["white"] },
        Count(100, 50),
        Count(100, 200, "mg"),
        new AcceptanceRule { Kind = (AcceptanceRuleKind)99 },
    };

    [Theory]
    [MemberData(nameof(Unfinished))]
    public void An_unfinished_limit_is_refused_and_never_passes_a_result(AcceptanceRule rule)
    {
        Assert.True(AcceptanceRuleValidation.Validate(rule).IsFailure);
        Assert.Equal(NeedsReview, Check(rule, "1"));
    }

    [Fact]
    public void Limits_print_as_a_specification_states_them()
    {
        Assert.Equal("95% to 110%", AcceptanceRuleText.Describe(Range(95.0m, 110, "%")));
        Assert.Equal("NMT 0.2%", AcceptanceRuleText.Describe(Maximum(0.2m, "%")));
        Assert.Equal("Less than 0.2%", AcceptanceRuleText.Describe(Maximum(0.2m, "%", exclusive: true)));
        Assert.Equal("NLT 3 kg/cm²", AcceptanceRuleText.Describe(Minimum(3, "kg/cm²")));
        Assert.Equal("850 mg ± 5%", AcceptanceRuleText.Describe(Target(850, 5, true, "mg")));
        Assert.Equal("Absence of Escherichia coli in 1 ml", AcceptanceRuleText.Describe(new() { Kind = AcceptanceRuleKind.Presence, Organism = "Escherichia coli", Quantity = 1, QuantityUnit = "ml" }));
        Assert.Equal("100 cfu/ml (Maximum acceptable count = 200 cfu/ml)", AcceptanceRuleText.Describe(Count(100, 200)));
    }
}
