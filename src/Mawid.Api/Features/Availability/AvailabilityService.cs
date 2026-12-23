using Mawid.Domain;
using Mawid.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Mawid.Api.Features.Availability;

public sealed class AvailabilityService(MawidDbContext db, TimeProvider clock)
{
    public const int MaximumDaysAhead = 365;

    /// <summary>Finds an active service of an active doctor in an active clinic.</summary>
    public Task<Service?> FindServiceAsync(Guid doctorId, Guid serviceId, CancellationToken cancellationToken) =>
        db.Services.AsNoTracking().SingleOrDefaultAsync(
            s => s.Id == serviceId && s.DoctorId == doctorId && s.IsActive
                && db.Doctors.Any(d => d.Id == doctorId && d.IsActive && d.Clinic!.IsActive),
            cancellationToken);

    /// <summary>True from today in Riyadh up to a year ahead.</summary>
    public bool IsBookable(DateOnly date)
    {
        var today = RiyadhTime.DateOf(clock.GetUtcNow());
        return date >= today && date <= today.AddDays(MaximumDaysAhead);
    }

    /// <summary>Start times that are free right now.</summary>
    public async Task<IReadOnlyList<DateTimeOffset>> GetStartTimesAsync(Service service, DateOnly date, CancellationToken cancellationToken)
    {
        var (dayStart, dayEnd) = DayInUtc(date);
        var now = clock.GetUtcNow();
        var appointments = await db.Appointments
            .Where(a => a.DoctorId == service.DoctorId && a.StartsAtUtc < dayEnd && a.EndsAtUtc > dayStart)
            .Where(a => (a.Status == AppointmentStatus.Held && a.HoldExpiresAtUtc > now)
                || a.Status == AppointmentStatus.Confirmed || a.Status == AppointmentStatus.CheckedIn)
            .Select(a => new BusyPeriod(a.StartsAtUtc, a.EndsAtUtc))
            .ToListAsync(cancellationToken);

        return await CalculateAsync(service, date, appointments, cancellationToken);
    }

    /// <summary>
    /// Whether the doctor works at this time and the visit fits. Ignores appointments: the database decides those,
    /// because only it can settle two requests that arrive together.
    /// </summary>
    public async Task<bool> IsWorkingTimeAsync(Service service, DateTimeOffset startsAt, CancellationToken cancellationToken)
    {
        // Compare instants first: converting a date at the edge of the calendar would throw.
        var now = clock.GetUtcNow();
        if (startsAt <= now || startsAt > now.AddDays(MaximumDaysAhead))
        {
            return false;
        }

        return (await CalculateAsync(service, RiyadhTime.DateOf(startsAt), [], cancellationToken)).Contains(startsAt);
    }

    private async Task<IReadOnlyList<DateTimeOffset>> CalculateAsync(
        Service service, DateOnly date, List<BusyPeriod> appointments, CancellationToken cancellationToken)
    {
        var (dayStart, dayEnd) = DayInUtc(date);
        var workingHours = await db.WorkingHours.AsNoTracking()
            .Where(h => h.DoctorId == service.DoctorId && h.DayOfWeek == date.DayOfWeek)
            .ToListAsync(cancellationToken);
        var timeOff = await db.TimeOff
            .Where(t => t.DoctorId == service.DoctorId && t.StartsAtUtc < dayEnd && t.EndsAtUtc > dayStart)
            .Select(t => new BusyPeriod(t.StartsAtUtc, t.EndsAtUtc))
            .ToListAsync(cancellationToken);

        return AvailabilityCalculator.GetStartTimes(
            date, service.DurationMinutes, workingHours, [.. timeOff, .. appointments], clock.GetUtcNow());
    }

    private static (DateTimeOffset Start, DateTimeOffset End) DayInUtc(DateOnly date) =>
        (RiyadhTime.ToUtc(date, TimeOnly.MinValue), RiyadhTime.ToUtc(date.AddDays(1), TimeOnly.MinValue));
}
