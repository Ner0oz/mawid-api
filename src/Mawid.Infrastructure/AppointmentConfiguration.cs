using Mawid.Domain;
using Mawid.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace Mawid.Infrastructure;

public static class AppointmentConfiguration
{
    // Created with SQL in the AddAppointments migration, because EF Core can't describe exclusion constraints.
    public const string DoctorOverlapConstraint = "ex_appointments_doctor_no_overlap";
    public const string PatientOverlapConstraint = "ex_appointments_patient_no_overlap";

    internal static void ConfigureAppointments(this ModelBuilder builder) => builder.Entity<Appointment>(appointment =>
    {
        appointment.Property(a => a.Status).HasConversion<string>().HasMaxLength(20);
        appointment.Property(a => a.IdempotencyKey).HasMaxLength(100);
        appointment.Property(a => a.RowVersion).IsRowVersion().HasColumnName("xmin");
        appointment.HasOne(a => a.Doctor).WithMany().HasForeignKey(a => a.DoctorId).OnDelete(DeleteBehavior.Restrict);
        appointment.HasOne(a => a.Service).WithMany().HasForeignKey(a => a.ServiceId).OnDelete(DeleteBehavior.Restrict);
        appointment.HasOne<AppUser>().WithMany().HasForeignKey(a => a.PatientId).OnDelete(DeleteBehavior.Restrict);
        appointment.HasIndex(a => new { a.PatientId, a.IdempotencyKey }).IsUnique();
        appointment.HasIndex(a => new { a.DoctorId, a.StartsAtUtc });
        appointment.HasIndex(a => a.HoldExpiresAtUtc).HasFilter("status = 'Held'");
        appointment.ToTable(table => table.HasCheckConstraint("ck_appointments_order", "starts_at_utc < ends_at_utc"));
    });
}
