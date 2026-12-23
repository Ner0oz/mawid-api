using System.Net;
using Mawid.Api.Common;
using Mawid.Api.Features.Clinics;
using Mawid.Api.Features.Doctors;
using Mawid.Domain;
using Shouldly;
using Xunit;

namespace Mawid.IntegrationTests;

public sealed class ClinicTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    [Fact]
    public async Task Admin_creates_a_clinic_and_its_staff_account_gets_the_staff_role()
    {
        var admin = await CreateAdminAsync();

        var (clinicId, staff) = await CreateClinicAsync(admin, "staff@example.com");

        (await PostAsync($"/clinics/{clinicId}/doctors", new CreateDoctorRequest("Dr A", "د. أ", Specialty.Dental), staff))
            .StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Only_an_admin_can_create_a_clinic()
    {
        var patient = await RegisterAndLoginAsync();

        await ShouldBeProblemAsync(await PostAsync("/clinics", ClinicRequest(Sara.Email)), HttpStatusCode.Unauthorized);
        await ShouldBeProblemAsync(await PostAsync("/clinics", ClinicRequest(Sara.Email), patient.AccessToken), HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("nobody@example.com")]
    [InlineData("admin@example.com")]
    public async Task Clinic_needs_an_existing_account_that_is_not_an_admin_as_staff(string staffEmail)
    {
        var admin = await CreateAdminAsync();

        await ShouldHaveFieldErrorsAsync(await PostAsync("/clinics", ClinicRequest(staffEmail), admin), "StaffEmail");
    }

    [Fact]
    public async Task Staff_of_one_clinic_get_404_for_everything_in_another()
    {
        var admin = await CreateAdminAsync();
        var (clinicA, staffA) = await CreateClinicAsync(admin, "a@example.com");
        var (_, staffB) = await CreateClinicAsync(admin, "b@example.com");
        var doctorA = await CreateDoctorAsync(clinicA, staffA);

        HttpResponseMessage[] responses =
        [
            await PutAsync($"/clinics/{clinicA}", Update("Hijacked"), staffB),
            await PostAsync($"/clinics/{clinicA}/doctors", new CreateDoctorRequest("Dr B", "د. ب", Specialty.Dental), staffB),
            await PostAsync($"/doctors/{doctorA}/services", new CreateServiceRequest("Visit", "زيارة", 30, 100), staffB),
            await PutAsync($"/doctors/{doctorA}/working-hours", new SetWorkingHoursRequest([]), staffB),
            await PostAsync($"/doctors/{doctorA}/time-off", new CreateTimeOffRequest(Clock.GetUtcNow(), Clock.GetUtcNow().AddDays(1), null), staffB),
        ];

        foreach (var response in responses)
        {
            await ShouldBeProblemAsync(response, HttpStatusCode.NotFound);
        }
    }

    [Fact]
    public async Task Search_filters_by_city_and_specialty_and_counts_every_match()
    {
        var admin = await CreateAdminAsync();
        var (riyadhDental, staff1) = await CreateClinicAsync(admin, "1@example.com", "A");
        await CreateDoctorAsync(riyadhDental, staff1, Specialty.Dental);
        var (riyadhGeneral, staff2) = await CreateClinicAsync(admin, "2@example.com", "B");
        await CreateDoctorAsync(riyadhGeneral, staff2);
        var (jeddahDental, staff3) = await CreateClinicAsync(admin, "3@example.com", "C", "Jeddah");
        await CreateDoctorAsync(jeddahDental, staff3, Specialty.Dental);

        (await SearchAsync("?city=riyadh&specialty=Dental")).Items.Select(c => c.Id).ShouldBe([riyadhDental]);
        (await SearchAsync("?specialty=Dental")).Items.Select(c => c.Id).ShouldBe([riyadhDental, jeddahDental]);
        (await SearchAsync("?city=%25")).TotalCount.ShouldBe(0);

        var secondPage = await SearchAsync("?page=2&pageSize=2");
        secondPage.Items.Select(c => c.Id).ShouldBe([jeddahDental]);
        secondPage.TotalCount.ShouldBe(3);
    }

    [Theory]
    [InlineData("?pageSize=101", "PageSize")]
    [InlineData("?page=0", "Page")]
    public async Task Search_rejects_invalid_paging(string query, string field) =>
        await ShouldHaveFieldErrorsAsync(await GetAsync($"/clinics{query}"), field);

    [Fact]
    public async Task Clinic_page_lists_its_doctors_and_services()
    {
        var admin = await CreateAdminAsync();
        var (clinicId, staff) = await CreateClinicAsync(admin, "staff@example.com");
        var doctorId = await CreateDoctorAsync(clinicId, staff, Specialty.Paediatrics);
        var service = await CreateServiceAsync(doctorId, staff);

        var clinic = await ReadAsync<ClinicDetailResponse>(await GetAsync($"/clinics/{clinicId}"));

        var doctor = clinic.Doctors.ShouldHaveSingleItem();
        doctor.Specialty.ShouldBe(Specialty.Paediatrics);
        doctor.Services.ShouldBe([service]);
    }

    [Fact]
    public async Task Deactivated_clinic_disappears_from_the_public_and_staff_can_bring_it_back()
    {
        var admin = await CreateAdminAsync();
        var (clinicId, staff) = await CreateClinicAsync(admin, "staff@example.com");

        await ReadAsync<ClinicResponse>(await PutAsync($"/clinics/{clinicId}", Update("Noor", isActive: false), staff));
        await ShouldBeProblemAsync(await GetAsync($"/clinics/{clinicId}"), HttpStatusCode.NotFound);
        (await SearchAsync("")).TotalCount.ShouldBe(0);

        await ReadAsync<ClinicResponse>(await PutAsync($"/clinics/{clinicId}", Update("Noor"), staff));
        (await SearchAsync("")).TotalCount.ShouldBe(1);
    }

    private static UpdateClinicRequest Update(string name, bool isActive = true) =>
        new(name, "نور", "Riyadh", "Al Olaya", 24.69, 46.68, isActive);

    private async Task<PagedResponse<ClinicResponse>> SearchAsync(string query) =>
        await ReadAsync<PagedResponse<ClinicResponse>>(await GetAsync($"/clinics{query}"));
}
