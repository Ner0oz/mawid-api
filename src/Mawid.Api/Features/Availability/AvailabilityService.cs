using Mawid.Domain;
using Mawid.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Mawid.Api.Features.Availability;

public sealed class AvailabilityService(MawidDbContext db, TimeProvider clock)
{
    /// <summary>Finds an active service of an active doctor in an active clinic.</summary>
    public Task<Service?> FindServiceAsync(Guid doctorId, Guid serviceId, CancellationToken cancellationToken) =>
        db.Services.AsNoTracking().SingleOrDefaultAsync(
            s => s.Id == serviceId && s.DoctorId == doctorId && s.IsActive
                && db.Doctors.Any(d => d.Id == doctorId && d.IsActive && d.Clinic!.IsActive),
            cancellationToken);

    public async Task<IReadOnlyList<DateTimeOffset>> GetStartTimesAsync(Service service, DateOnly date, CancellationToken cancellationToken)
    {
        var dayStart = RiyadhTime.ToUtc(date, TimeOnly.MinValue);
        var dayEnd = RiyadhTime.ToUtc(date.AddDays(1), TimeOnly.MinValue);

        var workingHours = await db.WorkingHours.AsNoTracking()
            .Where(h => h.DoctorId == service.DoctorId && h.DayOfWeek == date.DayOfWeek)
            .ToListAsync(cancellationToken);
        var busy = await db.TimeOff
            .Where(t => t.DoctorId == service.DoctorId && t.StartsAtUtc < dayEnd && t.EndsAtUtc > dayStart)
            .Select(t => new BusyPeriod(t.StartsAtUtc, t.EndsAtUtc))
            .ToListAsync(cancellationToken);

        return AvailabilityCalculator.GetStartTimes(date, service.DurationMinutes, workingHours, busy, clock.GetUtcNow());
    }
}
