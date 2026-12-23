namespace Mawid.Domain;

public enum PaymentStatus
{
    Pending,
    Paid,
    Failed,

    /// <summary>The money must go back, and the gateway hasn't confirmed the refund yet.</summary>
    RefundPending,
    Refunded,
}

public class Payment
{
    public const string Currency = "SAR";

    public Guid Id { get; init; }
    public Guid AppointmentId { get; init; }
    public string Provider { get; init; } = "Moyasar";

    /// <summary>Set once money was taken. Failed attempts don't get one, because the patient can try again.</summary>
    public Guid? ProviderPaymentId { get; private set; }

    public int AmountHalalas { get; init; }
    public PaymentStatus Status { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; init; }

    public bool AwaitsPayment => Status is PaymentStatus.Pending or PaymentStatus.Failed;

    /// <summary>Records money that must go straight back, such as a second payment for the same visit.</summary>
    public static Payment ToReturn(Guid appointmentId, Guid providerPaymentId, int amountHalalas, DateTimeOffset now) => new()
    {
        AppointmentId = appointmentId,
        ProviderPaymentId = providerPaymentId,
        AmountHalalas = amountHalalas,
        CreatedAtUtc = now,
        Status = PaymentStatus.RefundPending,
    };

    public void MarkPaid(Guid providerPaymentId) => Take(providerPaymentId, PaymentStatus.Paid);

    /// <summary>The money arrived too late to confirm the visit.</summary>
    public void MarkPaidTooLate(Guid providerPaymentId) => Take(providerPaymentId, PaymentStatus.RefundPending);

    public void MarkFailed()
    {
        if (Status is PaymentStatus.Pending)
        {
            Status = PaymentStatus.Failed;
        }
    }

    public void StartRefund()
    {
        if (Status is PaymentStatus.Paid)
        {
            Status = PaymentStatus.RefundPending;
        }
    }

    public void MarkRefunded()
    {
        if (Status is PaymentStatus.Paid or PaymentStatus.RefundPending)
        {
            Status = PaymentStatus.Refunded;
        }
    }

    private void Take(Guid providerPaymentId, PaymentStatus status)
    {
        if (!AwaitsPayment)
        {
            throw new InvalidOperationException($"Payment {Id} is already {Status}.");
        }

        ProviderPaymentId = providerPaymentId;
        Status = status;
    }
}
