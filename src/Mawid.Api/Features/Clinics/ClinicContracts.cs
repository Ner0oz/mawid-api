using FluentValidation;
using Mawid.Api.Common;
using Mawid.Domain;

namespace Mawid.Api.Features.Clinics;

public sealed record SearchClinicsRequest(string? City, Specialty? Specialty, int? Page, int? PageSize) : IPagedRequest;

public interface IClinicDetails
{
    string NameEn { get; }
    string NameAr { get; }
    string City { get; }
    string District { get; }
    double Latitude { get; }
    double Longitude { get; }
}

/// <param name="StaffEmail">An account that already exists. It becomes the clinic's first staff account.</param>
public sealed record CreateClinicRequest(
    string NameEn, string NameAr, string City, string District, double Latitude, double Longitude, string StaffEmail) : IClinicDetails;

public sealed record UpdateClinicRequest(
    string NameEn, string NameAr, string City, string District, double Latitude, double Longitude, bool IsActive) : IClinicDetails;

public sealed record ClinicResponse(
    Guid Id, string NameEn, string NameAr, string City, string District, double Latitude, double Longitude, bool IsActive);

public sealed record ServiceResponse(Guid Id, string NameEn, string NameAr, int DurationMinutes, int FeeHalalas);

public sealed record DoctorResponse(
    Guid Id, string NameEn, string NameAr, Specialty Specialty, IReadOnlyList<ServiceResponse> Services);

public sealed record ClinicDetailResponse(
    Guid Id, string NameEn, string NameAr, string City, string District, double Latitude, double Longitude,
    IReadOnlyList<DoctorResponse> Doctors);

public sealed class SearchClinicsRequestValidator : AbstractValidator<SearchClinicsRequest>
{
    public SearchClinicsRequestValidator()
    {
        RuleFor(r => r.City).MaximumLength(100);
        RuleFor(r => r.Specialty).IsInEnum();
        this.AddPagingRules();
    }
}

public sealed class CreateClinicRequestValidator : AbstractValidator<CreateClinicRequest>
{
    public CreateClinicRequestValidator()
    {
        Include(new ClinicDetailsValidator());
        RuleFor(r => r.StaffEmail).NotEmpty().EmailAddress().MaximumLength(254);
    }
}

public sealed class UpdateClinicRequestValidator : AbstractValidator<UpdateClinicRequest>
{
    public UpdateClinicRequestValidator() => Include(new ClinicDetailsValidator());
}

public sealed class ClinicDetailsValidator : AbstractValidator<IClinicDetails>
{
    public ClinicDetailsValidator()
    {
        RuleFor(r => r.NameEn).NotEmpty().MaximumLength(200);
        RuleFor(r => r.NameAr).NotEmpty().MaximumLength(200);
        RuleFor(r => r.City).NotEmpty().MaximumLength(100);
        RuleFor(r => r.District).NotEmpty().MaximumLength(100);
        RuleFor(r => r.Latitude).InclusiveBetween(-90, 90);
        RuleFor(r => r.Longitude).InclusiveBetween(-180, 180);
    }
}
