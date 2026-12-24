using Mawid.Api.Features.HealthRecords;
using Mawid.Infrastructure.Jobs;
using Mawid.Infrastructure.Payments;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Mawid.IntegrationTests;

public sealed class ApiFactory(string connectionString, int authRequestsPerMinute = 10_000, string? clientIpHeader = null) : WebApplicationFactory<Program>
{
    public const string WebhookSecret = "test-webhook-secret";

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2027, 1, 10, 9, 0, 0, TimeSpan.Zero));

    public FakePaymentGateway Gateway { get; } = new();

    public FakeMedLog MedLog { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Mawid", connectionString);
        builder.UseSetting("Jwt:SigningKey", "test-only-signing-key-that-is-long-enough");
        builder.UseSetting("Moyasar:PublishableKey", "pk_test_fake");
        builder.UseSetting("Moyasar:SecretKey", "sk_test_fake");
        builder.UseSetting("Moyasar:WebhookSecret", WebhookSecret);
        builder.UseSetting("MedLog:BaseUrl", FakeMedLog.BaseUrl);
        builder.UseSetting("MedLog:SigningKey", FakeMedLog.SigningKey);
        builder.UseSetting("Demo:Sessions", "true");
        builder.UseSetting("RateLimiting:AuthRequestsPerMinute", $"{authRequestsPerMinute}");
        builder.UseSetting("Proxy:ClientIpHeader", clientIpHeader);
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            // Tests run background jobs themselves, so nothing changes data behind their back.
            foreach (var job in services.Where(s => s.ImplementationType?.IsSubclassOf(typeof(MinuteJob)) == true).ToList())
            {
                services.Remove(job);
            }

            services.AddSingleton<IPaymentGateway>(Gateway);
            services.AddHttpClient<MedLogClient>().ConfigurePrimaryHttpMessageHandler(() => MedLog).SetHandlerLifetime(Timeout.InfiniteTimeSpan);
        });
    }
}
