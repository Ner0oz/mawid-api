using Mawid.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Mawid.Infrastructure;

public static class HoldExpiry
{
    /// <summary>Releases the times of unpaid holds that ran out.</summary>
    public static Task<int> ExpireHoldsAsync(this IQueryable<Appointment> appointments, DateTimeOffset now, CancellationToken cancellationToken) =>
        appointments
            .Where(a => a.Status == AppointmentStatus.Held && a.HoldExpiresAtUtc <= now)
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.Status, AppointmentStatus.Expired), cancellationToken);
}

/// <summary>Expires holds every minute. Booking also expires the ones in its way, so it never waits for this.</summary>
public sealed partial class HoldExpiryService(
    IServiceScopeFactory scopes, TimeProvider clock, ILogger<HoldExpiryService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<MawidDbContext>();
                await db.Appointments.ExpireHoldsAsync(clock.GetUtcNow(), stoppingToken);
            }
#pragma warning disable CA1031 // One failed run must not stop the service: the next one tries again.
            catch (Exception e) when (e is not OperationCanceledException)
#pragma warning restore CA1031
            {
                LogFailure(logger, e);
            }
        }
    }

    [LoggerMessage(LogLevel.Error, "Expiring holds failed. The next run tries again.")]
    private static partial void LogFailure(ILogger logger, Exception exception);
}
