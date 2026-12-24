using Mawid.Domain;
using Mawid.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Mawid.Infrastructure;

/// <summary>Made-up clinics to look around in. The names and people don't exist.</summary>
public sealed class DemoData(MawidDbContext db, UserManager<AppUser> users)
{
    /// <summary>Fixed, so MedLog's demo data can belong to the same patient.</summary>
    public static readonly Guid PatientId = Guid.Parse("5d0c1f0e-3f0b-4c1a-9a55-0d6f3c2b7e01");

    /// <summary>Does nothing when the database already has a clinic.</summary>
    /// <param name="password">When set, also creates an admin, a staff, a doctor and a patient account with this password.</param>
    public async Task SeedAsync(string? password, CancellationToken cancellationToken)
    {
        if (await db.Clinics.AnyAsync(cancellationToken))
        {
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var olaya = AddClinic("Olaya Family Clinic", "عيادة العليا العائلية", "Riyadh", "Al Olaya", 24.6949, 46.6850);
        var huda = AddDoctor(olaya, "Dr Huda Salem", "د. هدى سالم", Specialty.General, 15_000);
        AddDoctor(olaya, "Dr Faisal Omar", "د. فيصل عمر", Specialty.Paediatrics, 20_000);
        var corniche = AddClinic("Corniche Dental Centre", "مركز الكورنيش لطب الأسنان", "Jeddah", "Al Hamra", 21.5292, 39.1611);
        AddDoctor(corniche, "Dr Lina Adel", "د. لينا عادل", Specialty.Dental, 25_000);
        var khobar = AddClinic("Khobar Skin Clinic", "عيادة الخبر للجلدية", "Khobar", "Al Yarmouk", 26.2886, 50.2140);
        AddDoctor(khobar, "Dr Sami Nasser", "د. سامي ناصر", Specialty.Dermatology, 30_000);
        await db.SaveChangesAsync(cancellationToken);

        if (!string.IsNullOrEmpty(password))
        {
            await AddUserAsync("admin@demo.example", "Demo Admin", Roles.Admin, password);
            await AddUserAsync("patient@demo.example", "Sara Demo", Roles.Patient, password, PatientId);
            huda.UserId = (await AddUserAsync("doctor@demo.example", "Dr Huda Salem", Roles.Doctor, password)).Id;
            var staff = await AddUserAsync("staff@demo.example", "Demo Staff", Roles.ClinicStaff, password);
            db.ClinicStaff.Add(new ClinicStaff { ClinicId = olaya.Id, UserId = staff.Id });
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private Clinic AddClinic(string nameEn, string nameAr, string city, string district, double latitude, double longitude)
    {
        var clinic = new Clinic
        {
            NameEn = nameEn,
            NameAr = nameAr,
            City = city,
            District = district,
            Latitude = latitude,
            Longitude = longitude,
        };
        db.Clinics.Add(clinic);
        return clinic;
    }

    /// <summary>Works Sunday to Thursday, 09:00 to 17:00 with a lunch break.</summary>
    private Doctor AddDoctor(Clinic clinic, string nameEn, string nameAr, Specialty specialty, int feeHalalas)
    {
        var doctor = new Doctor { ClinicId = clinic.Id, NameEn = nameEn, NameAr = nameAr, Specialty = specialty };
        doctor.Services.Add(new Service { NameEn = "First visit", NameAr = "زيارة أولى", DurationMinutes = 30, FeeHalalas = feeHalalas });
        doctor.Services.Add(new Service { NameEn = "Follow-up", NameAr = "متابعة", DurationMinutes = 15, FeeHalalas = 0 });
        db.Doctors.Add(doctor);

        for (var day = DayOfWeek.Sunday; day <= DayOfWeek.Thursday; day++)
        {
            db.WorkingHours.Add(new WorkingHours { DoctorId = doctor.Id, DayOfWeek = day, StartsAt = new TimeOnly(9, 0), EndsAt = new TimeOnly(12, 0) });
            db.WorkingHours.Add(new WorkingHours { DoctorId = doctor.Id, DayOfWeek = day, StartsAt = new TimeOnly(13, 0), EndsAt = new TimeOnly(17, 0) });
        }

        return doctor;
    }

    private async Task<AppUser> AddUserAsync(string email, string name, string role, string password, Guid? id = null)
    {
        var user = new AppUser { Id = id ?? Guid.NewGuid(), UserName = email, Email = email, FullName = name, PhoneNumber = "+966500000000" };
        foreach (var result in new[] { await users.CreateAsync(user, password), await users.AddToRoleAsync(user, role) })
        {
            if (!result.Succeeded)
            {
                throw new InvalidOperationException($"Demo account {email}: {string.Join(", ", result.Errors.Select(e => e.Code))}");
            }
        }

        return user;
    }
}
