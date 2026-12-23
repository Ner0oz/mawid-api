namespace Mawid.Domain;

/// <summary>A period when the doctor can't start or continue a visit. The end is exclusive.</summary>
public readonly record struct BusyPeriod(DateTimeOffset StartsAtUtc, DateTimeOffset EndsAtUtc)
{
    public bool Overlaps(DateTimeOffset startsAt, DateTimeOffset endsAt) => StartsAtUtc < endsAt && startsAt < EndsAtUtc;
}

/// <summary>The only place that turns working hours, time off and appointments into free start times.</summary>
public static class AvailabilityCalculator
{
    /// <param name="date">The day in Riyadh.</param>
    /// <param name="workingHours">The doctor's weekly hours. Other days are ignored.</param>
    /// <param name="busy">Time off and live appointments.</param>
    /// <returns>Start times in UTC, earliest first.</returns>
    public static IReadOnlyList<DateTimeOffset> GetStartTimes(
        DateOnly date,
        int durationMinutes,
        IEnumerable<WorkingHours> workingHours,
        IReadOnlyCollection<BusyPeriod> busy,
        DateTimeOffset now)
    {
        var duration = TimeSpan.FromMinutes(durationMinutes);
        var starts = new List<DateTimeOffset>();

        foreach (var shift in workingHours.Where(h => h.DayOfWeek == date.DayOfWeek).OrderBy(h => h.StartsAt))
        {
            var closesAt = RiyadhTime.ToUtc(date, shift.EndsAt);
            for (var start = RiyadhTime.ToUtc(date, shift.StartsAt); start + duration <= closesAt; start = start.AddMinutes(SlotGrid.Minutes))
            {
                if (start > now && !busy.Any(period => period.Overlaps(start, start + duration)))
                {
                    starts.Add(start);
                }
            }
        }

        return starts;
    }
}
