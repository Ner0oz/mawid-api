using Mawid.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Mawid.Infrastructure.Jobs;

/// <summary>Releases unpaid holds. Booking also expires the ones in its way, so it never waits for this.</summary>
public sealed class HoldExpiryJob(IServiceScopeFactory scopes, TimeProvider clock, ILogger<HoldExpiryJob> logger)
    : MinuteJob(scopes, clock, logger)
{
    protected override Task RunAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<MawidDbContext>().Appointments.ExpireHoldsAsync(
            services.GetRequiredService<TimeProvider>().GetUtcNow(), cancellationToken);
}

public static class HoldExpiry
{
    public static Task<int> ExpireHoldsAsync(this IQueryable<Appointment> appointments, DateTimeOffset now, CancellationToken cancellationToken) =>
        appointments
            .Where(a => a.Status == AppointmentStatus.Held && a.HoldExpiresAtUtc <= now)
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.Status, AppointmentStatus.Expired), cancellationToken);
}
