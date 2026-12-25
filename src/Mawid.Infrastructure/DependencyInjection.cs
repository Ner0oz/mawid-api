using Mawid.Infrastructure.Jobs;
using Mawid.Infrastructure.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Mawid.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddDbContext<MawidDbContext>((provider, options) =>
        {
            var connectionString = provider.GetRequiredService<IConfiguration>().GetConnectionString("Mawid")
                ?? throw new InvalidOperationException("Connection string 'Mawid' is not configured.");

            options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention();
        });

        services.AddOptions<MoyasarOptions>().BindConfiguration(MoyasarOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddHttpClient<IPaymentGateway, MoyasarGateway>();
        services.AddScoped<PaymentProcessor>();
        services.AddScoped<DemoData>();
        services.AddHostedService<HoldExpiryJob>();
        services.AddHostedService<RefundJob>();
        services.AddHostedService<DemoCleanupJob>();
        services.AddHealthChecks().AddDbContextCheck<MawidDbContext>("database");

        return services;
    }
}
