using FluentValidation;
using Mawid.Domain;

namespace Mawid.Api.Features.Doctors;

public sealed record CreateDoctorRequest(string NameEn, string NameAr, Specialty? Specialty);

/// <param name="Email">An account that already exists. It becomes a doctor account.</param>
public sealed record LinkDoctorAccountRequest(string Email);

public sealed record CreateServiceRequest(string NameEn, string NameAr, int DurationMinutes, int? FeeHalalas);

/// <summary>One shift in Riyadh time. Send two for a day with a break.</summary>
public sealed record Shift(DayOfWeek? DayOfWeek, TimeOnly StartsAt, TimeOnly EndsAt);

public sealed record SetWorkingHoursRequest(IReadOnlyList<Shift> Shifts);

public sealed record CreateTimeOffRequest(DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Reason);

public sealed record TimeOffResponse(Guid Id, DateTimeOffset StartsAtUtc, DateTimeOffset EndsAtUtc, string? Reason);

public sealed class CreateDoctorRequestValidator : AbstractValidator<CreateDoctorRequest>
{
    public CreateDoctorRequestValidator()
    {
        RuleFor(r => r.NameEn).NotEmpty().MaximumLength(200);
        RuleFor(r => r.NameAr).NotEmpty().MaximumLength(200);
        RuleFor(r => r.Specialty).NotNull().IsInEnum();
    }
}

public sealed class LinkDoctorAccountRequestValidator : AbstractValidator<LinkDoctorAccountRequest>
{
    public LinkDoctorAccountRequestValidator() => RuleFor(r => r.Email).NotEmpty().EmailAddress().MaximumLength(254);
}

public sealed class CreateServiceRequestValidator : AbstractValidator<CreateServiceRequest>
{
    public CreateServiceRequestValidator()
    {
        RuleFor(r => r.NameEn).NotEmpty().MaximumLength(200);
        RuleFor(r => r.NameAr).NotEmpty().MaximumLength(200);
        RuleFor(r => r.DurationMinutes).InclusiveBetween(SlotGrid.Minutes, 240)
            .Must(minutes => minutes % SlotGrid.Minutes == 0).WithMessage("Use a multiple of 15 minutes.");
        RuleFor(r => r.FeeHalalas).NotNull().InclusiveBetween(0, 10_000_000)
            .Must(fee => fee is null or 0 or >= 100).WithMessage("Use 0 for a free visit, or at least 100 (1 riyal).");
    }
}

public sealed class SetWorkingHoursRequestValidator : AbstractValidator<SetWorkingHoursRequest>
{
    public SetWorkingHoursRequestValidator()
    {
        RuleFor(r => r.Shifts).Cascade(CascadeMode.Stop).NotNull().Must(shifts => shifts.Count <= 50).WithMessage("Send at most 50 shifts.");
        RuleForEach(r => r.Shifts).NotNull().ChildRules(shift =>
        {
            shift.RuleFor(s => s.DayOfWeek).NotNull().IsInEnum();
            shift.RuleFor(s => s.EndsAt).GreaterThan(s => s.StartsAt);
            shift.RuleFor(s => s.StartsAt).Must(SlotGrid.Contains).WithMessage("Use a quarter hour, such as 09:15.");
            shift.RuleFor(s => s.EndsAt).Must(SlotGrid.Contains).WithMessage("Use a quarter hour, such as 09:15.");
        });
        RuleFor(r => r.Shifts).Must(NotOverlap).WithMessage("Shifts on the same day must not overlap.")
            .When(r => r.Shifts is not null && r.Shifts.All(s => s is not null));
    }

    private static bool NotOverlap(IReadOnlyList<Shift> shifts) => shifts
        .GroupBy(s => s.DayOfWeek)
        .Select(day => day.OrderBy(s => s.StartsAt).ToList())
        .All(day => day.Zip(day.Skip(1)).All(pair => pair.First.EndsAt <= pair.Second.StartsAt));
}

public sealed class CreateTimeOffRequestValidator : AbstractValidator<CreateTimeOffRequest>
{
    public CreateTimeOffRequestValidator()
    {
        RuleFor(r => r.StartsAt).NotEmpty();
        RuleFor(r => r.EndsAt).GreaterThan(r => r.StartsAt);
        RuleFor(r => r.Reason).MaximumLength(200);
    }
}
