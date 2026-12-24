namespace Mawid.Domain;

public class Doctor
{
    public Guid Id { get; init; }
    public Guid ClinicId { get; init; }

    /// <summary>The account the doctor signs in with. Clinics can list doctors who don't have one.</summary>
    public Guid? UserId { get; set; }

    public required string NameEn { get; set; }
    public required string NameAr { get; set; }
    public Specialty Specialty { get; set; }
    public bool IsActive { get; set; } = true;

    public Clinic? Clinic { get; init; }
    public List<Service> Services { get; } = [];
}

public class Service
{
    public Guid Id { get; init; }
    public Guid DoctorId { get; init; }
    public required string NameEn { get; set; }
    public required string NameAr { get; set; }
    public int DurationMinutes { get; set; }

    /// <summary>100 halalas are 1 riyal. Whole numbers avoid rounding errors.</summary>
    public int FeeHalalas { get; set; }

    public bool IsActive { get; set; } = true;
}

/// <summary>One shift in Riyadh time. A day with a break has two.</summary>
public class WorkingHours
{
    public Guid Id { get; init; }
    public Guid DoctorId { get; init; }
    public DayOfWeek DayOfWeek { get; init; }
    public TimeOnly StartsAt { get; init; }
    public TimeOnly EndsAt { get; init; }
}

public class TimeOff
{
    public Guid Id { get; init; }
    public Guid DoctorId { get; init; }
    public DateTimeOffset StartsAtUtc { get; init; }
    public DateTimeOffset EndsAtUtc { get; init; }
    public string? Reason { get; init; }
}
