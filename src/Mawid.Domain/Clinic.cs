namespace Mawid.Domain;

public class Clinic
{
    public Guid Id { get; init; }
    public required string NameEn { get; set; }
    public required string NameAr { get; set; }
    public required string City { get; set; }
    public required string District { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>Set for a demo visitor's own clinic. It is left out of the search, and deleted after this.</summary>
    public DateTimeOffset? DemoExpiresAtUtc { get; init; }

    public List<Doctor> Doctors { get; } = [];
}

/// <summary>Links a staff account to a clinic it manages.</summary>
public class ClinicStaff
{
    public Guid ClinicId { get; init; }
    public Guid UserId { get; init; }
}
