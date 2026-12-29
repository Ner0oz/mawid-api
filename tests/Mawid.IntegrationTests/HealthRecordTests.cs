using System.Net;
using System.Text;
using System.Text.Json;
using Mawid.Api.Features.Appointments;
using Mawid.Api.Features.Auth;
using Mawid.Api.Features.Doctors;
using Mawid.Api.Features.HealthRecords;
using Mawid.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Shouldly;
using Xunit;

namespace Mawid.IntegrationTests;

public sealed class HealthRecordTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    private sealed record Visit(Guid Id, string Patient, string Doctor, string Staff, Guid DoctorId, Guid ServiceId);

    private FakeMedLog MedLog => Fixture.Factory.MedLog;

    private static PrescribeRequest Prescription => new("Amoxicillin", "500 mg", "After food", ["08:00", "20:00"], 5);

    /// <summary>A confirmed free visit with a doctor who can sign in.</summary>
    private async Task<Visit> CreateVisitAsync()
    {
        var admin = await CreateAdminAsync();
        var (clinicId, staff) = await CreateClinicAsync(admin, "staff@example.com");
        var (doctorId, _) = await AddDoctorWithHoursAsync(clinicId, staff);
        var free = await CreateServiceAsync(doctorId, staff, minutes: 15, fee: 0);
        var doctor = await CreateDoctorAccountAsync(admin, doctorId, "doctor@example.com");
        var patient = await CreatePatientAsync();
        var visit = await ReadAsync<AppointmentResponse>(await BookAsync(doctorId, free.Id, At(10, 0), patient));
        visit.Status.ShouldBe(AppointmentStatus.Confirmed);
        visit.SharesHealthRecord.ShouldBeFalse();
        return new Visit(visit.Id, patient, doctor, staff, doctorId, free.Id);
    }

    private async Task<string> CreateDoctorAccountAsync(string admin, Guid doctorId, string email)
    {
        await RegisterAsync(email);
        (await PutAsync($"/doctors/{doctorId}/account", new LinkDoctorAccountRequest(email), admin)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        return (await LoginAsync(email)).AccessToken;
    }

    private Task<HttpResponseMessage> ShareAsync(Visit visit, bool shared = true) =>
        PutAsync($"/appointments/{visit.Id}/record-sharing", new SetSharingRequest(shared), visit.Patient);

    private Task<HttpResponseMessage> SetStatusAsync(Visit visit, AppointmentStatus status) =>
        PostAsync($"/appointments/{visit.Id}/status", new ChangeStatusRequest(status), visit.Doctor);

    private Task<HttpResponseMessage> ReadRecordAsync(Visit visit, string? token = null) =>
        GetAsync($"/appointments/{visit.Id}/health-record", token ?? visit.Doctor);

    private Task<HttpResponseMessage> PrescribeAsync(Visit visit, PrescribeRequest? request = null, string? token = null) =>
        PostAsync($"/appointments/{visit.Id}/prescriptions", request ?? Prescription, token ?? visit.Doctor);

    private static async Task<JsonWebToken> ShouldBeForMedLogAsync(string token, string audience, DateTimeOffset now)
    {
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = "mawid-api",
            ValidAudience = audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(FakeMedLog.SigningKey)),
            LifetimeValidator = (notBefore, expires, _, _) => notBefore <= now.UtcDateTime && expires > now.UtcDateTime,
        });
        result.IsValid.ShouldBeTrue(result.Exception?.Message);
        return (JsonWebToken)result.SecurityToken;
    }

    [Fact]
    public async Task The_doctor_sees_the_record_only_while_the_patient_shares_it()
    {
        var visit = await CreateVisitAsync();
        await ShouldBeProblemAsync(await ReadRecordAsync(visit), HttpStatusCode.Conflict);

        (await ReadAsync<AppointmentResponse>(await ShareAsync(visit))).SharesHealthRecord.ShouldBeTrue();
        var record = await ReadAsync<HealthRecordResponse>(await ReadRecordAsync(visit));
        record.Medications.ShouldHaveSingleItem().Name.ShouldBe("Warfarin");
        record.BloodPressure.ShouldHaveSingleItem().Value1.ShouldBe(130);

        await ReadAsync<AppointmentResponse>(await ShareAsync(visit, shared: false));
        await ShouldBeProblemAsync(await ReadRecordAsync(visit), HttpStatusCode.Conflict);
        MedLog.Requests.Count.ShouldBe(1); // refused requests never reach MedLog
    }

    [Fact]
    public async Task MedLog_is_told_who_the_patient_and_doctor_are_for_one_minute()
    {
        var visit = await CreateVisitAsync();
        await ShareAsync(visit);
        await ReadRecordAsync(visit);

        var (request, token) = MedLog.Requests.Single();
        request.ShouldBe($"GET {FakeMedLog.BaseUrl}/api/v1/clinic/record");
        var jwt = await ShouldBeForMedLogAsync(token, "medlog-visit", Clock.GetUtcNow());
        jwt.Subject.ShouldBe((await ReadAsync<UserResponse>(await GetAsync("/me", visit.Patient))).Id.ToString());
        jwt.GetClaim("name").Value.ShouldBe("Sara Ali");
        jwt.GetClaim("doctor").Value.ShouldBe("Dr Huda Salem");
        jwt.ValidTo.ShouldBe(Clock.GetUtcNow().UtcDateTime.AddMinutes(1));
    }

    [Fact]
    public async Task Nobody_but_the_visits_own_doctor_can_open_the_record()
    {
        var visit = await CreateVisitAsync();
        await ShareAsync(visit);
        var admin = (await LoginAsync("admin@example.com")).AccessToken;
        var (otherClinic, otherStaff) = await CreateClinicAsync(admin, "staff2@example.com", "Other Clinic");
        var otherDoctor = await CreateDoctorAccountAsync(admin, await CreateDoctorAsync(otherClinic, otherStaff), "doctor2@example.com");

        (await ReadRecordAsync(visit, otherDoctor)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await PrescribeAsync(visit, token: otherDoctor)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        foreach (var token in new[] { visit.Staff, visit.Patient, admin })
        {
            (await ReadRecordAsync(visit, token)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await PrescribeAsync(visit, token: token)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        // The doctor can't turn sharing on for the patient, and neither can another patient.
        (await PutAsync($"/appointments/{visit.Id}/record-sharing", new SetSharingRequest(true), visit.Doctor)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await PutAsync($"/appointments/{visit.Id}/record-sharing", new SetSharingRequest(true), await CreatePatientAsync("other@example.com")))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
        MedLog.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Prescribing_works_only_during_the_visit_and_access_ends_with_it()
    {
        var visit = await CreateVisitAsync();
        await ShareAsync(visit);
        await ShouldBeProblemAsync(await PrescribeAsync(visit), HttpStatusCode.Conflict);

        await ReadAsync<AppointmentResponse>(await SetStatusAsync(visit, AppointmentStatus.CheckedIn));
        (await ReadAsync<PrescribeResponse>(await PrescribeAsync(visit))).Doses.ShouldBe(10);

        await ReadAsync<AppointmentResponse>(await SetStatusAsync(visit, AppointmentStatus.Completed));
        await ShouldBeProblemAsync(await PrescribeAsync(visit), HttpStatusCode.Conflict);
        await ShouldBeProblemAsync(await ReadRecordAsync(visit), HttpStatusCode.Conflict);

        await ReadAsync<AppointmentResponse>(await ShareAsync(visit, shared: false));
        await ShouldBeProblemAsync(await ShareAsync(visit), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task A_clash_comes_back_as_a_problem_with_the_warnings()
    {
        var visit = await CreateVisitAsync();
        await ShareAsync(visit);
        await SetStatusAsync(visit, AppointmentStatus.CheckedIn);
        MedLog.Clashes = true;

        var problem = await ShouldBeProblemAsync(await PrescribeAsync(visit), HttpStatusCode.Conflict);
        ((JsonElement)problem.Extensions["warnings"]!)[0].GetProperty("with").GetString().ShouldBe("Warfarin");

        var accepted = await ReadAsync<PrescribeResponse>(await PrescribeAsync(visit, Prescription with { AcceptWarnings = true }));
        accepted.Saved.ShouldBeTrue();
        accepted.Warnings.ShouldHaveSingleItem().Severity.ShouldBe("high");
    }

    [Fact]
    public async Task Bad_prescriptions_get_an_error_for_each_field()
    {
        var visit = await CreateVisitAsync();

        await ShouldHaveFieldErrorsAsync(
            await PrescribeAsync(visit, new PrescribeRequest("", "", null, ["8am"], 0)), "Name", "Dosage", "Times", "Days");
    }

    [Fact]
    public async Task An_outage_at_MedLog_returns_503()
    {
        var visit = await CreateVisitAsync();
        await ShareAsync(visit);
        await SetStatusAsync(visit, AppointmentStatus.CheckedIn);
        MedLog.IsDown = true;

        await ShouldBeProblemAsync(await ReadRecordAsync(visit), HttpStatusCode.ServiceUnavailable);
        await ShouldBeProblemAsync(await PrescribeAsync(visit), HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task A_patient_gets_a_pass_for_their_own_record_that_Mawid_itself_refuses()
    {
        var visit = await CreateVisitAsync();
        var pass = await ReadAsync<MedLogTokenResponse>(await PostAsync("/me/medlog-token", null, visit.Patient));

        var jwt = await ShouldBeForMedLogAsync(pass.AccessToken, "medlog", Clock.GetUtcNow());
        jwt.Subject.ShouldBe((await ReadAsync<UserResponse>(await GetAsync("/me", visit.Patient))).Id.ToString());
        jwt.TryGetClaim("doctor", out _).ShouldBeFalse();
        jwt.TryGetClaim("demo_expires", out _).ShouldBeFalse();
        pass.ApiUrl.ShouldBe(FakeMedLog.BaseUrl);
        (await GetAsync("/me", pass.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await PostAsync("/me/medlog-token", null, visit.Doctor)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_doctors_day_lists_only_their_visits_without_contact_details()
    {
        var visit = await CreateVisitAsync();
        var other = await CreateDoctorAsync((await CreateClinicAsync(
            (await LoginAsync("admin@example.com")).AccessToken, "staff2@example.com", "Other Clinic")).ClinicId, (await LoginAsync("staff2@example.com")).AccessToken);
        other.ShouldNotBe(visit.DoctorId);

        var response = await GetAsync($"/appointments/assigned?date={Day:yyyy-MM-dd}", visit.Doctor);
        (await response.Content.ReadAsStringAsync(Cancellation)).ShouldNotContain(Sara.PhoneNumber);
        var day = await ReadAsync<List<DoctorAppointmentResponse>>(response);
        day.ShouldHaveSingleItem().PatientName.ShouldBe("Sara Ali");
        (await ReadAsync<List<DoctorAppointmentResponse>>(await GetAsync($"/appointments/assigned?date={Day.AddDays(1):yyyy-MM-dd}", visit.Doctor))).ShouldBeEmpty();
        (await GetAsync($"/appointments/assigned?date={Day:yyyy-MM-dd}", visit.Patient)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await PostAsync($"/appointments/{visit.Id}/cancel", null, visit.Doctor)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Only_an_admin_can_turn_an_account_into_a_doctors()
    {
        var visit = await CreateVisitAsync();
        var admin = (await LoginAsync("admin@example.com")).AccessToken;
        var path = $"/doctors/{visit.DoctorId}/account";

        (await PutAsync(path, new LinkDoctorAccountRequest("doctor@example.com"), visit.Staff)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        await ShouldHaveFieldErrorsAsync(await PutAsync(path, new LinkDoctorAccountRequest("nobody@example.com"), admin), "Email");
        await ShouldHaveFieldErrorsAsync(await PutAsync(path, new LinkDoctorAccountRequest("staff@example.com"), admin), "Email");
        (await PutAsync($"/doctors/{Guid.NewGuid()}/account", new LinkDoctorAccountRequest("doctor@example.com"), admin)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Without_settings_the_link_is_off_and_a_reused_key_stops_the_start()
    {
        var visit = await CreateVisitAsync();
        await using var off = Fixture.Factory.WithWebHostBuilder(b => b.UseSetting("MedLog:SigningKey", ""));
        using var client = off.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/me/medlog-token");
        request.Headers.Authorization = new("Bearer", visit.Patient);
        var response = await client.SendAsync(request, Cancellation);
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        // The website relies on this to say so instead of offering to try again.
        (await response.Content.ReadAsStringAsync(Cancellation)).ShouldContain("\"reason\":\"notConfigured\"");

        await using var reused = Fixture.Factory.WithWebHostBuilder(b => b.UseSetting("MedLog:SigningKey", "test-only-signing-key-that-is-long-enough"));
        Should.Throw<OptionsValidationException>(() => reused.Server).Message.ShouldContain("must differ");
    }
}
