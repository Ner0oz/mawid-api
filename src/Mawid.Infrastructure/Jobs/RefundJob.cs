using Mawid.Domain;
using Mawid.Infrastructure.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Mawid.Infrastructure.Jobs;

/// <summary>Finishes refunds that failed the first time, for example because the gateway was unreachable.</summary>
public sealed class RefundJob(IServiceScopeFactory scopes, TimeProvider clock, ILogger<RefundJob> logger)
    : MinuteJob(scopes, clock, logger)
{
    protected override Task RunAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        RetryRefundsAsync(services, cancellationToken);

    public static async Task RetryRefundsAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var waiting = await services.GetRequiredService<MawidDbContext>().Payments
            .Where(p => p.Status == PaymentStatus.RefundPending)
            .OrderBy(p => p.CreatedAtUtc)
            .Select(p => p.Id)
            .Take(50)
            .ToListAsync(cancellationToken);

        var processor = services.GetRequiredService<PaymentProcessor>();
        foreach (var paymentId in waiting)
        {
            await processor.TryRefundAsync(paymentId, cancellationToken);
        }
    }
}
