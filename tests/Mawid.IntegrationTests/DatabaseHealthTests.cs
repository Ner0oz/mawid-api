using System.Net;
using Shouldly;
using Testcontainers.PostgreSql;
using Xunit;

namespace Mawid.IntegrationTests;

/// <summary>Runs the API against a real PostgreSQL container, so Docker must be running.</summary>
public sealed class DatabaseHealthTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public async ValueTask InitializeAsync() => await _postgres.StartAsync(TestContext.Current.CancellationToken);

    public ValueTask DisposeAsync() => _postgres.DisposeAsync();

    [Fact]
    public async Task Health_returns_200_when_database_is_reachable()
    {
        await using var factory = new ApiFactory(_postgres.GetConnectionString());
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/health", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
