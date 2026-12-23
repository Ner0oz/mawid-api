using System.Globalization;
using System.Net;
using Mawid.Api.Features.Availability;
using Mawid.Api.Features.Doctors;
using Mawid.Domain;
using Shouldly;
using Xunit;

namespace Mawid.IntegrationTests;

public sealed class AvailabilityTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    [Fact]
    public async Task Free_times_follow_working_hours_and_time_off()
    {
        var (doctorId, serviceId, staff) = await CreateDoctorWithHoursAsync();
        var day = NextWeek();
        var tenInRiyadh = RiyadhTime.ToUtc(day, new TimeOnly(10, 0));
        await PostAsync($"/doctors/{doctorId}/time-off", new CreateTimeOffRequest(tenInRiyadh, tenInRiyadh.AddHours(1), null), staff);

        var free = await ReadAsync<AvailabilityResponse>(await GetAvailabilityAsync(doctorId, serviceId, day));

        free.StartTimesUtc.ShouldBe(
        [
            tenInRiyadh.AddMinutes(-60), tenInRiyadh.AddMinutes(-45), tenInRiyadh.AddMinutes(-30),
            tenInRiyadh.AddMinutes(60), tenInRiyadh.AddMinutes(75), tenInRiyadh.AddMinutes(90),
        ]);
    }

    [Fact]
    public async Task Service_of_another_doctor_returns_404()
    {
        var (_, serviceId, _) = await CreateDoctorWithHoursAsync();

        await ShouldBeProblemAsync(await GetAvailabilityAsync(Guid.NewGuid(), serviceId, NextWeek()), HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("0001-01-01")]
    [InlineData("9999-12-31")]
    public async Task Date_out_of_range_is_rejected(string date) => await ShouldHaveFieldErrorsAsync(
        await GetAvailabilityAsync(Guid.NewGuid(), Guid.NewGuid(), DateOnly.Parse(date, CultureInfo.InvariantCulture)), "Date");

    private DateOnly NextWeek() => RiyadhTime.DateOf(Clock.GetUtcNow()).AddDays(7);

    private Task<HttpResponseMessage> GetAvailabilityAsync(Guid doctorId, Guid serviceId, DateOnly date) =>
        GetAsync($"/doctors/{doctorId}/availability?serviceId={serviceId}&date={date:yyyy-MM-dd}");
}
