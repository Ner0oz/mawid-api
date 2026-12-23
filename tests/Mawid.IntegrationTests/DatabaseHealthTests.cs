using System.Net;
using Shouldly;
using Xunit;

namespace Mawid.IntegrationTests;

public sealed class DatabaseHealthTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    [Fact]
    public async Task Health_returns_200_when_database_is_reachable()
    {
        var response = await Client.GetAsync(new Uri("/health", UriKind.Relative), Cancellation);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
