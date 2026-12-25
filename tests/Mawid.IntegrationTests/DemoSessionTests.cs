using System.Net;
using Mawid.Api.Common;
using Mawid.Api.Features.Appointments;
using Mawid.Api.Features.Clinics;
using Mawid.Api.Features.Demo;
using Mawid.Domain;
using Mawid.Infrastructure;
using Mawid.Infrastructure.Jobs;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Mawid.IntegrationTests;

public sealed class DemoSessionTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    private async Task<DemoSessionResponse> StartAsync() => await ReadAsync<DemoSessionResponse>(await PostAsync("/demo/sessions", null));

    private async Task<List<DoctorAppointmentResponse>> TodayAsync(DemoSessionResponse session) =>
        await ReadAsync<List<DoctorAppointmentResponse>>(await GetAsync(
            $"/appointments/assigned?date={RiyadhTime.DateOf(Clock.GetUtcNow()):yyyy-MM-dd}", session.Doctor.AccessToken));

    [Fact]
    public async Task A_visitor_can_try_both_sides_and_never_sees_another_visitor()
    {
        var (mine, other) = (await StartAsync(), await StartAsync());

        var visit = (await TodayAsync(mine)).ShouldHaveSingleItem().Appointment;
        visit.Status.ShouldBe(AppointmentStatus.Confirmed);
        (await GetAsync($"/appointments/{visit.Id}/health-record", mine.Doctor.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetAsync($"/appointments/{visit.Id}", mine.Patient.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await GetAsync($"/appointments/{visit.Id}", other.Patient.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await GetAsync($"/appointments/{visit.Id}/health-record", other.Doctor.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // The clinic opens by its id and can be booked, but isn't in the public search.
        var clinic = await ReadAsync<ClinicDetailResponse>(await GetAsync($"/clinics/{mine.ClinicId}"));
        var doctor = clinic.Doctors.ShouldHaveSingleItem();
        (await BookAsync(doctor.Id, doctor.Services[0].Id, At(10, 0), mine.Patient.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await ReadAsync<PagedResponse<ClinicResponse>>(await GetAsync("/clinics"))).TotalCount.ShouldBe(0);
    }

    [Fact]
    public async Task Everything_is_deleted_after_a_day_and_real_data_stays()
    {
        var session = await StartAsync();
        var clinic = await ReadAsync<ClinicDetailResponse>(await GetAsync($"/clinics/{session.ClinicId}"));
        await BookAsync(clinic.Doctors[0].Id, clinic.Doctors[0].Services[0].Id, At(10, 0), session.Patient.AccessToken);
        var (doctorId, serviceId, _) = await CreateDoctorWithHoursAsync();
        await BookAsync(doctorId, serviceId, At(9, 0), await CreatePatientAsync());
        // A demo patient can also book at a real clinic.
        (await BookAsync(doctorId, serviceId, At(11, 0), session.Patient.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.Created);
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MawidDbContext>();
        var users = await db.Users.CountAsync(Cancellation);

        await DemoCleanupJob.DeleteExpiredAsync(db, session.ExpiresAtUtc.AddTicks(-10), Cancellation);
        (await db.Users.CountAsync(Cancellation)).ShouldBe(users);

        await DemoCleanupJob.DeleteExpiredAsync(db, session.ExpiresAtUtc, Cancellation);
        (await db.Users.CountAsync(Cancellation)).ShouldBe(users - 2);
        (await db.Clinics.SingleAsync(Cancellation)).NameEn.ShouldBe("Noor Clinic");
        (await db.Appointments.SingleAsync(Cancellation)).DoctorId.ShouldBe(doctorId);
    }

    [Fact]
    public async Task Status_tells_the_website_when_MedLog_is_awake()
    {
        Fixture.Factory.MedLog.IsDown = true;
        (await ReadAsync<DemoStatusResponse>(await GetAsync("/demo/status"))).Ready.ShouldBeFalse();

        Fixture.Factory.MedLog.IsDown = false;
        (await ReadAsync<DemoStatusResponse>(await GetAsync("/demo/status"))).Ready.ShouldBeTrue();
    }

    [Fact]
    public async Task Sessions_are_off_unless_configured()
    {
        await using var factory = Fixture.Factory.WithWebHostBuilder(b => b.UseSetting("Demo:Sessions", "false"));
        using var client = factory.CreateClient();
        (await client.PostAsync(new Uri("/api/v1/demo/sessions", UriKind.Relative), null, Cancellation)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("2027-01-10T09:01:00Z", "2027-01-10T09:15:00Z")]
    [InlineData("2027-01-10T20:50:00Z", "2027-01-10T20:45:00Z")] // 23:50 in Riyadh
    [InlineData("2027-01-10T21:05:00Z", "2027-01-10T21:15:00Z")] // just after midnight there
    public void The_sample_visit_is_always_today_in_Riyadh(string now, string expected) =>
        DemoEndpoints.SampleVisitStart(DateTimeOffset.Parse(now, null)).ShouldBe(DateTimeOffset.Parse(expected, null));
}
