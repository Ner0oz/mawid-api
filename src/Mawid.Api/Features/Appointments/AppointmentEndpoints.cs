using System.Security.Claims;
using Mawid.Api.Common;
using Mawid.Domain;
using Mawid.Infrastructure;
using Mawid.Infrastructure.Payments;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Mawid.Api.Features.Appointments;

public static class AppointmentEndpoints
{
    private const int MaximumKeyLength = 100;

    public static void MapAppointmentEndpoints(this IEndpointRouteBuilder routes)
    {
        var appointments = routes.MapGroup("/appointments").WithTags("Appointments");

        appointments.MapPost("/", BookAsync)
            .Validate<BookAppointmentRequest>()
            .RequireAuthorization(policy => policy.RequireRole(Roles.Patient))
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithSummary("Hold a time for 10 minutes")
            .WithDescription("Send an Idempotency-Key header to make retries safe: the same key never books twice.");

        appointments.MapGet("/mine", GetMineAsync)
            .Validate<MyAppointmentsRequest>()
            .RequireAuthorization(policy => policy.RequireRole(Roles.Patient))
            .WithSummary("List my appointments, upcoming first");

        appointments.MapGet("/assigned", GetAssignedAsync)
            .RequireAuthorization(policy => policy.RequireRole(Roles.Doctor))
            .WithSummary("List the signed-in doctor's visits on a date in Riyadh");

        var shared = appointments.MapGroup("/{id:guid}")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Patient, Roles.ClinicStaff, Roles.Doctor))
            .ProducesProblem(StatusCodes.Status404NotFound);

        shared.MapGet("", GetAsync).WithSummary("Get one appointment");

        shared.MapPost("/cancel", CancelAsync)
            .RequireAuthorization(policy => policy.RequireRole(Roles.Patient, Roles.ClinicStaff))
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Cancel an appointment");

        shared.MapPost("/status", ChangeStatusAsync)
            .Validate<ChangeStatusRequest>()
            .RequireAuthorization(policy => policy.RequireRole(Roles.ClinicStaff, Roles.Doctor))
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Mark an appointment checked in, completed or no-show");

        routes.MapGet("/clinics/{clinicId:guid}/appointments", GetForClinicAsync)
            .Validate<ClinicAppointmentsRequest>()
            .RequireAuthorization(policy => policy.RequireRole(Roles.ClinicStaff))
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Appointments")
            .WithSummary("List a clinic's appointments on a date in Riyadh");
    }

    private static async Task<Results<Created<AppointmentResponse>, ValidationProblem, NotFound, ProblemHttpResult>> BookAsync(
        BookAppointmentRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        ClaimsPrincipal principal,
        BookingService booking,
        MawidDbContext db,
        CancellationToken cancellationToken)
    {
        if (idempotencyKey is { Length: 0 or > MaximumKeyLength })
        {
            return FieldError("Idempotency-Key", $"Use 1 to {MaximumKeyLength} characters.");
        }

        var result = await booking.BookAsync(request, principal.GetUserId(), idempotencyKey, cancellationToken);

        return result.Outcome switch
        {
            BookingOutcome.Booked => TypedResults.Created(
                $"/api/v1/appointments/{result.AppointmentId}",
                await db.Appointments.Where(a => a.Id == result.AppointmentId).Select(AppointmentResponse.FromAppointment).SingleAsync(cancellationToken)),
            BookingOutcome.ServiceNotFound => TypedResults.NotFound(),
            BookingOutcome.NotAStartTime => FieldError(
                nameof(request.StartsAt), "The doctor doesn't offer this start time. Choose one from the availability list."),
            BookingOutcome.DoctorBusy => Conflict("This time was just taken. Choose another one."),
            BookingOutcome.PatientBusy => Conflict("You already have an appointment at this time."),
            BookingOutcome.IdempotencyKeyReused => TypedResults.Problem(
                "This Idempotency-Key was already used for a different booking.", statusCode: StatusCodes.Status422UnprocessableEntity),
            _ => throw new InvalidOperationException($"Unknown booking outcome {result.Outcome}."),
        };
    }

    private static async Task<Ok<PagedResponse<AppointmentResponse>>> GetMineAsync(
        [AsParameters] MyAppointmentsRequest request, ClaimsPrincipal principal, MawidDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();

        return TypedResults.Ok(await db.AppointmentsVisibleTo(principal)
            .OrderBy(a => a.EndsAtUtc <= now)
            .ThenBy(a => a.EndsAtUtc > now ? a.StartsAtUtc : (DateTimeOffset?)null)
            .ThenByDescending(a => a.StartsAtUtc)
            .ThenBy(a => a.Id)
            .Select(AppointmentResponse.FromAppointment)
            .ToPageAsync(request, cancellationToken));
    }

    // Holds are left out: the visit isn't certain until it is paid. One doctor's day is short, so there are no pages.
    private static async Task<Ok<List<DoctorAppointmentResponse>>> GetAssignedAsync(
        [AsParameters] DoctorDayRequest request, ClaimsPrincipal principal, MawidDbContext db, CancellationToken cancellationToken)
    {
        var dayStart = RiyadhTime.ToUtc(request.Date, TimeOnly.MinValue);
        var dayEnd = dayStart.AddDays(1);
        var visits = await db.AppointmentsVisibleTo(principal)
            .Where(a => a.StartsAtUtc >= dayStart && a.StartsAtUtc < dayEnd)
            .Where(a => a.Status != AppointmentStatus.Held && a.Status != AppointmentStatus.Expired && a.Status != AppointmentStatus.Cancelled)
            .OrderBy(a => a.StartsAtUtc)
            .Select(AppointmentResponse.FromAppointment)
            .ToListAsync(cancellationToken);
        var ids = visits.Select(v => v.Id).ToList();
        var names = await db.Appointments.Where(a => ids.Contains(a.Id))
            .Join(db.Users, a => a.PatientId, u => u.Id, (a, u) => new { a.Id, u.FullName })
            .ToDictionaryAsync(a => a.Id, a => a.FullName, cancellationToken);

        return TypedResults.Ok(visits.Select(v => new DoctorAppointmentResponse(v, names[v.Id])).ToList());
    }

    private static async Task<Results<Ok<AppointmentResponse>, NotFound>> GetAsync(
        Guid id, ClaimsPrincipal principal, MawidDbContext db, CancellationToken cancellationToken) =>
        await db.AppointmentsVisibleTo(principal).Where(a => a.Id == id).Select(AppointmentResponse.FromAppointment).SingleOrDefaultAsync(cancellationToken) is { } appointment
            ? TypedResults.Ok(appointment)
            : TypedResults.NotFound();

    private static async Task<Results<Ok<AppointmentResponse>, NotFound, ProblemHttpResult>> CancelAsync(
        Guid id, ClaimsPrincipal principal, MawidDbContext db, TimeProvider clock, PaymentProcessor payments, CancellationToken cancellationToken)
    {
        var byClinic = principal.IsInRole(Roles.ClinicStaff);
        var now = clock.GetUtcNow();
        Payment? refund = null;

        var result = await ChangeAsync(
            id, principal, db,
            appointment =>
            {
                if (!(byClinic ? appointment.TryCancelByClinic() : appointment.TryCancelByPatient(now)))
                {
                    return false;
                }

                if (RefundPolicy.IsRefundable(appointment.StartsAtUtc, now, byClinic))
                {
                    refund = appointment.Payments.SingleOrDefault(p => p.Status == PaymentStatus.Paid);
                    refund?.StartRefund();
                }

                return true;
            },
            "This appointment can no longer be cancelled.",
            cancellationToken);

        if (refund is null)
        {
            return result;
        }

        // The cancellation is saved by now, so the time is free and the refund can be retried on its own.
        await payments.TryRefundAsync(refund.Id, cancellationToken);
        return TypedResults.Ok(await db.Appointments.Where(a => a.Id == id)
            .Select(AppointmentResponse.FromAppointment).SingleAsync(cancellationToken));
    }

    private static Task<Results<Ok<AppointmentResponse>, NotFound, ProblemHttpResult>> ChangeStatusAsync(
        Guid id, ChangeStatusRequest request, ClaimsPrincipal principal, MawidDbContext db, TimeProvider clock, CancellationToken cancellationToken) =>
        ChangeAsync(
            id, principal, db,
            a => request.Status switch
            {
                AppointmentStatus.CheckedIn => a.TryCheckIn(),
                AppointmentStatus.Completed => a.TryComplete(),
                AppointmentStatus.NoShow => a.TryMarkNoShow(clock.GetUtcNow()),
                _ => false,
            },
            $"The appointment can't be changed to {request.Status} now.",
            cancellationToken);

    private static async Task<Results<Ok<PagedResponse<ClinicAppointmentResponse>>, NotFound>> GetForClinicAsync(
        Guid clinicId, [AsParameters] ClinicAppointmentsRequest request, ClaimsPrincipal principal, MawidDbContext db, CancellationToken cancellationToken)
    {
        if (!await db.ClinicsManagedBy(principal).AnyAsync(c => c.Id == clinicId, cancellationToken))
        {
            return TypedResults.NotFound();
        }

        var dayStart = RiyadhTime.ToUtc(request.Date, TimeOnly.MinValue);
        var dayEnd = dayStart.AddDays(1);

        return TypedResults.Ok(await db.Appointments
            .Where(a => a.Doctor!.ClinicId == clinicId && a.StartsAtUtc >= dayStart && a.StartsAtUtc < dayEnd)
            .Where(a => a.Status != AppointmentStatus.Expired && (request.DoctorId == null || a.DoctorId == request.DoctorId))
            .OrderBy(a => a.StartsAtUtc).ThenBy(a => a.Id)
            .Join(db.Users, a => a.PatientId, u => u.Id, (a, u) => new ClinicAppointmentResponse(
                new AppointmentResponse(
                    a.Id, a.Doctor!.ClinicId, a.Doctor.Clinic!.NameEn, a.Doctor.Clinic.NameAr,
                    a.DoctorId, a.Doctor.NameEn, a.Doctor.NameAr,
                    a.ServiceId, a.Service!.NameEn, a.Service.NameAr,
                    a.StartsAtUtc, a.EndsAtUtc, a.Status, a.HoldExpiresAtUtc, a.FeeHalalas,
                    a.Payments.OrderBy(p => p.CreatedAtUtc).ThenBy(p => p.Id).Select(p => (PaymentStatus?)p.Status).FirstOrDefault(),
                    a.SharesHealthRecord),
                new PatientResponse(u.FullName, u.PhoneNumber!, u.Email!)))
            .ToPageAsync(request, cancellationToken));
    }

    private static async Task<Results<Ok<AppointmentResponse>, NotFound, ProblemHttpResult>> ChangeAsync(
        Guid id, ClaimsPrincipal principal, MawidDbContext db, Func<Appointment, bool> change, string refusal, CancellationToken cancellationToken)
    {
        var appointment = await db.AppointmentsVisibleTo(principal).Include(a => a.Payments).SingleOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (appointment is null)
        {
            return TypedResults.NotFound();
        }

        if (!change(appointment))
        {
            return Conflict(refusal);
        }

        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(await db.Appointments.Where(a => a.Id == id).Select(AppointmentResponse.FromAppointment).SingleAsync(cancellationToken));
    }

    private static ProblemHttpResult Conflict(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status409Conflict);

    private static ValidationProblem FieldError(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
