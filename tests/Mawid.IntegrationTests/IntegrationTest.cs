using System.Net.Http.Headers;
using System.Net.Http.Json;
using Mawid.Api.Features.Auth;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Mawid.IntegrationTests;

/// <summary>Base class for tests that need the database. Each test starts with empty tables.</summary>
[Collection(DatabaseTests.Name)]
public abstract class IntegrationTest(DatabaseFixture fixture) : IAsyncLifetime
{
    protected const string Password = "correct horse battery";

    protected static readonly RegisterRequest Sara = new("sara@example.com", Password, "Sara Ali", "+966500000001");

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

    protected Task<HttpResponseMessage> PostAsync<T>(string path, T body) =>
        Client.PostAsJsonAsync($"/api/v1{path}", body, Cancellation);

    protected async Task<HttpResponseMessage> GetAsync(string path, string? accessToken = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1{path}");
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return await Client.SendAsync(request, Cancellation);
    }

    protected static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(Cancellation))!;
    }

    protected async Task<TokenResponse> RegisterAndLoginAsync()
    {
        (await PostAsync("/auth/register", Sara)).EnsureSuccessStatusCode();
        return await ReadAsync<TokenResponse>(await PostAsync("/auth/login", new LoginRequest(Sara.Email, Password)));
    }
}
