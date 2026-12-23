using System.Net;
using Mawid.Api.Features.Doctors;
using Mawid.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Mawid.IntegrationTests;

public sealed class DoctorTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    private static readonly SetWorkingHoursRequest SundayWithBreak = new(
    [
        new Shift(DayOfWeek.Sunday, new TimeOnly(9, 0), new TimeOnly(12, 0)),
        new Shift(DayOfWeek.Sunday, new TimeOnly(13, 0), new TimeOnly(17, 0)),
    ]);

    [Fact]
    public async Task Working_hours_are_replaced_even_when_sent_in_parallel()
    {
        var (doctorId, staff) = await CreateDoctorAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => PutAsync($"/doctors/{doctorId}/working-hours", SundayWithBreak, staff)));

        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.OK);
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<MawidDbContext>().WorkingHours.CountAsync(Cancellation)).ShouldBe(2);
    }

    [Fact]
    public async Task Overlapping_or_missing_shifts_are_rejected()
    {
        var (doctorId, staff) = await CreateDoctorAsync();
        var overlapping = new SetWorkingHoursRequest(
        [
            new Shift(DayOfWeek.Sunday, new TimeOnly(9, 0), new TimeOnly(12, 0)),
            new Shift(DayOfWeek.Sunday, new TimeOnly(11, 45), new TimeOnly(17, 0)),
        ]);

        await ShouldHaveFieldErrorsAsync(await PutAsync($"/doctors/{doctorId}/working-hours", overlapping, staff), "Shifts");
        await ShouldHaveFieldErrorsAsync(await PutAsync($"/doctors/{doctorId}/working-hours", new { }, staff), "Shifts");
    }

    [Fact]
    public async Task Shift_errors_name_the_shift_and_field()
    {
        var (doctorId, staff) = await CreateDoctorAsync();
        var request = new SetWorkingHoursRequest([new Shift(DayOfWeek.Sunday, new TimeOnly(9, 10), new TimeOnly(9, 0))]);

        await ShouldHaveFieldErrorsAsync(
            await PutAsync($"/doctors/{doctorId}/working-hours", request, staff), "Shifts[0].StartsAt", "Shifts[0].EndsAt");
    }

    [Theory]
    [InlineData(20, 100, "DurationMinutes")]
    [InlineData(0, 100, "DurationMinutes")]
    [InlineData(30, -1, "FeeHalalas")]
    public async Task Service_with_a_bad_length_or_fee_is_rejected(int minutes, int fee, string field)
    {
        var (doctorId, staff) = await CreateDoctorAsync();

        await ShouldHaveFieldErrorsAsync(
            await PostAsync($"/doctors/{doctorId}/services", new CreateServiceRequest("Visit", "زيارة", minutes, fee), staff), field);
    }

    [Fact]
    public async Task Time_off_sent_in_riyadh_time_is_stored_in_utc()
    {
        var (doctorId, staff) = await CreateDoctorAsync();
        var start = new DateTimeOffset(2027, 1, 20, 9, 0, 0, TimeSpan.FromHours(3));

        var saved = await ReadAsync<TimeOffResponse>(await PostAsync(
            $"/doctors/{doctorId}/time-off", new CreateTimeOffRequest(start, start.AddDays(1), "Conference"), staff));

        saved.StartsAtUtc.ShouldBe(new DateTimeOffset(2027, 1, 20, 6, 0, 0, TimeSpan.Zero));
        saved.StartsAtUtc.Offset.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    public async Task Time_off_that_ends_before_it_starts_is_rejected()
    {
        var (doctorId, staff) = await CreateDoctorAsync();
        var now = Clock.GetUtcNow();

        await ShouldHaveFieldErrorsAsync(
            await PostAsync($"/doctors/{doctorId}/time-off", new CreateTimeOffRequest(now, now.AddHours(-1), null), staff), "EndsAt");
    }

    private async Task<(Guid DoctorId, string StaffToken)> CreateDoctorAsync()
    {
        var (clinicId, staff) = await CreateClinicAsync(await CreateAdminAsync(), "staff@example.com");
        return (await CreateDoctorAsync(clinicId, staff), staff);
    }
}
