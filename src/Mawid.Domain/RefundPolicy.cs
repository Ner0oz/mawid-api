namespace Mawid.Domain;

public static class RefundPolicy
{
    public static readonly TimeSpan PatientNotice = TimeSpan.FromHours(24);

    /// <summary>Patients get the fee back with more than 24 hours' notice. When the clinic cancels, they always do.</summary>
    public static bool IsRefundable(DateTimeOffset startsAt, DateTimeOffset now, bool cancelledByClinic) =>
        cancelledByClinic || startsAt - now > PatientNotice;
}
