using System.Net;
using System.Text;
using Mawid.Infrastructure.Payments;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace Mawid.IntegrationTests;

/// <summary>Checks the requests sent to Moyasar and how its answers are read, without the network.</summary>
public sealed class MoyasarGatewayTests
{
    private static readonly Guid Id = Guid.Parse("79cced57-9deb-4c4b-8f48-59c124f79688");

    [Theory]
    [InlineData("paid", GatewayStatus.Paid)]
    [InlineData("captured", GatewayStatus.Paid)]
    [InlineData("failed", GatewayStatus.Failed)]
    [InlineData("refunded", GatewayStatus.Refunded)]
    [InlineData("voided", GatewayStatus.Refunded)]
    [InlineData("initiated", GatewayStatus.Pending)]
    [InlineData("authorized", GatewayStatus.Pending)]
    public async Task Payment_is_read_with_our_id_from_its_metadata(string status, GatewayStatus expected)
    {
        var ours = Guid.NewGuid();
        using var server = new StubServer(HttpStatusCode.OK, Body(status, $$"""{ "mawid_payment_id": "{{ours}}" }"""));

        var payment = await Create(server).FindAsync(Id, TestContext.Current.CancellationToken);

        payment.ShouldBe(new GatewayPayment(Id, expected, 20_000, "SAR", ours));
        server.Requests.ShouldBe([$"GET https://api.moyasar.com/v1/payments/{Id} Basic {Convert.ToBase64String("sk_test_abc:"u8)}"]);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{ "mawid_payment_id": 5 }""")]
    [InlineData("""{ "mawid_payment_id": "nonsense" }""")]
    public async Task Payment_without_our_id_is_still_readable(string metadata)
    {
        using var server = new StubServer(HttpStatusCode.OK, Body("paid", metadata));

        (await Create(server).FindAsync(Id, TestContext.Current.CancellationToken))!.MawidPaymentId.ShouldBeNull();
    }

    [Fact]
    public async Task Unknown_payment_is_null_and_other_errors_throw()
    {
        using var notFound = new StubServer(HttpStatusCode.NotFound, "{}");
        using var broken = new StubServer(HttpStatusCode.InternalServerError, "{}");

        (await Create(notFound).FindAsync(Id, TestContext.Current.CancellationToken)).ShouldBeNull();
        await Should.ThrowAsync<HttpRequestException>(() => Create(broken).FindAsync(Id, TestContext.Current.CancellationToken));
        await Should.ThrowAsync<HttpRequestException>(() => Create(broken).RefundAsync(Id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Refund_posts_to_the_payment()
    {
        using var server = new StubServer(HttpStatusCode.OK, Body("refunded", "null"));

        await Create(server).RefundAsync(Id, TestContext.Current.CancellationToken);

        server.Requests.ShouldHaveSingleItem().ShouldStartWith($"POST https://api.moyasar.com/v1/payments/{Id}/refund ");
    }

    private static string Body(string status, string metadata) =>
        $$"""{ "id": "{{Id}}", "status": "{{status}}", "amount": 20000, "currency": "SAR", "metadata": {{metadata}} }""";

    private static MoyasarGateway Create(StubServer server) =>
        new(new HttpClient(server, disposeHandler: false), Options.Create(new MoyasarOptions { SecretKey = "sk_test_abc" }));

    private sealed class StubServer(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add($"{request.Method} {request.RequestUri} {request.Headers.Authorization}");
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
