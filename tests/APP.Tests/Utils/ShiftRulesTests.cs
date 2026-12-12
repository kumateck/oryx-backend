using APP.Services.Shifts;
using DOMAIN.Entities.ShiftAssignments;
using DOMAIN.Entities.ShiftTypes;
using Xunit;

namespace APP.Tests.Utils;

public class ShiftRulesTests
{
    private static readonly DateTime Monday = new(2099, 1, 5, 0, 0, 0, DateTimeKind.Utc);
    private static readonly WorkingHoursPolicy Act651 = Policy(8, 40, 12, 48);

    private static WorkingHoursPolicy Policy(decimal day, decimal week, decimal dailyRest, decimal weeklyRest, DateTime? from = null, DateTime? to = null) => new()
    {
        Id = Guid.NewGuid(), MaxHoursPerDay = day, MaxHoursPerWeek = week, MinDailyRestHours = dailyRest, MinWeeklyRestHours = weeklyRest,
        EffectiveFrom = from ?? new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), EffectiveTo = to,
    };

    private static RosteredShift Shift(int day, int start, int end) => new(Monday.AddDays(day), new TimeOnly(start, 0), new TimeOnly(end, 0));
    private static RosteredShift[] Shifts(IEnumerable<int> days, int start, int end) => days.Select(day => Shift(day, start, end)).ToArray();
    private static IEnumerable<int> WeekDays(int weeks) => Enumerable.Range(0, weeks * 7).Where(day => day % 7 < 5);

    [Theory]
    [InlineData(6, 14)]
    [InlineData(14, 22)]
    [InlineData(22, 6)]
    public void Monday_to_Friday_passes_for_a_week_and_for_four(int start, int end)
    {
        Assert.Null(ShiftRules.Problem([], Shifts(WeekDays(1), start, end), [Act651]));
        Assert.Null(ShiftRules.Problem([], Shifts(WeekDays(4), start, end), [Act651]));
    }

    [Fact]
    public void The_days_being_planned_count_towards_the_weekly_limit()
    {
        Assert.Contains("weekly limit of 40", ShiftRules.Problem([], Shifts(Enumerable.Range(0, 7), 6, 14), [Act651]));
        Assert.Contains("weekly limit", ShiftRules.Problem(Shifts([0, 1, 2], 6, 14), Shifts([3, 4, 5], 6, 14), [Act651]));
    }

    [Fact]
    public void A_shift_longer_than_the_daily_limit_is_refused() =>
        Assert.Contains("daily limit of 8", ShiftRules.Problem([], [Shift(0, 6, 18)], [Act651]));

    [Fact]
    public void Two_shifts_in_a_day_are_added_together() =>
        Assert.Contains("12 hours on", ShiftRules.Problem([Shift(0, 6, 12)], [Shift(0, 14, 20)], [Policy(8, 40, 0, 0)]));

    [Fact]
    public void Work_split_across_two_weeks_still_needs_a_weekly_rest()
    {
        // Wednesday to Sunday, then Monday to Friday: 40 hours in each week, but ten days in a row.
        var days = Enumerable.Range(2, 10);
        Assert.Contains("No 48-hour rest", ShiftRules.Problem([], Shifts(days, 6, 14), [Act651]));
        Assert.Contains("No 48-hour rest", ShiftRules.Problem(Shifts(days.Take(5), 6, 14), Shifts(days.Skip(5), 6, 14), [Act651]));
    }

    [Fact]
    public void Daily_rest_is_measured_across_midnight_and_both_ways()
    {
        Assert.Contains("12 hours' rest", ShiftRules.Problem([Shift(0, 22, 6)], [Shift(1, 14, 22)], [Act651]));
        Assert.Contains("12 hours' rest", ShiftRules.Problem([Shift(1, 6, 14)], [Shift(0, 14, 22)], [Act651]));
        Assert.Null(ShiftRules.Problem([Shift(0, 22, 6)], [Shift(1, 18, 23)], [Act651]));
    }

    [Fact]
    public void Overlaps_are_refused_even_without_a_policy()
    {
        Assert.Contains("Already on a shift", ShiftRules.Problem([Shift(1, 4, 12)], [Shift(0, 22, 6)], []));
        Assert.Contains("Already on a shift", ShiftRules.Problem([Shift(0, 6, 14)], [Shift(0, 6, 14)], []));
        Assert.Null(ShiftRules.Problem([Shift(0, 6, 14)], [Shift(0, 14, 22)], []));
    }

    [Fact]
    public void Each_day_uses_the_policy_in_force_on_it()
    {
        var change = Monday.AddDays(7);
        var policies = new[] { Policy(8, 40, 12, 48, to: change), Policy(12, 60, 11, 24, from: change) };
        Assert.Contains("daily limit of 8", ShiftRules.Problem([], [Shift(0, 6, 18)], policies));
        Assert.Null(ShiftRules.Problem([], [Shift(7, 6, 18)], policies));
    }

    [Fact]
    public void Trouble_already_on_the_roster_does_not_block_a_shift_far_from_it() =>
        Assert.Null(ShiftRules.Problem(Shifts(Enumerable.Range(0, 7), 6, 14), [Shift(14, 6, 14)], [Act651]));

    [Fact]
    public void An_unpaid_break_is_not_counted_as_work_but_still_delays_the_rest()
    {
        RosteredShift Office(int day, int breakMinutes) => new(Monday.AddDays(day), new TimeOnly(8, 0), new TimeOnly(17, 0), breakMinutes);
        Assert.Null(ShiftRules.Problem([], WeekDays(4).Select(day => Office(day, 60)).ToArray(), [Act651]));
        Assert.Contains("daily limit", ShiftRules.Problem([], [Office(0, 0)], [Act651]));
        Assert.Contains("12 hours' rest", ShiftRules.Problem([Office(0, 60)], [Shift(1, 4, 12)], [Act651]));
    }

    [Fact]
    public void Weekly_hours_are_averaged_over_the_weeks_the_policy_allows()
    {
        // Six days, then four: 48 and 32 hours.
        int[] uneven = [0, 1, 2, 3, 4, 5, 9, 10, 11, 12];
        var averaged = Policy(8, 40, 12, 0);
        Assert.Contains("weekly limit", ShiftRules.Problem([], Shifts(uneven, 6, 14), [averaged]));
        averaged.AveragingWeeks = 2;
        Assert.Null(ShiftRules.Problem([], Shifts(uneven, 6, 14), [averaged]));
        Assert.Contains("over the 2 weeks", ShiftRules.Problem(Shifts(uneven, 6, 14), [Shift(7, 6, 14)], [averaged]));
        // A heavy week counts with the one on either side, not only within fixed blocks.
        Assert.Contains("over the 2 weeks", ShiftRules.Problem(Shifts([7, 8, 9, 10, 11, 12], 6, 14), Shifts([14, 15, 16, 17, 18], 6, 14), [averaged]));
    }

    [Fact]
    public void A_pattern_warns_about_long_runs_of_nights_and_turning_backwards()
    {
        ShiftType Type(int start, int end) => new() { StartTime = new TimeOnly(start, 0), EndTime = new TimeOnly(end, 0), ApplicableDays = [] };
        var (morning, afternoon, night) = (Type(6, 14), Type(14, 22), Type(22, 6));
        Assert.Empty(ShiftPatternRules.Warnings([morning, morning, afternoon, afternoon, night, night, null, null]));
        Assert.Contains("backwards", Assert.Single(ShiftPatternRules.Warnings([night, afternoon, morning, null])));
        Assert.Empty(ShiftPatternRules.Warnings([morning, night, null, null]));
        // The run carries on from the end of the cycle to its start.
        Assert.Contains("4 night shifts", Assert.Single(ShiftPatternRules.Warnings([night, night, null, null, night, night])));
        Assert.False(ShiftPatternRules.IsNight(Type(4, 12)));
        Assert.True(ShiftPatternRules.IsNight(Type(19, 7)));
    }

    [Fact]
    public void A_crew_keeps_its_place_in_the_pattern_before_and_after_the_start_date()
    {
        var (morning, night) = (new ShiftType(), new ShiftType());
        ShiftType[] cycle = [morning, night, null!];
        Assert.Same(morning, ShiftPatternRules.On(cycle, Monday, 1, Monday));
        Assert.Same(night, ShiftPatternRules.On(cycle, Monday, 2, Monday.AddDays(30)));
        Assert.Null(ShiftPatternRules.On(cycle, Monday, 1, Monday.AddDays(-1)));
    }
}
