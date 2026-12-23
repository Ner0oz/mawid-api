using System.Net;
using System.Net.Http.Json;
using Mawid.Api.Features.Auth;
using Mawid.Domain;
using Mawid.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Mawid.IntegrationTests;

public sealed class AuthTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    [Fact]
    public async Task Register_creates_a_patient()
    {
        var response = await PostAsync("/auth/register", Sara);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var user = await ReadAsync<UserResponse>(response);
        user.ShouldBe(new UserResponse(user.Id, Sara.Email, Sara.FullName, Sara.PhoneNumber, Roles.Patient));
    }

    [Fact]
    public async Task Register_ignores_a_role_sent_by_the_caller()
    {
        var response = await PostAsync("/auth/register", new { Sara.Email, Sara.Password, Sara.FullName, Sara.PhoneNumber, Role = Roles.Admin });

        (await ReadAsync<UserResponse>(response)).Role.ShouldBe(Roles.Patient);
    }

    [Fact]
    public async Task Register_with_a_taken_email_returns_409_whatever_its_case()
    {
        await PostAsync("/auth/register", Sara);

        var response = await PostAsync("/auth/register", Sara with { Email = "SARA@example.com" });

        await ShouldBeProblemAsync(response, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Parallel_registrations_with_one_email_create_one_account()
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => PostAsync("/auth/register", Sara)));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(9);
    }

    [Fact]
    public async Task Register_with_invalid_input_returns_an_error_per_field()
    {
        var response = await PostAsync("/auth/register", new RegisterRequest("not-an-email", "short", "", "0500000001"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(Cancellation);
        problem!.Errors.Keys.ShouldBe(["Email", "Password", "FullName", "PhoneNumber"], ignoreOrder: true);
    }

    [Fact]
    public async Task Register_with_an_empty_object_returns_400()
    {
        var response = await PostAsync("/auth/register", new { });

        await ShouldBeProblemAsync(response, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Login_returns_a_token_that_opens_my_profile()
    {
        var tokens = await RegisterAndLoginAsync();

        var me = await ReadAsync<UserResponse>(await GetAsync("/me", tokens.AccessToken));

        me.Email.ShouldBe(Sara.Email);
        me.Role.ShouldBe(Roles.Patient);
    }

    [Fact]
    public async Task Login_answers_a_wrong_password_and_an_unknown_email_the_same_way()
    {
        await PostAsync("/auth/register", Sara);

        var wrongPassword = await PostAsync("/auth/login", new LoginRequest(Sara.Email, "wrong password"));
        var unknownEmail = await PostAsync("/auth/login", new LoginRequest("nobody@example.com", Password));

        var first = await ShouldBeProblemAsync(wrongPassword, HttpStatusCode.Unauthorized);
        var second = await ShouldBeProblemAsync(unknownEmail, HttpStatusCode.Unauthorized);
        first.Detail.ShouldBe(second.Detail);
    }

    [Fact]
    public async Task Profile_without_a_token_returns_401() =>
        await ShouldBeProblemAsync(await GetAsync("/me"), HttpStatusCode.Unauthorized);

    [Fact]
    public async Task Access_token_works_for_15_minutes_then_returns_401()
    {
        var tokens = await RegisterAndLoginAsync();

        Clock.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(1));
        (await GetAsync("/me", tokens.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.OK);

        Clock.Advance(TimeSpan.FromSeconds(1));
        await ShouldBeProblemAsync(await GetAsync("/me", tokens.AccessToken), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_returns_a_new_pair_after_the_access_token_expired()
    {
        var old = await RegisterAndLoginAsync();
        Clock.Advance(TimeSpan.FromHours(1));

        var renewed = await ReadAsync<TokenResponse>(await RefreshAsync(old));

        renewed.RefreshToken.ShouldNotBe(old.RefreshToken);
        (await GetAsync("/me", renewed.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Refresh_token_works_only_once_even_in_parallel()
    {
        var tokens = await RegisterAndLoginAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => RefreshAsync(tokens)));

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Unauthorized).ShouldBe(9);
    }

    [Fact]
    public async Task Refresh_token_expires_after_14_days()
    {
        var tokens = await RegisterAndLoginAsync();
        Clock.Advance(TimeSpan.FromDays(14));

        await ShouldBeProblemAsync(await RefreshAsync(tokens), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_token_is_stored_only_as_a_hash()
    {
        var tokens = await RegisterAndLoginAsync();

        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var stored = await scope.ServiceProvider.GetRequiredService<MawidDbContext>().RefreshTokens.SingleAsync(Cancellation);

        stored.TokenHash.Length.ShouldBe(64);
        stored.TokenHash.ShouldNotBe(tokens.RefreshToken);
    }

    [Theory]
    [InlineData("/api/v1/auth/login")]
    [InlineData("/api/v1/auth/register")]
    public async Task Sixth_attempt_in_a_minute_returns_429(string path)
    {
        await using var factory = new ApiFactory(Fixture.ConnectionString, authRequestsPerMinute: 5);
        using var client = factory.CreateClient();

        for (var i = 0; i < 5; i++)
        {
            (await client.PostAsJsonAsync(path, new { }, Cancellation)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        var response = await client.PostAsJsonAsync(path, new { }, Cancellation);

        await ShouldBeProblemAsync(response, HttpStatusCode.TooManyRequests);
        response.Headers.RetryAfter.ShouldNotBeNull();
    }

    private Task<HttpResponseMessage> RefreshAsync(TokenResponse tokens) =>
        PostAsync("/auth/refresh", new RefreshRequest(tokens.RefreshToken));

    private static async Task<ProblemDetails> ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        response.StatusCode.ShouldBe(status);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        return (await response.Content.ReadFromJsonAsync<ProblemDetails>(Cancellation))!;
    }
}
