using System.Security.Claims;
using System.Text.Json;
using Mawid.Api.Common;
using Mawid.Api.Features.Appointments;
using Mawid.Domain;
using Mawid.Infrastructure;
using Mawid.Infrastructure.Identity;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Mawid.Api.Features.HealthRecords;

/// <summary>
/// The link to MedLog, where patients keep their medicines and readings.
/// Mawid decides who may see a record, because it knows the appointment and the patient's choice.
/// </summary>
public static partial class HealthRecordEndpoints
{
    public static IServiceCollection AddHealthRecords(this IServiceCollection services)
    {
        services.AddOptions<MedLogOptions>().BindConfiguration(MedLogOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<IValidateOptions<MedLogOptions>, MedLogOptionsValidator>();
        services.AddSingleton<MedLogTokens>();
        services.AddHttpClient<MedLogClient>();
        return services;
    }

    public static void MapHealthRecordEndpoints(this IEndpointRouteBuilder routes)
    {
        var records = routes.MapGroup("")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithTags("Health records");

        records.MapPost("/me/medlog-token", CreateTokenAsync)
            .RequireAuthorization(policy => policy.RequireRole(Roles.Patient))
            .WithSummary("Get a pass that opens my own record in MedLog");

        records.MapPut("/appointments/{id:guid}/record-sharing", SetSharingAsync)
            .Validate<SetSharingRequest>()
            .RequireAuthorization(policy => policy.RequireRole(Roles.Patient))
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithSummary("Choose whether the doctor can see my health record for this visit");

        var doctor = records.MapGroup("/appointments/{id:guid}")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Doctor))
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        doctor.MapGet("/health-record", GetRecordAsync)
            .WithSummary("See the patient's medicines and readings, if they shared them");

        doctor.MapPost("/prescriptions", PrescribeAsync)
            .Validate<PrescribeRequest>()
            .WithSummary("Prescribe a medicine during the visit")
            .WithDescription("409 with warnings means nothing was saved. Send it again with acceptWarnings to go ahead.");
    }

    private static async Task<Results<Ok<MedLogTokenResponse>, UnauthorizedHttpResult, ProblemHttpResult>> CreateTokenAsync(
        ClaimsPrincipal principal, MawidDbContext db, IOptions<MedLogOptions> options, MedLogTokens tokens, CancellationToken cancellationToken)
    {
        if (!options.Value.IsConfigured)
        {
            return NotConfigured();
        }

        var id = principal.GetUserId();
        return await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, cancellationToken) is { } patient
            ? TypedResults.Ok(tokens.ForPatient(patient))
            : TypedResults.Unauthorized();
    }

    private static async Task<Results<Ok<AppointmentResponse>, NotFound, ProblemHttpResult>> SetSharingAsync(
        Guid id, SetSharingRequest request, ClaimsPrincipal principal, MawidDbContext db, CancellationToken cancellationToken)
    {
        var appointment = await db.AppointmentsVisibleTo(principal).SingleOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (appointment is null)
        {
            return TypedResults.NotFound();
        }

        if (!appointment.TrySetSharing(request.Shared!.Value))
        {
            return Conflict("This visit is over, so there is nothing to share.");
        }

        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(await db.Appointments.Where(a => a.Id == id)
            .Select(AppointmentResponse.FromAppointment).SingleAsync(cancellationToken));
    }

    private static async Task<Results<Ok<HealthRecordResponse>, NotFound, ProblemHttpResult>> GetRecordAsync(
        Guid id, ClaimsPrincipal principal, MawidDbContext db, IOptions<MedLogOptions> options, MedLogTokens tokens, MedLogClient medLog,
        ILogger<MedLogClient> logger, CancellationToken cancellationToken)
    {
        if (!options.Value.IsConfigured)
        {
            return NotConfigured();
        }

        var visit = await FindVisitAsync(id, principal, db, cancellationToken);
        if (visit is null)
        {
            return TypedResults.NotFound();
        }

        if (!visit.Appointment.CanDoctorReadRecord)
        {
            return Conflict(visit.Appointment.SharesHealthRecord
                ? "The record is only open before and during the visit."
                : "The patient hasn't shared their health record for this visit.");
        }

        LogOpened(logger, principal.GetUserId(), id);
        try
        {
            return TypedResults.Ok(await medLog.GetRecordAsync(TokenFor(visit, tokens), cancellationToken));
        }
        catch (Exception e) when (IsOutage(e, cancellationToken))
        {
            LogOutage(logger, e);
            return Unavailable("Health records can't be reached right now. Try again soon.");
        }
    }

    private static async Task<Results<Ok<PrescribeResponse>, NotFound, ProblemHttpResult>> PrescribeAsync(
        Guid id, PrescribeRequest request, ClaimsPrincipal principal, MawidDbContext db, IOptions<MedLogOptions> options, MedLogTokens tokens,
        MedLogClient medLog, ILogger<MedLogClient> logger, CancellationToken cancellationToken)
    {
        if (!options.Value.IsConfigured)
        {
            return NotConfigured();
        }

        var visit = await FindVisitAsync(id, principal, db, cancellationToken);
        if (visit is null)
        {
            return TypedResults.NotFound();
        }

        if (!visit.Appointment.CanDoctorPrescribe)
        {
            return Conflict(visit.Appointment.SharesHealthRecord
                ? "Check the patient in first. Medicines can only be prescribed during the visit."
                : "The patient hasn't shared their health record for this visit.");
        }

        PrescribeResponse result;
        try
        {
            result = await medLog.PrescribeAsync(TokenFor(visit, tokens), request, cancellationToken);
        }
        catch (Exception e) when (IsOutage(e, cancellationToken))
        {
            LogOutage(logger, e);
            // The request may have arrived before the connection broke. Repeating it is safe: MedLog keeps one entry per medicine.
            return Unavailable("Health records can't be reached right now, so check the record before you try again.");
        }

        return result.Saved
            ? TypedResults.Ok(result)
            : TypedResults.Problem(
                "Look at the warnings before prescribing this. Nothing was saved.",
                statusCode: StatusCodes.Status409Conflict,
                extensions: new Dictionary<string, object?> { ["warnings"] = result.Warnings, ["notChecked"] = result.NotChecked });
    }

    private sealed record Visit(Appointment Appointment, AppUser Patient, string DoctorName);

    private static Task<Visit?> FindVisitAsync(Guid id, ClaimsPrincipal principal, MawidDbContext db, CancellationToken cancellationToken) =>
        db.AppointmentsVisibleTo(principal).AsNoTracking()
            .Where(a => a.Id == id)
            .Join(db.Users, a => a.PatientId, u => u.Id, (a, u) => new Visit(a, u, a.Doctor!.NameEn))
            .SingleOrDefaultAsync(cancellationToken);

    private static string TokenFor(Visit visit, MedLogTokens tokens) =>
        tokens.ForVisit(visit.Patient, visit.DoctorName);

    // A timeout is also a cancellation, but not one the caller asked for.
    private static bool IsOutage(Exception e, CancellationToken cancellationToken) =>
        e is HttpRequestException or JsonException || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    // Unlike an outage, trying again won't help. The reason lets the website tell them apart.
    private static ProblemHttpResult NotConfigured() =>
        TypedResults.Problem(
            "Health records aren't set up on this server.",
            statusCode: StatusCodes.Status503ServiceUnavailable,
            extensions: new Dictionary<string, object?> { ["reason"] = "notConfigured" });

    private static ProblemHttpResult Unavailable(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status503ServiceUnavailable);

    private static ProblemHttpResult Conflict(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status409Conflict);

    [LoggerMessage(LogLevel.Information, "Doctor account {UserId} opened the health record for appointment {AppointmentId}")]
    private static partial void LogOpened(ILogger logger, Guid userId, Guid appointmentId);

    [LoggerMessage(LogLevel.Error, "MedLog didn't answer as expected")]
    private static partial void LogOutage(ILogger logger, Exception exception);
}
