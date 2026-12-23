using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mawid.Api.Features.Appointments;
using Mawid.Api.Features.Auth;
using Mawid.Api.Features.Clinics;
using Mawid.Api.Features.Doctors;
using Mawid.Domain;
using Mawid.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;

namespace Mawid.IntegrationTests;

/// <summary>Base class for tests that need the database. Each test starts with empty tables.</summary>
[Collection(DatabaseTests.Name)]
public abstract class IntegrationTest(DatabaseFixture fixture) : IAsyncLifetime
{
    protected const string Password = "correct horse battery";

    protected static readonly RegisterRequest Sara = new("sara@example.com", Password, "Sara Ali", "+966500000001");

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    protected DatabaseFixture Fixture { get; } = fixture;

    protected HttpClient Client { get; } = fixture.Factory.CreateClient();

    protected FakeTimeProvider Clock => Fixture.Factory.Clock;

    protected static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await Fixture.ResetAsync();

    public ValueTask DisposeAsync()
    {
        Client.Dispose();
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    protected Task<HttpResponseMessage> GetAsync(string path, string? accessToken = null) =>
        SendAsync(HttpMethod.Get, path, null, accessToken);

    protected Task<HttpResponseMessage> PostAsync(string path, object? body, string? accessToken = null) =>
        SendAsync(HttpMethod.Post, path, body, accessToken);

    protected Task<HttpResponseMessage> PutAsync(string path, object body, string? accessToken = null) =>
        SendAsync(HttpMethod.Put, path, body, accessToken);

    protected static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(Cancellation);
        response.IsSuccessStatusCode.ShouldBeTrue($"{(int)response.StatusCode} {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }

    protected static async Task<ProblemDetails> ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        response.StatusCode.ShouldBe(status);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        return (await response.Content.ReadFromJsonAsync<ProblemDetails>(Cancellation))!;
    }

    protected static async Task ShouldHaveFieldErrorsAsync(HttpResponseMessage response, params string[] fields)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(Cancellation);
        problem!.Errors.Keys.ShouldBe(fields, ignoreOrder: true);
    }

    protected async Task<TokenResponse> RegisterAndLoginAsync()
    {
        (await PostAsync("/auth/register", Sara)).EnsureSuccessStatusCode();
        return await LoginAsync(Sara.Email);
    }

    protected async Task<TokenResponse> LoginAsync(string email) =>
        await ReadAsync<TokenResponse>(await PostAsync("/auth/login", new LoginRequest(email, Password)));

    protected async Task RegisterAsync(string email) =>
        (await PostAsync("/auth/register", Sara with { Email = email })).EnsureSuccessStatusCode();

    protected async Task<string> CreateAdminAsync()
    {
        const string email = "admin@example.com";
        await RegisterAsync(email);
        await using (var scope = Fixture.Factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var user = (await users.FindByEmailAsync(email))!;
            (await users.RemoveFromRoleAsync(user, Roles.Patient)).Succeeded.ShouldBeTrue();
            (await users.AddToRoleAsync(user, Roles.Admin)).Succeeded.ShouldBeTrue();
        }

        return (await LoginAsync(email)).AccessToken;
    }

    protected static CreateClinicRequest ClinicRequest(string staffEmail, string name = "Noor Clinic", string city = "Riyadh") =>
        new(name, "عيادة نور", city, "Al Olaya", 24.69, 46.68, staffEmail);

    /// <summary>Creates a clinic through the API and returns it with a token for its staff account.</summary>
    protected async Task<(Guid ClinicId, string StaffToken)> CreateClinicAsync(
        string adminToken, string staffEmail, string name = "Noor Clinic", string city = "Riyadh")
    {
        await RegisterAsync(staffEmail);
        var clinic = await ReadAsync<ClinicResponse>(await PostAsync("/clinics", ClinicRequest(staffEmail, name, city), adminToken));
        return (clinic.Id, (await LoginAsync(staffEmail)).AccessToken);
    }

    protected async Task<Guid> CreateDoctorAsync(Guid clinicId, string staffToken, Specialty specialty = Specialty.General) =>
        (await ReadAsync<DoctorResponse>(await PostAsync(
            $"/clinics/{clinicId}/doctors", new CreateDoctorRequest("Dr Huda Salem", "د. هدى سالم", specialty), staffToken))).Id;

    protected async Task<ServiceResponse> CreateServiceAsync(Guid doctorId, string staffToken, int minutes = 30, int fee = 20_000) =>
        await ReadAsync<ServiceResponse>(await PostAsync(
            $"/doctors/{doctorId}/services", new CreateServiceRequest("First visit", "زيارة أولى", minutes, fee), staffToken));

    /// <summary>A doctor who works 09:00 to 12:00 every day, with one 30-minute service.</summary>
    protected async Task<(Guid DoctorId, Guid ServiceId, string StaffToken)> CreateDoctorWithHoursAsync()
    {
        var (clinicId, staff) = await CreateClinicAsync(await CreateAdminAsync(), "staff@example.com");
        var (doctorId, serviceId) = await AddDoctorWithHoursAsync(clinicId, staff);
        return (doctorId, serviceId, staff);
    }

    protected async Task<(Guid DoctorId, Guid ServiceId)> AddDoctorWithHoursAsync(Guid clinicId, string staff)
    {
        var doctorId = await CreateDoctorAsync(clinicId, staff);
        var shifts = Enum.GetValues<DayOfWeek>().Select(day => new Shift(day, new TimeOnly(9, 0), new TimeOnly(12, 0))).ToList();
        await ReadAsync<List<Shift>>(await PutAsync($"/doctors/{doctorId}/working-hours", new SetWorkingHoursRequest(shifts), staff));
        return (doctorId, (await CreateServiceAsync(doctorId, staff)).Id);
    }

    private DateOnly? _day;

    /// <summary>A day next week. Fixed on first use, so it stays the same when a test moves the clock.</summary>
    protected DateOnly Day => _day ??= RiyadhTime.DateOf(Clock.GetUtcNow()).AddDays(7);

    protected DateTimeOffset At(int hour, int minute) => RiyadhTime.ToUtc(Day, new TimeOnly(hour, minute));

    protected async Task<string> CreatePatientAsync(string? email = null)
    {
        email ??= Sara.Email;
        await RegisterAsync(email);
        return (await LoginAsync(email)).AccessToken;
    }

    protected Task<HttpResponseMessage> BookAsync(Guid doctorId, Guid serviceId, DateTimeOffset startsAt, string token, string? key = null) =>
        SendAsync(HttpMethod.Post, "/appointments", new BookAppointmentRequest(doctorId, serviceId, startsAt), token, key);

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string path, object? body, string? accessToken, string? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(method, $"/api/v1{path}");
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType(), options: Json);
        }

        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        return await Client.SendAsync(request, Cancellation);
    }
}
