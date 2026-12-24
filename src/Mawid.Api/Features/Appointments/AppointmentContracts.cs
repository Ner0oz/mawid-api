using System.Linq.Expressions;
using FluentValidation;
using Mawid.Api.Common;
using Mawid.Domain;

namespace Mawid.Api.Features.Appointments;

public sealed record BookAppointmentRequest(Guid DoctorId, Guid ServiceId, DateTimeOffset StartsAt);

/// <param name="Status">CheckedIn, Completed or NoShow.</param>
public sealed record ChangeStatusRequest(AppointmentStatus? Status);

public sealed record MyAppointmentsRequest(int? Page, int? PageSize) : IPagedRequest;

public sealed record ClinicAppointmentsRequest(DateOnly Date, Guid? DoctorId, int? Page, int? PageSize) : IPagedRequest;

public sealed record DoctorDayRequest(DateOnly Date);

public sealed record PatientResponse(string FullName, string PhoneNumber, string Email);

public sealed record AppointmentResponse(
    Guid Id,
    Guid ClinicId,
    string ClinicNameEn,
    string ClinicNameAr,
    Guid DoctorId,
    string DoctorNameEn,
    string DoctorNameAr,
    Guid ServiceId,
    string ServiceNameEn,
    string ServiceNameAr,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset EndsAtUtc,
    AppointmentStatus Status,
    DateTimeOffset? HoldExpiresAtUtc,
    int FeeHalalas,
    PaymentStatus? PaymentStatus,
    bool SharesHealthRecord)
{
    public static readonly Expression<Func<Appointment, AppointmentResponse>> FromAppointment = a => new AppointmentResponse(
        a.Id, a.Doctor!.ClinicId, a.Doctor.Clinic!.NameEn, a.Doctor.Clinic.NameAr,
        a.DoctorId, a.Doctor.NameEn, a.Doctor.NameAr,
        a.ServiceId, a.Service!.NameEn, a.Service.NameAr,
        a.StartsAtUtc, a.EndsAtUtc, a.Status, a.HoldExpiresAtUtc, a.FeeHalalas,
        // Later rows only record money that was sent straight back.
        a.Payments.OrderBy(p => p.CreatedAtUtc).ThenBy(p => p.Id).Select(p => (PaymentStatus?)p.Status).FirstOrDefault(),
        a.SharesHealthRecord);
}

/// <summary>What clinic staff see: the appointment and how to reach the patient.</summary>
public sealed record ClinicAppointmentResponse(AppointmentResponse Appointment, PatientResponse Patient);

/// <summary>What the doctor sees in the day's list. Contact details stay with the clinic staff.</summary>
public sealed record DoctorAppointmentResponse(AppointmentResponse Appointment, string PatientName);

public sealed class BookAppointmentRequestValidator : AbstractValidator<BookAppointmentRequest>
{
    public BookAppointmentRequestValidator()
    {
        RuleFor(r => r.DoctorId).NotEmpty();
        RuleFor(r => r.ServiceId).NotEmpty();
        RuleFor(r => r.StartsAt).NotEmpty();
    }
}

public sealed class ChangeStatusRequestValidator : AbstractValidator<ChangeStatusRequest>
{
    public ChangeStatusRequestValidator() => RuleFor(r => r.Status)
        .Must(s => s is AppointmentStatus.CheckedIn or AppointmentStatus.Completed or AppointmentStatus.NoShow)
        .WithMessage("Use CheckedIn, Completed or NoShow.");
}

public sealed class MyAppointmentsRequestValidator : AbstractValidator<MyAppointmentsRequest>
{
    public MyAppointmentsRequestValidator() => this.AddPagingRules();
}

public sealed class ClinicAppointmentsRequestValidator : AbstractValidator<ClinicAppointmentsRequest>
{
    public ClinicAppointmentsRequestValidator()
    {
        RuleFor(r => r.Date).InclusiveBetween(new DateOnly(2020, 1, 1), new DateOnly(2100, 1, 1));
        this.AddPagingRules();
    }
}
