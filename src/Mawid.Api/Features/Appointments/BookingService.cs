using Mawid.Api.Features.Availability;
using Mawid.Domain;
using Mawid.Infrastructure;
using Mawid.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Mawid.Api.Features.Appointments;

public enum BookingOutcome
{
    Booked,
    ServiceNotFound,
    NotAStartTime,
    DoctorBusy,
    PatientBusy,
    IdempotencyKeyReused,
}

public sealed record BookingResult(BookingOutcome Outcome, Guid? AppointmentId = null);

public sealed class BookingService(MawidDbContext db, AvailabilityService availability, TimeProvider clock)
{
    public async Task<BookingResult> BookAsync(
        BookAppointmentRequest request, Guid patientId, string? idempotencyKey, CancellationToken cancellationToken)
    {
        if (await FindEarlierResultAsync(request, patientId, idempotencyKey, cancellationToken) is { } earlier)
        {
            return earlier;
        }

        var service = await availability.FindServiceAsync(request.DoctorId, request.ServiceId, cancellationToken);
        if (service is null)
        {
            return new BookingResult(BookingOutcome.ServiceNotFound);
        }

        var now = clock.GetUtcNow();
        var startsAt = request.StartsAt.ToUniversalTime();
        if (!await availability.IsWorkingTimeAsync(service, startsAt, cancellationToken))
        {
            return new BookingResult(BookingOutcome.NotAStartTime);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Bookings for one doctor or patient queue here. The exclusion constraints alone would keep the data right,
        // but PostgreSQL can answer simultaneous inserts with a deadlock error. Always lock the patient first.
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM users WHERE id = {patientId} FOR NO KEY UPDATE", cancellationToken);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM doctors WHERE id = {service.DoctorId} FOR NO KEY UPDATE", cancellationToken);
        await db.Appointments
            .Where(a => a.DoctorId == service.DoctorId || a.PatientId == patientId)
            .ExpireHoldsAsync(now, cancellationToken);

        var appointment = Appointment.Book(service, patientId, startsAt, now, idempotencyKey);
        db.Appointments.Add(appointment);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.ExclusionViolation or PostgresErrorCodes.UniqueViolation,
        } violation)
        {
            await transaction.RollbackAsync(cancellationToken);
            // A retry sent at the same moment as the first request clashes with the appointment that one just made.
            return await FindEarlierResultAsync(request, patientId, idempotencyKey, cancellationToken)
                ?? new BookingResult(violation.ConstraintName == AppointmentConfiguration.PatientOverlapConstraint
                    ? BookingOutcome.PatientBusy
                    : BookingOutcome.DoctorBusy);
        }

        await transaction.CommitAsync(cancellationToken);
        return new BookingResult(BookingOutcome.Booked, appointment.Id);
    }

    private async Task<BookingResult?> FindEarlierResultAsync(
        BookAppointmentRequest request, Guid patientId, string? idempotencyKey, CancellationToken cancellationToken)
    {
        if (idempotencyKey is null)
        {
            return null;
        }

        var earlier = await db.Appointments.AsNoTracking()
            .SingleOrDefaultAsync(a => a.PatientId == patientId && a.IdempotencyKey == idempotencyKey, cancellationToken);
        if (earlier is null)
        {
            return null;
        }

        return earlier.ServiceId == request.ServiceId && earlier.DoctorId == request.DoctorId && earlier.StartsAtUtc == request.StartsAt
            ? new BookingResult(BookingOutcome.Booked, earlier.Id)
            : new BookingResult(BookingOutcome.IdempotencyKeyReused);
    }
}
