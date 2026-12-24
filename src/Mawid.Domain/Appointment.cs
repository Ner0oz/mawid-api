namespace Mawid.Domain;

public enum AppointmentStatus
{
    Held,
    Confirmed,
    CheckedIn,
    Completed,
    NoShow,
    Cancelled,
    Expired,
}

public class Appointment
{
    public static readonly TimeSpan HoldDuration = TimeSpan.FromMinutes(10);

    public Guid Id { get; init; }
    public Guid DoctorId { get; init; }
    public Guid ServiceId { get; init; }
    public Guid PatientId { get; init; }
    public DateTimeOffset StartsAtUtc { get; init; }
    public DateTimeOffset EndsAtUtc { get; init; }
    public AppointmentStatus Status { get; private set; }

    /// <summary>Set only when the appointment began as a hold.</summary>
    public DateTimeOffset? HoldExpiresAtUtc { get; private set; }

    /// <summary>The fee when it was booked, so a later price change doesn't affect it.</summary>
    public int FeeHalalas { get; init; }

    public DateTimeOffset CreatedAtUtc { get; init; }

    /// <summary>Makes a retried booking request return the first result instead of booking again.</summary>
    public string? IdempotencyKey { get; init; }

    /// <summary>The patient's choice for this visit only. Off until they turn it on.</summary>
    public bool SharesHealthRecord { get; private set; }

    /// <summary>Changes on every update, so two people can't overwrite each other's change.</summary>
    public uint RowVersion { get; init; }

    public Doctor? Doctor { get; init; }
    public Service? Service { get; init; }
    public List<Payment> Payments { get; } = [];

    /// <summary>Holds the time for 10 minutes. A free visit needs no payment, so it is confirmed at once.</summary>
    public static Appointment Book(Service service, Guid patientId, DateTimeOffset startsAtUtc, DateTimeOffset now, string? idempotencyKey) => new()
    {
        DoctorId = service.DoctorId,
        ServiceId = service.Id,
        PatientId = patientId,
        StartsAtUtc = startsAtUtc,
        EndsAtUtc = startsAtUtc.AddMinutes(service.DurationMinutes),
        FeeHalalas = service.FeeHalalas,
        CreatedAtUtc = now,
        IdempotencyKey = idempotencyKey,
        Status = service.FeeHalalas == 0 ? AppointmentStatus.Confirmed : AppointmentStatus.Held,
        HoldExpiresAtUtc = service.FeeHalalas == 0 ? null : now + HoldDuration,
    };

    private bool IsUpcomingOrOpen => Status is AppointmentStatus.Held or AppointmentStatus.Confirmed or AppointmentStatus.CheckedIn;

    /// <summary>The doctor can prepare before the visit. Access ends by itself when the visit is over or cancelled.</summary>
    public bool CanDoctorReadRecord => SharesHealthRecord && Status is AppointmentStatus.Confirmed or AppointmentStatus.CheckedIn;

    /// <summary>Only while the patient is there.</summary>
    public bool CanDoctorPrescribe => SharesHealthRecord && Status is AppointmentStatus.CheckedIn;

    /// <summary>Sharing can always be turned off, but only turned on while there is a visit to share it for.</summary>
    public bool TrySetSharing(bool share)
    {
        if (share && !IsUpcomingOrOpen)
        {
            return false;
        }

        SharesHealthRecord = share;
        return true;
    }

    public bool TryConfirm(DateTimeOffset now) =>
        TryMove(AppointmentStatus.Confirmed, Status is AppointmentStatus.Held && HoldExpiresAtUtc > now);

    public bool TryCancelByPatient(DateTimeOffset now) => StartsAtUtc > now && TryCancelByClinic();

    public bool TryCancelByClinic() =>
        TryMove(AppointmentStatus.Cancelled, Status is AppointmentStatus.Held or AppointmentStatus.Confirmed);

    public bool TryCheckIn() => TryMove(AppointmentStatus.CheckedIn, Status is AppointmentStatus.Confirmed);

    public bool TryComplete() => TryMove(AppointmentStatus.Completed, Status is AppointmentStatus.CheckedIn);

    public bool TryMarkNoShow(DateTimeOffset now) =>
        TryMove(AppointmentStatus.NoShow, Status is AppointmentStatus.Confirmed && StartsAtUtc <= now);

    private bool TryMove(AppointmentStatus next, bool allowed)
    {
        if (allowed)
        {
            Status = next;
        }

        return allowed;
    }
}
