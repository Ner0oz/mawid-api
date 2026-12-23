using System.Security.Claims;
using Mawid.Api.Features.Auth;
using Mawid.Domain;
using Mawid.Infrastructure;

namespace Mawid.Api.Common;

public static class CurrentUser
{
    public static Guid GetUserId(this ClaimsPrincipal principal) => Guid.Parse(principal.FindFirstValue(AuthClaims.UserId)!);

    // Staff endpoints query through these two, so another clinic's data is simply not found (404, never 403).
    public static IQueryable<Clinic> ClinicsManagedBy(this MawidDbContext db, ClaimsPrincipal principal)
    {
        var userId = principal.GetUserId();
        return db.Clinics.Where(c => db.ClinicStaff.Any(s => s.ClinicId == c.Id && s.UserId == userId));
    }

    public static IQueryable<Doctor> DoctorsManagedBy(this MawidDbContext db, ClaimsPrincipal principal)
    {
        var userId = principal.GetUserId();
        return db.Doctors.Where(d => db.ClinicStaff.Any(s => s.ClinicId == d.ClinicId && s.UserId == userId));
    }

    /// <summary>A patient's own appointments, or those at the clinics a staff member manages.</summary>
    public static IQueryable<Appointment> AppointmentsVisibleTo(this MawidDbContext db, ClaimsPrincipal principal)
    {
        var userId = principal.GetUserId();
        return principal.IsInRole(Roles.ClinicStaff)
            ? db.Appointments.Where(a => db.ClinicStaff.Any(s => s.ClinicId == a.Doctor!.ClinicId && s.UserId == userId))
            : db.Appointments.Where(a => a.PatientId == userId);
    }
}
