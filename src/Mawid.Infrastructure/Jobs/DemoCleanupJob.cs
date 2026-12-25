using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Mawid.Infrastructure.Jobs;

/// <summary>Deletes demo visitors whose time is up, with everything they made.</summary>
public sealed class DemoCleanupJob(IServiceScopeFactory scopes, TimeProvider clock, ILogger<DemoCleanupJob> logger)
    : MinuteJob(scopes, clock, logger)
{
    protected override Task RunAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        DeleteExpiredAsync(
            services.GetRequiredService<MawidDbContext>(), services.GetRequiredService<TimeProvider>().GetUtcNow(), cancellationToken);

    public static async Task DeleteExpiredAsync(MawidDbContext db, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var appointments = db.Appointments.Where(a =>
            a.Doctor!.Clinic!.DemoExpiresAtUtc <= now || db.Users.Any(u => u.Id == a.PatientId && u.DemoExpiresAtUtc <= now));
        await db.Payments.Where(p => appointments.Any(a => a.Id == p.AppointmentId)).ExecuteDeleteAsync(cancellationToken);
        await appointments.ExecuteDeleteAsync(cancellationToken);
        // The database deletes doctors, services, hours and tokens along with these.
        await db.Clinics.Where(c => c.DemoExpiresAtUtc <= now).ExecuteDeleteAsync(cancellationToken);
        await db.Users.Where(u => u.DemoExpiresAtUtc <= now).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
