using Mawid.Api.Common;
using Mawid.Api.Features.Auth;
using Mawid.Api.Features.HealthRecords;
using Mawid.Domain;
using Mawid.Infrastructure;
using Mawid.Infrastructure.Identity;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Mawid.Api.Features.Demo;

public sealed record DemoSessionResponse(Guid ClinicId, TokenResponse Patient, TokenResponse Doctor, DateTimeOffset ExpiresAtUtc);

/// <param name="Ready">False while MedLog wakes up. Ask again in a few seconds.</param>
public sealed record DemoStatusResponse(bool Ready);

/// <summary>
/// Lets a visitor try both sides without signing up. Each gets their own patient, doctor and clinic,
/// so visitors never see each other's changes. DemoCleanupJob deletes them a day later.
/// </summary>
public static class DemoEndpoints
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    private const int MaximumSessions = 500;

    public static void MapDemoEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/demo/status", GetStatusAsync)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Demo")
            .WithSummary("Check whether MedLog is awake, and wake it if not");

        routes.MapPost("/demo/sessions", CreateAsync)
            .RequireRateLimiting(AuthSetup.RateLimitPolicy)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithTags("Demo")
            .WithSummary("Start a private demo that lasts 24 hours");
    }

    private static async Task<Results<Ok<DemoStatusResponse>, NotFound>> GetStatusAsync(
        IConfiguration configuration, IOptions<MedLogOptions> options, MedLogClient medLog, CancellationToken cancellationToken) =>
        configuration.GetValue<bool>("Demo:Sessions")
            // Without MedLog there is nothing to wait for.
            ? TypedResults.Ok(new DemoStatusResponse(!options.Value.IsConfigured || await medLog.IsAwakeAsync(cancellationToken)))
            : TypedResults.NotFound();

    private static async Task<Results<Ok<DemoSessionResponse>, NotFound, ProblemHttpResult>> CreateAsync(
        IConfiguration configuration, MawidDbContext db, UserManager<AppUser> users, TokenService tokens, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (!configuration.GetValue<bool>("Demo:Sessions"))
        {
            return TypedResults.NotFound();
        }

        var now = clock.GetUtcNow();
        if (await db.Clinics.CountAsync(c => c.DemoExpiresAtUtc > now, cancellationToken) >= MaximumSessions)
        {
            return TypedResults.Problem("Too many people are trying the demo. Come back later.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var expiresAt = now + Lifetime;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var patient = await AddUserAsync("Sara Demo", Roles.Patient);
        var doctorUser = await AddUserAsync("Dr Huda Salem", Roles.Doctor);

        var clinic = new Clinic
        {
            NameEn = "Olaya Family Clinic",
            NameAr = "عيادة العليا العائلية",
            City = "Riyadh",
            District = "Al Olaya",
            Latitude = 24.6949,
            Longitude = 46.6850,
            DemoExpiresAtUtc = expiresAt,
        };
        var doctor = new Doctor { UserId = doctorUser.Id, NameEn = "Dr Huda Salem", NameAr = "د. هدى سالم", Specialty = Specialty.General };
        // Free, so the demo works without a card.
        var followUp = new Service { NameEn = "Follow-up", NameAr = "متابعة", DurationMinutes = 15 };
        doctor.Services.AddRange([followUp, new Service { NameEn = "First visit", NameAr = "زيارة أولى", DurationMinutes = 30 }]);
        clinic.Doctors.Add(doctor);
        db.Clinics.Add(clinic);
        await db.SaveChangesAsync(cancellationToken);

        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            db.WorkingHours.Add(new WorkingHours { DoctorId = doctor.Id, DayOfWeek = day, StartsAt = new TimeOnly(9, 0), EndsAt = new TimeOnly(12, 0) });
            db.WorkingHours.Add(new WorkingHours { DoctorId = doctor.Id, DayOfWeek = day, StartsAt = new TimeOnly(13, 0), EndsAt = new TimeOnly(17, 0) });
        }

        // A visit today with sharing on, so the doctor's side has something to open right away.
        var visit = Appointment.Book(followUp, patient.Id, SampleVisitStart(now), now, idempotencyKey: null);
        visit.TrySetSharing(true);
        db.Appointments.Add(visit);
        await db.SaveChangesAsync(cancellationToken);

        var response = new DemoSessionResponse(
            clinic.Id,
            await tokens.IssueAsync(patient, cancellationToken),
            await tokens.IssueAsync(doctorUser, cancellationToken),
            expiresAt);
        await transaction.CommitAsync(cancellationToken);
        return TypedResults.Ok(response);

        async Task<AppUser> AddUserAsync(string name, string role)
        {
            var email = $"{Guid.NewGuid():N}@demo.invalid";
            var user = new AppUser { UserName = email, Email = email, FullName = name, PhoneNumber = "+966500000000", DemoExpiresAtUtc = expiresAt };
            (await users.CreateAsync(user)).ThrowIfFailed();
            (await users.AddToRoleAsync(user, role)).ThrowIfFailed();
            return user;
        }
    }

    /// <summary>The next quarter hour, but never tomorrow: the doctor's list opens on today.</summary>
    public static DateTimeOffset SampleVisitStart(DateTimeOffset now)
    {
        var slot = TimeSpan.FromMinutes(SlotGrid.Minutes).Ticks;
        var next = new DateTimeOffset((now.UtcTicks / slot + 1) * slot, TimeSpan.Zero);
        var lastToday = RiyadhTime.ToUtc(RiyadhTime.DateOf(now), new TimeOnly(23, 45));
        return next < lastToday ? next : lastToday;
    }
}
