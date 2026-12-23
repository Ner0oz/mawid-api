using Mawid.Domain;
using Microsoft.EntityFrameworkCore;

namespace Mawid.Infrastructure;

internal static class PaymentConfiguration
{
    public static void ConfigurePayments(this ModelBuilder builder) => builder.Entity<Payment>(payment =>
    {
        payment.Property(p => p.Provider).HasMaxLength(20);
        payment.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
        payment.HasOne<Appointment>().WithMany(a => a.Payments).HasForeignKey(p => p.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        // One gateway payment can never pay for two visits, and one visit can never be paid twice.
        payment.HasIndex(p => p.ProviderPaymentId).IsUnique();
        payment.HasIndex(p => p.AppointmentId, "one_paid")
            .HasDatabaseName("ix_payments_one_paid_per_appointment").IsUnique().HasFilter("status = 'Paid'");
        payment.HasIndex(p => p.AppointmentId);
        payment.HasIndex(p => p.Status).HasFilter("status = 'RefundPending'");
    });
}
