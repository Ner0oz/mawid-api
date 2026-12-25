using System.Globalization;
using FluentValidation;

namespace Mawid.Api.Features.HealthRecords;

/// <param name="ApiUrl">Where to use the pass: MedLog's address, without a / at the end.</param>
public sealed record MedLogTokenResponse(string AccessToken, DateTimeOffset ExpiresAtUtc, string ApiUrl);

public sealed record SetSharingRequest(bool? Shared);

public sealed record Reading(DateTimeOffset RecordedAt, decimal? Value1, decimal? Value2, decimal? Value3, string? Unit);

public sealed record Medication(
    string Name, string Dosage, string? Instructions, IReadOnlyList<string> Times, DateOnly? StartDate, DateOnly? EndDate, string? PrescribedBy);

/// <summary>Passed on from MedLog and never stored here. Readings are newest first.</summary>
public sealed record HealthRecordResponse(
    string Name,
    DateOnly? DateOfBirth,
    decimal? HeightCm,
    decimal? WeightKg,
    bool HasDiabetes,
    bool HasHighBp,
    IReadOnlyList<Medication> Medications,
    IReadOnlyList<Reading> BloodPressure,
    IReadOnlyList<Reading> BloodSugar);

/// <param name="Times">Riyadh times, such as "08:00".</param>
/// <param name="Days">Length of the course. Leave out for ongoing treatment.</param>
/// <param name="AcceptWarnings">Set after the doctor has seen the warnings.</param>
public sealed record PrescribeRequest(
    string Name, string Dosage, string? Instructions, IReadOnlyList<string> Times, int? Days, bool AcceptWarnings = false);

public sealed record InteractionWarning(string With, string Severity, string? Summary);

/// <param name="NotChecked">Medicines missing from the interaction data, so nothing is known about them.</param>
public sealed record PrescribeResponse(
    bool Saved, IReadOnlyList<InteractionWarning> Warnings, IReadOnlyList<string> NotChecked, int Doses);

public sealed class SetSharingRequestValidator : AbstractValidator<SetSharingRequest>
{
    public SetSharingRequestValidator() => RuleFor(r => r.Shared).NotNull();
}

/// <summary>MedLog has the same limits. Checking here gives the doctor an error for each field.</summary>
public sealed class PrescribeRequestValidator : AbstractValidator<PrescribeRequest>
{
    public PrescribeRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(200);
        RuleFor(r => r.Dosage).NotEmpty().MaximumLength(100);
        RuleFor(r => r.Instructions).MaximumLength(500);
        RuleFor(r => r.Days).InclusiveBetween(1, 90);
        RuleFor(r => r.Times).Cascade(CascadeMode.Stop).NotNull()
            .Must(times => times.Count is >= 1 and <= 8 && times.Distinct().Count() == times.Count && times.All(IsTime))
            .WithMessage("Send 1 to 8 different times, such as 08:00.");
    }

    private static bool IsTime(string time) =>
        TimeOnly.TryParseExact(time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
}
