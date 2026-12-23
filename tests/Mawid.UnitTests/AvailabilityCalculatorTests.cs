using Mawid.Domain;
using Shouldly;
using Xunit;

namespace Mawid.UnitTests;

public class AvailabilityCalculatorTests
{
    private static readonly DateOnly Sunday = new(2027, 1, 17);
    private static readonly DateTimeOffset DayBefore = Riyadh(9, 0).AddDays(-1);

    [Fact]
    public void Starts_are_every_15_minutes_and_the_last_visit_ends_at_closing()
    {
        var starts = Calculate(30, [Shift(9, 0, 10, 30)]);

        starts.ShouldBe([Riyadh(9, 0), Riyadh(9, 15), Riyadh(9, 30), Riyadh(9, 45), Riyadh(10, 0)]);
    }

    [Fact]
    public void Visits_do_not_run_into_the_lunch_break()
    {
        var starts = Calculate(30, [Shift(13, 0, 14, 0), Shift(11, 0, 12, 0)]);

        starts.ShouldBe([Riyadh(11, 0), Riyadh(11, 15), Riyadh(11, 30), Riyadh(13, 0), Riyadh(13, 15), Riyadh(13, 30)]);
    }

    [Fact]
    public void Service_longer_than_the_shift_has_no_starts() =>
        Calculate(45, [Shift(9, 0, 9, 30)]).ShouldBeEmpty();

    [Fact]
    public void Day_without_working_hours_has_no_starts() =>
        Calculate(15, [Shift(9, 0, 17, 0, DayOfWeek.Monday)]).ShouldBeEmpty();

    [Fact]
    public void Busy_period_blocks_every_visit_that_touches_it_but_not_back_to_back_ones()
    {
        var starts = Calculate(30, [Shift(9, 0, 11, 0)], [new BusyPeriod(Riyadh(9, 30), Riyadh(10, 0))]);

        starts.ShouldBe([Riyadh(9, 0), Riyadh(10, 0), Riyadh(10, 15), Riyadh(10, 30)]);
    }

    [Fact]
    public void Time_off_over_several_days_blocks_the_whole_day() =>
        Calculate(15, [Shift(9, 0, 17, 0)], [new BusyPeriod(Riyadh(0, 0).AddDays(-2), Riyadh(0, 0).AddDays(3))]).ShouldBeEmpty();

    [Fact]
    public void Past_and_current_times_are_not_offered()
    {
        var starts = AvailabilityCalculator.GetStartTimes(Sunday, 15, [Shift(9, 0, 10, 0)], [], now: Riyadh(9, 15));

        starts.ShouldBe([Riyadh(9, 30), Riyadh(9, 45)]);
    }

    [Fact]
    public void Shift_after_midnight_in_riyadh_falls_on_the_previous_utc_day()
    {
        var start = Calculate(15, [Shift(1, 0, 1, 15)]).ShouldHaveSingleItem();

        start.ShouldBe(new DateTimeOffset(2027, 1, 16, 22, 0, 0, TimeSpan.Zero));
        start.Offset.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    public void Riyadh_date_changes_at_21_utc()
    {
        RiyadhTime.DateOf(new DateTimeOffset(2027, 1, 16, 20, 59, 0, TimeSpan.Zero)).ShouldBe(Sunday.AddDays(-1));
        RiyadhTime.DateOf(new DateTimeOffset(2027, 1, 16, 21, 0, 0, TimeSpan.Zero)).ShouldBe(Sunday);
    }

    private static IReadOnlyList<DateTimeOffset> Calculate(int minutes, WorkingHours[] hours, BusyPeriod[]? busy = null) =>
        AvailabilityCalculator.GetStartTimes(Sunday, minutes, hours, busy ?? [], DayBefore);

    private static WorkingHours Shift(int fromHour, int fromMinute, int toHour, int toMinute, DayOfWeek day = DayOfWeek.Sunday) =>
        new() { DayOfWeek = day, StartsAt = new TimeOnly(fromHour, fromMinute), EndsAt = new TimeOnly(toHour, toMinute) };

    private static DateTimeOffset Riyadh(int hour, int minute) => new(2027, 1, 17, hour, minute, 0, TimeSpan.FromHours(3));
}
