using Mawid.Domain;
using Mawid.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using RoleNames = Mawid.Domain.Roles;

namespace Mawid.Infrastructure;

public class MawidDbContext(DbContextOptions<MawidDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<Clinic> Clinics => Set<Clinic>();

    public DbSet<ClinicStaff> ClinicStaff => Set<ClinicStaff>();

    public DbSet<Doctor> Doctors => Set<Doctor>();

    public DbSet<Service> Services => Set<Service>();

    public DbSet<WorkingHours> WorkingHours => Set<WorkingHours>();

    public DbSet<TimeOff> TimeOff => Set<TimeOff>();

    public DbSet<Appointment> Appointments => Set<Appointment>();

    public DbSet<Payment> Payments => Set<Payment>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ConfigureClinics();
        builder.ConfigureAppointments();
        builder.ConfigurePayments();

        // Identity names its tables AspNetUsers and so on, which the snake_case convention leaves alone.
        builder.Entity<AppUser>(user =>
        {
            user.ToTable("users");
            user.Property(u => u.FullName).HasMaxLength(200);
            user.HasIndex(u => u.DemoExpiresAtUtc).HasFilter("demo_expires_at_utc IS NOT NULL");
        });
        builder.Entity<IdentityUserRole<Guid>>().ToTable("user_roles");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims");
        builder.Entity<IdentityRole<Guid>>(role =>
        {
            role.ToTable("roles");
            role.HasData(
                CreateRole("0f0c7c5e-8a52-4a0e-9d57-6a1f3f0b7a01", RoleNames.Patient),
                CreateRole("0f0c7c5e-8a52-4a0e-9d57-6a1f3f0b7a02", RoleNames.ClinicStaff),
                CreateRole("0f0c7c5e-8a52-4a0e-9d57-6a1f3f0b7a03", RoleNames.Admin),
                CreateRole("0f0c7c5e-8a52-4a0e-9d57-6a1f3f0b7a04", RoleNames.Doctor));
        });

        builder.Entity<RefreshToken>(token =>
        {
            token.Property(t => t.TokenHash).HasMaxLength(64);
            token.HasIndex(t => t.TokenHash).IsUnique();
            token.HasOne<AppUser>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
        });
    }

    // Seeded values must be constant, or every new migration would try to update them.
    private static IdentityRole<Guid> CreateRole(string id, string name) => new(name)
    {
        Id = Guid.Parse(id),
        NormalizedName = name.ToUpperInvariant(),
        ConcurrencyStamp = id,
    };
}
