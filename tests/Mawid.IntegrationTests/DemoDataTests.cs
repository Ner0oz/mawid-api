using Mawid.Api.Common;
using Mawid.Api.Features.Auth;
using Mawid.Api.Features.Clinics;
using Mawid.Domain;
using Mawid.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Mawid.IntegrationTests;

public sealed class DemoDataTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    [Fact]
    public async Task Seeding_twice_adds_the_clinics_and_accounts_once()
    {
        await SeedAsync(Password);
        await SeedAsync(Password);

        (await ReadAsync<PagedResponse<ClinicResponse>>(await GetAsync("/clinics"))).TotalCount.ShouldBe(3);
        foreach (var (email, role) in new[] { ("admin", Roles.Admin), ("staff", Roles.ClinicStaff), ("doctor", Roles.Doctor), ("patient", Roles.Patient) })
        {
            var token = (await LoginAsync($"{email}@demo.example")).AccessToken;
            (await ReadAsync<UserResponse>(await GetAsync("/me", token))).Role.ShouldBe(role);
        }
    }

    [Fact]
    public async Task Seeding_without_a_password_creates_no_accounts()
    {
        await SeedAsync(null);

        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<MawidDbContext>().Users.AnyAsync(Cancellation)).ShouldBeFalse();
    }

    private async Task SeedAsync(string? password)
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DemoData>().SeedAsync(password, Cancellation);
    }
}
