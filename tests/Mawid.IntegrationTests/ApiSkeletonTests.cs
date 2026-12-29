using System.Net;
using Shouldly;
using Xunit;

namespace Mawid.IntegrationTests;

/// <summary>Checks that need no database, so they run without Docker.</summary>
public sealed class ApiSkeletonTests : IAsyncDisposable
{
    // Nothing listens on port 1, so connections are refused.
    private readonly ApiFactory _factory = new("Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=2");

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task Health_returns_503_when_database_is_unreachable()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync(new Uri("/health", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }

    [Theory]
    [InlineData("/openapi/v1.json")]
    [InlineData("/scalar")]
    [InlineData("/pay.html")]
    public async Task Api_docs_are_served(string path)
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Api_docs_have_a_readable_title()
    {
        using var client = _factory.CreateClient();

        var document = await client.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);

        document.ShouldContain("\"title\": \"Mawid API\"");
    }
}
