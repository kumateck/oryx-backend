using APP.Services.Attendance;
using DOMAIN.Entities.AttendanceRecords;
using Xunit;

namespace APP.Tests.Utils;

public sealed class AttendanceRulesTests
{
    private static readonly DateTime Monday = new(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc);
    private static DateTime At(int day, int hour, int minute = 0) => Monday.AddDays(day).AddHours(hour).AddMinutes(minute);
    private static Punch In(int day, int hour, int minute = 0) => new(At(day, hour, minute), WorkState.CheckIn);
    private static Punch Out(int day, int hour, int minute = 0) => new(At(day, hour, minute), WorkState.CheckOut);
    private static PlannedShift Day(int day) => new(Monday.AddDays(day), "Morning", new TimeOnly(7, 0), new TimeOnly(15, 0));
    private static PlannedShift Night(int day) => new(Monday.AddDays(day), "Night", new TimeOnly(19, 0), new TimeOnly(7, 0));

    [Fact]
    public void A_night_shift_stays_on_the_day_it_started()
    {
        var worked = Assert.Single(AttendanceRules.Match([In(0, 18, 50), Out(1, 7, 5)], [Night(0)]));
        Assert.Equal(Monday, worked.Date);
        Assert.Equal(12.25, worked.Hours, 3);
        Assert.Equal((0, 0, 10, 5), (worked.LateMinutes, worked.EarlyMinutes, worked.MinutesBefore, worked.MinutesAfter));
    }

    [Fact]
    public void Nights_in_a_row_are_each_paired_with_their_own_morning()
    {
        var worked = AttendanceRules.Match([In(0, 19), Out(1, 7), In(1, 19, 20), Out(2, 6, 30)], [Night(0), Night(1)]);
        Assert.Equal(12, worked[0].Hours, 3);
        Assert.Equal(11 + 10 / 60d, worked[1].Hours, 3);
        Assert.Equal((20, 30), (worked[1].LateMinutes, worked[1].EarlyMinutes));
    }

    [Fact]
    public void A_clocked_break_is_not_worked_time_and_keeps_one_shift()
    {
        var worked = Assert.Single(AttendanceRules.Match([In(0, 7), Out(0, 11), In(0, 12), Out(0, 15)], [Day(0)]));
        Assert.Equal(7, worked.Hours);
        Assert.Equal((At(0, 7), At(0, 15)), (worked.ClockIn, worked.ClockOut));
        Assert.False(worked.MissingIn || worked.MissingOut);
    }

    [Fact]
    public void Pressing_twice_is_one_clock_in()
    {
        var worked = Assert.Single(AttendanceRules.Match([In(0, 7), In(0, 7, 2), Out(0, 15), Out(0, 15, 1)], [Day(0)]));
        Assert.Equal(8, worked.Hours);
    }

    [Fact]
    public void A_missing_clock_out_does_not_take_the_next_days_clock_out()
    {
        var worked = AttendanceRules.Match([In(0, 7), In(1, 7), Out(1, 15)], [Day(0), Day(1)]);
        Assert.True(worked[0].MissingOut);
        Assert.Equal(0, worked[0].Hours);
        Assert.Equal(8, worked[1].Hours);
    }

    [Fact]
    public void A_lone_clock_out_the_next_morning_belongs_to_the_night_shift()
    {
        var worked = Assert.Single(AttendanceRules.Match([Out(1, 7)], [Night(0)]));
        Assert.Equal(Monday, worked.Date);
        Assert.True(worked.MissingIn);
    }

    [Fact]
    public void Work_without_a_shift_is_kept_on_the_day_it_started()
    {
        var worked = AttendanceRules.Match([In(0, 20), Out(1, 0, 30), In(1, 1), Out(1, 5)], []);
        Assert.Equal((Monday, 8.5), (Assert.Single(worked).Date, worked[0].Hours));
        Assert.Null(worked[0].Shift);
    }

    [Fact]
    public void A_planned_shift_nobody_worked_is_still_listed() =>
        Assert.Empty(Assert.Single(AttendanceRules.Match([], [Day(0), Day(0)])).Spells);

    [Fact]
    public void An_unpaid_break_is_taken_off_once_however_it_was_clocked()
    {
        var office = new PlannedShift(Monday, "Office", new TimeOnly(8, 0), new TimeOnly(17, 0), 60);
        double Worked(params (int Hour, int Minute, WorkState State)[] punches) =>
            AttendanceRules.Match(punches.Select(punch => new Punch(At(0, punch.Hour, punch.Minute), punch.State)), [office]).Single().Hours;

        Assert.Equal(8, office.Hours);
        Assert.Equal(8, Worked((8, 0, WorkState.CheckIn), (17, 0, WorkState.CheckOut)), 3);
        Assert.Equal(8, Worked((8, 0, WorkState.CheckIn), (12, 0, WorkState.CheckOut), (13, 0, WorkState.CheckIn), (17, 0, WorkState.CheckOut)), 3);
        Assert.Equal(8, Worked((8, 0, WorkState.CheckIn), (12, 0, WorkState.CheckOut), (12, 30, WorkState.CheckIn), (17, 0, WorkState.CheckOut)), 3);
        Assert.Equal(4, Worked((8, 0, WorkState.CheckIn), (12, 0, WorkState.CheckOut)), 3);
    }
}
