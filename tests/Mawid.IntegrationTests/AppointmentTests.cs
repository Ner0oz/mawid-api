using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Mawid.Api.Common;
using Mawid.Api.Features.Appointments;
using Mawid.Api.Features.Availability;
using Mawid.Domain;
using Mawid.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;
using Xunit;

namespace Mawid.IntegrationTests;

public sealed class AppointmentTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    [Fact]
    public async Task Booking_holds_the_time_and_removes_it_from_availability()
    {
        var (doctorId, serviceId, _) = await CreateDoctorWithHoursAsync();
        var patient = await CreatePatientAsync();

        var response = await BookAsync(doctorId, serviceId, At(10, 0), patient);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var appointment = await ReadAsync<AppointmentResponse>(response);
        appointment.Status.ShouldBe(AppointmentStatus.Held);
        appointment.HoldExpiresAtUtc.ShouldBe(Clock.GetUtcNow().AddMinutes(10));
        response.Headers.Location!.ToString().ShouldBe($"/api/v1/appointments/{appointment.Id}");
        // The visit is 30 minutes, so starts from 09:45 to 10:15 would overlap it.
        var free = await GetFreeTimesAsync(doctorId, serviceId);
        free.ShouldContain(At(9, 30));
        free.ShouldContain(At(10, 30));
        free.ShouldNotContain(At(9, 45));
        free.ShouldNotContain(At(10, 0));
        free.ShouldNotContain(At(10, 15));
    }

    [Fact]
    public async Task Overlapping_appointment_returns_409_and_back_to_back_ones_succeed()
    {
        var (doctorId, longVisit, staff) = await CreateDoctorWithHoursAsync();
        var shortVisit = (await CreateServiceAsync(doctorId, staff, minutes: 15)).Id;
        await BookAsync(doctorId, longVisit, At(10, 0), await CreatePatientAsync("1@example.com"));
        var patient = await CreatePatientAsync("2@example.com");

        await ShouldBeProblemAsync(await BookAsync(doctorId, shortVisit, At(10, 15), patient), HttpStatusCode.Conflict);
        (await BookAsync(doctorId, shortVisit, At(9, 45), patient)).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BookAsync(doctorId, shortVisit, At(10, 30), patient)).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Twenty_parallel_overlapping_requests_book_exactly_one()
    {
        var (doctorId, serviceId, _) = await CreateDoctorWithHoursAsync();
        var patients = new List<string>();
        for (var i = 0; i < 20; i++)
        {
            patients.Add(await CreatePatientAsync($"{i}@example.com"));
        }

        // Different starts that all overlap 10:00 to 10:15.
        var responses = await Task.WhenAll(patients.Select((patient, i) =>
            BookAsync(doctorId, serviceId, At(9, 45).AddMinutes(i % 2 * 15), patient)));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(19);
    }

    [Fact]
    public async Task Database_itself_refuses_overlapping_appointments()
    {
        var (doctorId, serviceId, _) = await CreateDoctorWithHoursAsync();
        await CreatePatientAsync("1@example.com");
        await CreatePatientAsync("2@example.com");
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MawidDbContext>();
        var service = await db.Services.SingleAsync(s => s.Id == serviceId && s.DoctorId == doctorId, Cancellation);
        var patients = await db.Users.Where(u => u.Email == "1@example.com" || u.Email == "2@example.com").Select(u => u.Id).ToListAsync(Cancellation);
        db.Appointments.Add(Appointment.Book(service, patients[0], At(10, 0), Clock.GetUtcNow(), null));
        db.Appointments.Add(Appointment.Book(service, patients[1], At(10, 15), Clock.GetUtcNow(), null));

        var exception = await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(Cancellation));

        var violation = exception.InnerException.ShouldBeOfType<PostgresException>();
        violation.SqlState.ShouldBe(PostgresErrorCodes.ExclusionViolation);
        violation.ConstraintName.ShouldBe(AppointmentConfiguration.DoctorOverlapConstraint);
    }

    [Fact]
    public async Task Patient_cannot_see_two_doctors_at_the_same_time()
    {
        var (doctorId, serviceId, staff) = await CreateDoctorWithHoursAsync();
        var clinicId = (await ReadAsync<PagedResponse<Api.Features.Clinics.ClinicResponse>>(await GetAsync("/clinics"))).Items.Single().Id;
        var (otherDoctor, otherService) = await AddDoctorWithHoursAsync(clinicId, staff);
        var patient = await CreatePatientAsync();
        await BookAsync(doctorId, serviceId, At(10, 0), patient);

        var problem = await ShouldBeProblemAsync(await BookAsync(otherDoctor, otherService, At(10, 15), patient), HttpStatusCode.Conflict);

        problem.Detail.ShouldBe("You already have an appointment at this time.");
    }

    [Theory]
    [InlineData(8, 0)]
    [InlineData(10, 5)]
    [InlineData(11, 45)]
    public async Task Start_outside_working_hours_or_off_the_grid_is_rejected(int hour, int minute)
    {
        var (doctorId, serviceId, _) = await CreateDoctorWithHoursAsync();

        await ShouldHaveFieldErrorsAsync(await BookAsync(doctorId, serviceId, At(hour, minute), await CreatePatientAsync()), "StartsAt");
    }

    [Fact]
    public async Task Start_at_the_edge_of_the_calendar_is_rejected()
    {
        var (doctorId, serviceId, _) = await CreateDoctorWithHoursAsync();
        var patient = await CreatePatientAsync();

        await ShouldHaveFieldErrorsAsync(await BookAsync(doctorId, serviceId, DateTimeOffset.MaxValue, patient), "StartsAt");
        await ShouldHaveFieldErrorsAsync(await BookAsync(doctorId, serviceId, DateTimeOffset.MinValue.AddDays(1), patient), "StartsAt");
    }

    [Fact]
    public async Task Same_idempotency_key_books_once_even_in_parallel()
    {
        var (doctorId, serviceId, _) = await CreateDoctorWithHoursAsync();
        var patient = await CreatePatientAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => BookAsync(doctorId, serviceId, At(10, 0), patient, "tap-1")));

        var appointments = await Task.WhenAll(responses.Select(ReadAsync<AppointmentResponse>));
        appointments.Select(a => a.Id).Distinct().ShouldHaveSingleItem();
        await ShouldBeProblemAsync(await BookAsync(doctorId, serviceId, At(11, 0), patient, "tap-1"), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Expired_hold_frees_the_time_before_the_background_job_runs()
    {
        var (doctorId, serviceId, _) = await CreateDoctorWithHoursAsync();
        await BookAsync(doctorId, serviceId, At(10, 0), await CreatePatientAsync("1@example.com"));
        Clock.Advance(TimeSpan.FromMinutes(10));

        (await GetFreeTimesAsync(doctorId, serviceId)).ShouldContain(At(10, 0));
        (await BookAsync(doctorId, serviceId, At(10, 0), await CreatePatientAsync("2@example.com"))).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Background_job_expires_only_holds_that_ran_out()
    {
        var (doctorId, serviceId, _) = await CreateDoctorWithHoursAsync();
        var patient = await CreatePatientAsync();
        var old = await ReadAsync<AppointmentResponse>(await BookAsync(doctorId, serviceId, At(9, 0), patient));
        Clock.Advance(TimeSpan.FromMinutes(9));
        patient = (await LoginAsync(Sara.Email)).AccessToken;
        var recent = await ReadAsync<AppointmentResponse>(await BookAsync(doctorId, serviceId, At(10, 0), patient));
        Clock.Advance(TimeSpan.FromMinutes(1));

        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MawidDbContext>();
        (await db.Appointments.ExpireHoldsAsync(Clock.GetUtcNow(), Cancellation)).ShouldBe(1);

        (await GetAppointmentAsync(old.Id, patient)).Status.ShouldBe(AppointmentStatus.Expired);
        (await GetAppointmentAsync(recent.Id, patient)).Status.ShouldBe(AppointmentStatus.Held);
    }

    [Fact]
    public async Task Cancelling_frees_the_time_and_works_once()
    {
        var (doctorId, serviceId, _) = await CreateDoctorWithHoursAsync();
        var patient = await CreatePatientAsync();
        var booked = await ReadAsync<AppointmentResponse>(await BookAsync(doctorId, serviceId, At(10, 0), patient));

        var cancelled = await ReadAsync<AppointmentResponse>(await PostAsync($"/appointments/{booked.Id}/cancel", null, patient));

        cancelled.Status.ShouldBe(AppointmentStatus.Cancelled);
        (await GetFreeTimesAsync(doctorId, serviceId)).ShouldContain(At(10, 0));
        await ShouldBeProblemAsync(await PostAsync($"/appointments/{booked.Id}/cancel", null, patient), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Another_patient_cannot_read_or_cancel_my_appointment()
    {
        var (doctorId, serviceId, _) = await CreateDoctorWithHoursAsync();
        var booked = await ReadAsync<AppointmentResponse>(await BookAsync(doctorId, serviceId, At(10, 0), await CreatePatientAsync()));
        var stranger = await CreatePatientAsync("stranger@example.com");

        await ShouldBeProblemAsync(await GetAsync($"/appointments/{booked.Id}", stranger), HttpStatusCode.NotFound);
        await ShouldBeProblemAsync(await PostAsync($"/appointments/{booked.Id}/cancel", null, stranger), HttpStatusCode.NotFound);
        (await ReadAsync<PagedResponse<AppointmentResponse>>(await GetAsync("/appointments/mine", stranger))).TotalCount.ShouldBe(0);
    }

    [Fact]
    public async Task Staff_of_another_clinic_see_nothing()
    {
        var (doctorId, serviceId, staff) = await CreateDoctorWithHoursAsync();
        var booked = await ReadAsync<AppointmentResponse>(await BookAsync(doctorId, serviceId, At(10, 0), await CreatePatientAsync()));
        var (_, otherStaff) = await CreateClinicAsync((await LoginAsync("admin@example.com")).AccessToken, "other@example.com");
        var dayView = $"/clinics/{booked.ClinicId}/appointments?date={Day:yyyy-MM-dd}";

        await ShouldBeProblemAsync(await GetAsync($"/appointments/{booked.Id}", otherStaff), HttpStatusCode.NotFound);
        await ShouldBeProblemAsync(await PostAsync($"/appointments/{booked.Id}/status", new ChangeStatusRequest(AppointmentStatus.CheckedIn), otherStaff), HttpStatusCode.NotFound);
        await ShouldBeProblemAsync(await GetAsync(dayView, otherStaff), HttpStatusCode.NotFound);

        var seen = (await ReadAsync<PagedResponse<ClinicAppointmentResponse>>(await GetAsync(dayView, staff))).Items.ShouldHaveSingleItem();
        seen.Appointment.Id.ShouldBe(booked.Id);
        seen.Patient.ShouldBe(new PatientResponse(Sara.FullName, Sara.PhoneNumber, Sara.Email));
    }

    [Fact]
    public async Task Staff_check_in_and_complete_a_confirmed_visit()
    {
        var (doctorId, _, staff) = await CreateDoctorWithHoursAsync();
        var freeVisit = (await CreateServiceAsync(doctorId, staff, fee: 0)).Id;
        var patient = await CreatePatientAsync();
        var booked = await ReadAsync<AppointmentResponse>(await BookAsync(doctorId, freeVisit, At(10, 0), patient));
        booked.Status.ShouldBe(AppointmentStatus.Confirmed);
        var path = $"/appointments/{booked.Id}/status";

        await ShouldBeProblemAsync(await PostAsync(path, new ChangeStatusRequest(AppointmentStatus.CheckedIn), patient), HttpStatusCode.Forbidden);
        await ShouldBeProblemAsync(await PostAsync(path, new ChangeStatusRequest(AppointmentStatus.Completed), staff), HttpStatusCode.Conflict);
        await ShouldHaveFieldErrorsAsync(await PostAsync(path, new ChangeStatusRequest(AppointmentStatus.Confirmed), staff), "Status");
        await ReadAsync<AppointmentResponse>(await PostAsync(path, new ChangeStatusRequest(AppointmentStatus.CheckedIn), staff));
        (await ReadAsync<AppointmentResponse>(await PostAsync(path, new ChangeStatusRequest(AppointmentStatus.Completed), staff)))
            .Status.ShouldBe(AppointmentStatus.Completed);
    }

    [Fact]
    public async Task My_list_shows_upcoming_first_then_the_most_recent_past()
    {
        var (doctorId, _, staff) = await CreateDoctorWithHoursAsync();
        var visit = (await CreateServiceAsync(doctorId, staff, fee: 0)).Id;
        var patient = await CreatePatientAsync();
        var ids = new List<Guid>();
        foreach (var day in new[] { 0, 1, 2, 3 })
        {
            ids.Add((await ReadAsync<AppointmentResponse>(await BookAsync(doctorId, visit, At(10, 0).AddDays(day), patient))).Id);
        }

        Clock.Advance(At(12, 0).AddDays(1) - Clock.GetUtcNow());
        patient = (await LoginAsync(Sara.Email)).AccessToken;

        var mine = await ReadAsync<PagedResponse<AppointmentResponse>>(await GetAsync("/appointments/mine", patient));
        mine.Items.Select(a => a.Id).ShouldBe([ids[2], ids[3], ids[1], ids[0]]);
    }

    private DateOnly? _day;

    // Fixed on first use, so it stays the same when a test moves the clock.
    private DateOnly Day => _day ??= RiyadhTime.DateOf(Clock.GetUtcNow()).AddDays(7);

    private DateTimeOffset At(int hour, int minute) => RiyadhTime.ToUtc(Day, new TimeOnly(hour, minute));

    private async Task<string> CreatePatientAsync(string? email = null)
    {
        email ??= Sara.Email;
        await RegisterAsync(email);
        return (await LoginAsync(email)).AccessToken;
    }

    private async Task<AppointmentResponse> GetAppointmentAsync(Guid id, string token) =>
        await ReadAsync<AppointmentResponse>(await GetAsync($"/appointments/{id}", token));

    private async Task<IReadOnlyList<DateTimeOffset>> GetFreeTimesAsync(Guid doctorId, Guid serviceId) =>
        (await ReadAsync<AvailabilityResponse>(await GetAsync(
            $"/doctors/{doctorId}/availability?serviceId={serviceId}&date={Day:yyyy-MM-dd}"))).StartTimesUtc;

    private async Task<HttpResponseMessage> BookAsync(Guid doctorId, Guid serviceId, DateTimeOffset startsAt, string token, string? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/appointments")
        {
            Content = JsonContent.Create(new BookAppointmentRequest(doctorId, serviceId, startsAt)),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return await Client.SendAsync(request, Cancellation);
    }
}
