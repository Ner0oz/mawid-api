using System.Security.Claims;
using Mawid.Api.Common;
using Mawid.Api.Features.Clinics;
using Mawid.Domain;
using Mawid.Infrastructure;
using Mawid.Infrastructure.Identity;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Mawid.Api.Features.Doctors;

public static class DoctorEndpoints
{
    public static void MapDoctorEndpoints(this IEndpointRouteBuilder routes)
    {
        var staff = routes.MapGroup("")
            .RequireAuthorization(policy => policy.RequireRole(Roles.ClinicStaff))
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Doctors");

        staff.MapPost("/clinics/{clinicId:guid}/doctors", CreateDoctorAsync)
            .Validate<CreateDoctorRequest>()
            .WithSummary("Add a doctor to a clinic you manage");

        staff.MapPost("/doctors/{id:guid}/services", CreateServiceAsync)
            .Validate<CreateServiceRequest>()
            .WithSummary("Add a service with its length and fee");

        staff.MapPut("/doctors/{id:guid}/working-hours", SetWorkingHoursAsync)
            .Validate<SetWorkingHoursRequest>()
            .WithSummary("Replace a doctor's weekly hours");

        staff.MapPost("/doctors/{id:guid}/time-off", CreateTimeOffAsync)
            .Validate<CreateTimeOffRequest>()
            .WithSummary("Block a period, such as leave or a conference");

        // Admin only: it changes what someone else's account can do.
        routes.MapPut("/doctors/{id:guid}/account", LinkAccountAsync)
            .Validate<LinkDoctorAccountRequest>()
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin))
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Doctors")
            .WithSummary("Let a doctor sign in with an existing account");
    }

    private static async Task<Results<NoContent, NotFound, ValidationProblem>> LinkAccountAsync(
        Guid id, LinkDoctorAccountRequest request, MawidDbContext db, UserManager<AppUser> users, CancellationToken cancellationToken)
    {
        var doctor = await db.Doctors.SingleOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (doctor is null)
        {
            return TypedResults.NotFound();
        }

        var user = await users.FindByEmailAsync(request.Email);
        if (user is null)
        {
            return EmailError("No account uses this email. Its owner must register first.");
        }

        var role = (await users.GetRolesAsync(user)).Single();
        if (role is not (Roles.Patient or Roles.Doctor))
        {
            return EmailError("A staff or admin account can't be a doctor's account.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        doctor.UserId = user.Id;
        await db.SaveChangesAsync(cancellationToken);
        if (role != Roles.Doctor)
        {
            // An account has one role. The new one takes effect at the next login or token refresh.
            (await users.RemoveFromRoleAsync(user, role)).ThrowIfFailed();
            (await users.AddToRoleAsync(user, Roles.Doctor)).ThrowIfFailed();
        }

        await transaction.CommitAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static ValidationProblem EmailError(string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [nameof(LinkDoctorAccountRequest.Email)] = [message] });

    private static async Task<Results<Created<DoctorResponse>, NotFound>> CreateDoctorAsync(
        Guid clinicId, CreateDoctorRequest request, ClaimsPrincipal principal, MawidDbContext db, CancellationToken cancellationToken)
    {
        if (!await db.ClinicsManagedBy(principal).AnyAsync(c => c.Id == clinicId, cancellationToken))
        {
            return TypedResults.NotFound();
        }

        var doctor = new Doctor
        {
            ClinicId = clinicId,
            NameEn = request.NameEn,
            NameAr = request.NameAr,
            Specialty = request.Specialty!.Value,
        };
        db.Doctors.Add(doctor);
        await db.SaveChangesAsync(cancellationToken);

        return TypedResults.Created(
            $"/api/v1/clinics/{clinicId}", new DoctorResponse(doctor.Id, doctor.NameEn, doctor.NameAr, doctor.Specialty, []));
    }

    private static async Task<Results<Created<ServiceResponse>, NotFound>> CreateServiceAsync(
        Guid id, CreateServiceRequest request, ClaimsPrincipal principal, MawidDbContext db, CancellationToken cancellationToken)
    {
        var doctor = await db.DoctorsManagedBy(principal).SingleOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (doctor is null)
        {
            return TypedResults.NotFound();
        }

        var service = new Service
        {
            DoctorId = id,
            NameEn = request.NameEn,
            NameAr = request.NameAr,
            DurationMinutes = request.DurationMinutes,
            FeeHalalas = request.FeeHalalas!.Value,
        };
        db.Services.Add(service);
        await db.SaveChangesAsync(cancellationToken);

        return TypedResults.Created(
            $"/api/v1/clinics/{doctor.ClinicId}",
            new ServiceResponse(service.Id, service.NameEn, service.NameAr, service.DurationMinutes, service.FeeHalalas));
    }

    private static async Task<Results<Ok<IReadOnlyList<Shift>>, NotFound>> SetWorkingHoursAsync(
        Guid id, SetWorkingHoursRequest request, ClaimsPrincipal principal, MawidDbContext db, CancellationToken cancellationToken)
    {
        if (!await db.DoctorsManagedBy(principal).AnyAsync(d => d.Id == id, cancellationToken))
        {
            return TypedResults.NotFound();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Two replacements at once would otherwise both delete the old rows and then both add theirs.
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM doctors WHERE id = {id} FOR UPDATE", cancellationToken);
        await db.WorkingHours.Where(h => h.DoctorId == id).ExecuteDeleteAsync(cancellationToken);
        db.WorkingHours.AddRange(request.Shifts.Select(s => new WorkingHours
        {
            DoctorId = id,
            DayOfWeek = s.DayOfWeek!.Value,
            StartsAt = s.StartsAt,
            EndsAt = s.EndsAt,
        }));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return TypedResults.Ok(request.Shifts);
    }

    private static async Task<Results<Created<TimeOffResponse>, NotFound>> CreateTimeOffAsync(
        Guid id, CreateTimeOffRequest request, ClaimsPrincipal principal, MawidDbContext db, CancellationToken cancellationToken)
    {
        if (!await db.DoctorsManagedBy(principal).AnyAsync(d => d.Id == id, cancellationToken))
        {
            return TypedResults.NotFound();
        }

        var timeOff = new TimeOff
        {
            DoctorId = id,
            StartsAtUtc = request.StartsAt.ToUniversalTime(),
            EndsAtUtc = request.EndsAt.ToUniversalTime(),
            Reason = request.Reason,
        };
        db.TimeOff.Add(timeOff);
        await db.SaveChangesAsync(cancellationToken);

        return TypedResults.Created(
            (string?)null, new TimeOffResponse(timeOff.Id, timeOff.StartsAtUtc, timeOff.EndsAtUtc, timeOff.Reason));
    }
}
