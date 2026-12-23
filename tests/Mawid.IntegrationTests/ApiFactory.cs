using Mawid.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Mawid.IntegrationTests;

public sealed class ApiFactory(string connectionString, int authRequestsPerMinute = 10_000, string? clientIpHeader = null) : WebApplicationFactory<Program>
{
    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2027, 1, 10, 9, 0, 0, TimeSpan.Zero));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Mawid", connectionString);
        builder.UseSetting("Jwt:SigningKey", "test-only-signing-key-that-is-long-enough");
        builder.UseSetting("RateLimiting:AuthRequestsPerMinute", $"{authRequestsPerMinute}");
        builder.UseSetting("Proxy:ClientIpHeader", clientIpHeader);
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            // Tests expire holds themselves, so nothing changes data behind their back.
            services.Remove(services.Single(s => s.ImplementationType == typeof(HoldExpiryService)));
        });
    }
}
