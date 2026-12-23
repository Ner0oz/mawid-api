using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentValidation;
using Mawid.Api.Common;
using Mawid.Api.Features.Appointments;
using Mawid.Domain;
using Mawid.Infrastructure;
using Mawid.Infrastructure.Payments;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Mawid.Api.Features.Payments;

/// <summary>Everything the app needs to open Moyasar's payment form. Pass Metadata on unchanged.</summary>
public sealed record StartPaymentResponse(
    Guid PaymentId,
    int AmountHalalas,
    string Currency,
    string Description,
    string PublishableKey,
    IReadOnlyDictionary<string, string> Metadata);

/// <param name="MoyasarPaymentId">The id Moyasar's form returns when it finishes.</param>
public sealed record VerifyPaymentRequest(Guid MoyasarPaymentId);

public sealed record MoyasarWebhook(string? Type, string? SecretToken, JsonElement Data);

public sealed class VerifyPaymentRequestValidator : AbstractValidator<VerifyPaymentRequest>
{
    public VerifyPaymentRequestValidator() => RuleFor(r => r.MoyasarPaymentId).NotEmpty();
}

public static partial class PaymentEndpoints
{
    private static readonly JsonSerializerOptions WebhookJson = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public static void MapPaymentEndpoints(this IEndpointRouteBuilder routes)
    {
        var patient = routes.MapGroup("")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Patient))
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Payments");

        patient.MapPost("/appointments/{id:guid}/payments", StartAsync)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithSummary("Start paying for a held appointment")
            .WithDescription("Safe to repeat: an appointment has one payment to complete, and calling again returns the same one.");

        patient.MapPost("/payments/{id:guid}/verify", VerifyAsync)
            .Validate<VerifyPaymentRequest>()
            .WithSummary("Check a finished payment with Moyasar and confirm the appointment");

        routes.MapPost("/webhooks/moyasar", ReceiveWebhookAsync)
            .WithTags("Payments")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithSummary("Payment events from Moyasar");
    }

    private static async Task<Results<Ok<StartPaymentResponse>, NotFound, ProblemHttpResult>> StartAsync(
        Guid id, ClaimsPrincipal principal, MawidDbContext db, IOptions<MoyasarOptions> options, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (!options.Value.CanTakePayments)
        {
            return TypedResults.Problem("Payments aren't set up on this server.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Two taps at once would otherwise create two payments.
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM appointments WHERE id = {id} FOR UPDATE", cancellationToken);
        var appointment = await db.AppointmentsVisibleTo(principal).Include(a => a.Payments).SingleOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (appointment is null)
        {
            return TypedResults.NotFound();
        }

        var now = clock.GetUtcNow();
        if (appointment.Status != AppointmentStatus.Held || appointment.HoldExpiresAtUtc <= now)
        {
            return TypedResults.Problem("This appointment isn't waiting for a payment.", statusCode: StatusCodes.Status409Conflict);
        }

        var payment = appointment.Payments.SingleOrDefault(p => p.AwaitsPayment);
        if (payment is null)
        {
            payment = new Payment { AppointmentId = id, AmountHalalas = appointment.FeeHalalas, CreatedAtUtc = now };
            db.Payments.Add(payment);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return TypedResults.Ok(new StartPaymentResponse(
            payment.Id,
            payment.AmountHalalas,
            Payment.Currency,
            $"Appointment {id}",
            options.Value.PublishableKey!,
            new Dictionary<string, string> { [MoyasarGateway.PaymentIdMetadataKey] = payment.Id.ToString() }));
    }

    private static async Task<Results<Ok<AppointmentResponse>, NotFound, ValidationProblem>> VerifyAsync(
        Guid id, VerifyPaymentRequest request, ClaimsPrincipal principal, MawidDbContext db, PaymentProcessor processor, CancellationToken cancellationToken)
    {
        var appointment = db.AppointmentsVisibleTo(principal).Where(a => a.Payments.Any(p => p.Id == id));
        if (!await appointment.AnyAsync(cancellationToken))
        {
            return TypedResults.NotFound();
        }

        if (!await processor.ProcessAsync(request.MoyasarPaymentId, expectedPaymentId: id, cancellationToken))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [nameof(request.MoyasarPaymentId)] = ["Moyasar has no such payment for this appointment."],
            });
        }

        return TypedResults.Ok(await appointment.Select(AppointmentResponse.FromAppointment).SingleAsync(cancellationToken));
    }

    /// <summary>
    /// The body only says which payment to look at. The processor asks Moyasar for the facts, so a forged event can't
    /// confirm anything. An error here makes Moyasar send the event again later.
    /// </summary>
    private static async Task<Results<Ok, UnauthorizedHttpResult, BadRequest>> ReceiveWebhookAsync(
        HttpRequest request, IOptions<MoyasarOptions> options, PaymentProcessor processor, ILogger<PaymentProcessor> logger, CancellationToken cancellationToken)
    {
        MoyasarWebhook? webhook;
        try
        {
            webhook = await JsonSerializer.DeserializeAsync<MoyasarWebhook>(request.Body, WebhookJson, cancellationToken);
        }
        catch (JsonException)
        {
            return TypedResults.BadRequest();
        }

        if (!IsSecret(webhook?.SecretToken, options.Value.WebhookSecret))
        {
            return TypedResults.Unauthorized();
        }

        if (webhook!.Type == "webhook_verification")
        {
            LogVerificationCode(logger, webhook.Data.ToString());
        }
        else if (webhook.Type?.StartsWith("payment_", StringComparison.Ordinal) == true
            && webhook.Data.ValueKind == JsonValueKind.Object
            && webhook.Data.TryGetProperty("id", out var id)
            && id.ValueKind == JsonValueKind.String
            && id.TryGetGuid(out var providerPaymentId))
        {
            await processor.ProcessAsync(providerPaymentId, expectedPaymentId: null, cancellationToken);
        }

        return TypedResults.Ok();
    }

    // Without a configured secret nothing is accepted. The comparison takes the same time however much matches.
    private static bool IsSecret(string? received, string? expected) =>
        !string.IsNullOrEmpty(expected)
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(received ?? ""), Encoding.UTF8.GetBytes(expected));

    [LoggerMessage(LogLevel.Warning, "Moyasar wants this webhook verified: {Data}")]
    private static partial void LogVerificationCode(ILogger logger, string data);
}
