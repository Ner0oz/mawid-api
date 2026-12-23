using System.Net;
using System.Net.Http.Json;
using Shouldly;
using Xunit;

namespace Mawid.IntegrationTests;

/// <summary>Invalid login bodies are rejected before the database is used, so these run without Docker.</summary>
public sealed class ProxyTests
{
    private const string NoDatabase = "Host=127.0.0.1;Port=1";

    [Fact]
    public async Task Each_client_behind_the_proxy_has_its_own_rate_limit()
    {
        await using var factory = new ApiFactory(NoDatabase, authRequestsPerMinute: 1, clientIpHeader: "CF-Connecting-IP");
        using var client = factory.CreateClient();

        (await LoginFromAsync(client, "203.0.113.1")).ShouldBe(HttpStatusCode.BadRequest);
        (await LoginFromAsync(client, "203.0.113.1")).ShouldBe(HttpStatusCode.TooManyRequests);
        (await LoginFromAsync(client, "203.0.113.2")).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Client_ip_header_is_ignored_unless_configured()
    {
        await using var factory = new ApiFactory(NoDatabase, authRequestsPerMinute: 1);
        using var client = factory.CreateClient();

        (await LoginFromAsync(client, "203.0.113.1")).ShouldBe(HttpStatusCode.BadRequest);
        (await LoginFromAsync(client, "203.0.113.2")).ShouldBe(HttpStatusCode.TooManyRequests);
    }

    private static async Task<HttpStatusCode> LoginFromAsync(HttpClient client, string ip)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { }) };
        request.Headers.Add("CF-Connecting-IP", ip);
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }
}
