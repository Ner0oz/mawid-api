using Mawid.Domain;
using Mawid.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace Mawid.Infrastructure;

internal static class ClinicConfiguration
{
    private const int NameLength = 200;

    public static void ConfigureClinics(this ModelBuilder builder)
    {
        builder.Entity<Clinic>(clinic =>
        {
            clinic.Property(c => c.NameEn).HasMaxLength(NameLength);
            clinic.Property(c => c.NameAr).HasMaxLength(NameLength);
            clinic.Property(c => c.City).HasMaxLength(100);
            clinic.Property(c => c.District).HasMaxLength(100);
            clinic.HasMany(c => c.Doctors).WithOne(d => d.Clinic).HasForeignKey(d => d.ClinicId);
        });

        builder.Entity<ClinicStaff>(staff =>
        {
            staff.HasKey(s => new { s.ClinicId, s.UserId });
            staff.HasOne<Clinic>().WithMany().HasForeignKey(s => s.ClinicId);
            staff.HasOne<AppUser>().WithMany().HasForeignKey(s => s.UserId);
        });

        builder.Entity<Doctor>(doctor =>
        {
            doctor.Property(d => d.NameEn).HasMaxLength(NameLength);
            doctor.Property(d => d.NameAr).HasMaxLength(NameLength);
            doctor.Property(d => d.Specialty).HasConversion<string>().HasMaxLength(50);
            // Not unique: one doctor can work at two clinics with the same account.
            doctor.HasOne<AppUser>().WithMany().HasForeignKey(d => d.UserId).OnDelete(DeleteBehavior.SetNull);
            doctor.HasMany(d => d.Services).WithOne().HasForeignKey(s => s.DoctorId);
        });

        builder.Entity<Service>(service =>
        {
            service.Property(s => s.NameEn).HasMaxLength(NameLength);
            service.Property(s => s.NameAr).HasMaxLength(NameLength);
            service.ToTable(table =>
            {
                table.HasCheckConstraint("ck_services_duration", "duration_minutes > 0 AND duration_minutes % 15 = 0");
                table.HasCheckConstraint("ck_services_fee", "fee_halalas >= 0");
            });
        });

        builder.Entity<WorkingHours>(hours =>
        {
            hours.Property(h => h.DayOfWeek).HasConversion<string>().HasMaxLength(10);
            hours.HasOne<Doctor>().WithMany().HasForeignKey(h => h.DoctorId);
            hours.ToTable(table => table.HasCheckConstraint("ck_working_hours_order", "starts_at < ends_at"));
        });

        builder.Entity<TimeOff>(timeOff =>
        {
            timeOff.Property(t => t.Reason).HasMaxLength(NameLength);
            timeOff.HasOne<Doctor>().WithMany().HasForeignKey(t => t.DoctorId);
            timeOff.HasIndex(t => new { t.DoctorId, t.StartsAtUtc });
            timeOff.ToTable(table => table.HasCheckConstraint("ck_time_off_order", "starts_at_utc < ends_at_utc"));
        });
    }
}
