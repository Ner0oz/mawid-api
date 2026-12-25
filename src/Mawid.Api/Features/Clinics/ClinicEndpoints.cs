using System.Security.Claims;
using Mawid.Api.Common;
using Mawid.Domain;
using Mawid.Infrastructure;
using Mawid.Infrastructure.Identity;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Mawid.Api.Features.Clinics;

public static class ClinicEndpoints
{
    public static void MapClinicEndpoints(this IEndpointRouteBuilder routes)
    {
        var clinics = routes.MapGroup("/clinics").WithTags("Clinics");

        clinics.MapGet("/", SearchAsync)
            .Validate<SearchClinicsRequest>()
            .WithSummary("Search active clinics by city and specialty");

        clinics.MapGet("/{id:guid}", GetAsync)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get a clinic with its doctors and their services");

        clinics.MapPost("/", CreateAsync)
            .Validate<CreateClinicRequest>()
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin))
            .WithSummary("Create a clinic and link its first staff account");

        clinics.MapPut("/{id:guid}", UpdateAsync)
            .Validate<UpdateClinicRequest>()
            .RequireAuthorization(policy => policy.RequireRole(Roles.ClinicStaff))
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Update a clinic you manage");
    }

    private static async Task<Ok<PagedResponse<ClinicResponse>>> SearchAsync(
        [AsParameters] SearchClinicsRequest request, MawidDbContext db, CancellationToken cancellationToken)
    {
        var clinics = db.Clinics.Where(c => c.IsActive && c.DemoExpiresAtUtc == null);
        if (!string.IsNullOrWhiteSpace(request.City))
        {
            var city = EscapeLike(request.City.Trim());
            clinics = clinics.Where(c => EF.Functions.ILike(c.City, city, @"\"));
        }

        if (request.Specialty is { } specialty)
        {
            clinics = clinics.Where(c => c.Doctors.Any(d => d.IsActive && d.Specialty == specialty));
        }

        return TypedResults.Ok(await clinics
            .OrderBy(c => c.NameEn).ThenBy(c => c.Id)
            .Select(c => new ClinicResponse(c.Id, c.NameEn, c.NameAr, c.City, c.District, c.Latitude, c.Longitude, c.IsActive))
            .ToPageAsync(request, cancellationToken));
    }

    private static async Task<Results<Ok<ClinicDetailResponse>, NotFound>> GetAsync(
        Guid id, MawidDbContext db, CancellationToken cancellationToken)
    {
        var clinic = await db.Clinics
            .Where(c => c.Id == id && c.IsActive)
            .Select(c => new ClinicDetailResponse(
                c.Id, c.NameEn, c.NameAr, c.City, c.District, c.Latitude, c.Longitude,
                c.Doctors.Where(d => d.IsActive).OrderBy(d => d.NameEn).Select(d => new DoctorResponse(
                    d.Id, d.NameEn, d.NameAr, d.Specialty,
                    d.Services.Where(s => s.IsActive).OrderBy(s => s.NameEn)
                        .Select(s => new ServiceResponse(s.Id, s.NameEn, s.NameAr, s.DurationMinutes, s.FeeHalalas))
                        .ToList()))
                    .ToList()))
            .SingleOrDefaultAsync(cancellationToken);

        return clinic is null ? TypedResults.NotFound() : TypedResults.Ok(clinic);
    }

    private static async Task<Results<Created<ClinicResponse>, ValidationProblem>> CreateAsync(
        CreateClinicRequest request, MawidDbContext db, UserManager<AppUser> users, CancellationToken cancellationToken)
    {
        var staff = await users.FindByEmailAsync(request.StaffEmail);
        if (staff is null)
        {
            return StaffEmailError("No account uses this email. Its owner must register first.");
        }

        if (await users.IsInRoleAsync(staff, Roles.Admin))
        {
            return StaffEmailError("An admin account can't be clinic staff.");
        }

        var clinic = new Clinic
        {
            NameEn = request.NameEn,
            NameAr = request.NameAr,
            City = request.City.Trim(),
            District = request.District,
            Latitude = request.Latitude,
            Longitude = request.Longitude,
        };

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.Clinics.Add(clinic);
        db.ClinicStaff.Add(new ClinicStaff { ClinicId = clinic.Id, UserId = staff.Id });
        await db.SaveChangesAsync(cancellationToken);
        if (!await users.IsInRoleAsync(staff, Roles.ClinicStaff))
        {
            // An account has one role. The new one takes effect at the next login or token refresh.
            (await users.RemoveFromRoleAsync(staff, Roles.Patient)).ThrowIfFailed();
            (await users.AddToRoleAsync(staff, Roles.ClinicStaff)).ThrowIfFailed();
        }

        await transaction.CommitAsync(cancellationToken);

        return TypedResults.Created($"/api/v1/clinics/{clinic.Id}", ToResponse(clinic));
    }

    private static async Task<Results<Ok<ClinicResponse>, NotFound>> UpdateAsync(
        Guid id, UpdateClinicRequest request, ClaimsPrincipal principal, MawidDbContext db, CancellationToken cancellationToken)
    {
        var clinic = await db.ClinicsManagedBy(principal).SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (clinic is null)
        {
            return TypedResults.NotFound();
        }

        clinic.NameEn = request.NameEn;
        clinic.NameAr = request.NameAr;
        clinic.City = request.City.Trim();
        clinic.District = request.District;
        clinic.Latitude = request.Latitude;
        clinic.Longitude = request.Longitude;
        clinic.IsActive = request.IsActive;
        await db.SaveChangesAsync(cancellationToken);

        return TypedResults.Ok(ToResponse(clinic));
    }

    private static ClinicResponse ToResponse(Clinic c) =>
        new(c.Id, c.NameEn, c.NameAr, c.City, c.District, c.Latitude, c.Longitude, c.IsActive);

    private static ValidationProblem StaffEmailError(string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [nameof(CreateClinicRequest.StaffEmail)] = [message] });

    private static string EscapeLike(string text) =>
        text.Replace(@"\", @"\\", StringComparison.Ordinal)
            .Replace("%", @"\%", StringComparison.Ordinal)
            .Replace("_", @"\_", StringComparison.Ordinal);
}
