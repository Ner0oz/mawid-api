namespace Mawid.Infrastructure.Payments;

public enum GatewayStatus
{
    Pending,
    Paid,
    Failed,
    Refunded,
}

/// <param name="MawidPaymentId">Our payment's id, which the payment form sends along as metadata.</param>
public sealed record GatewayPayment(Guid Id, GatewayStatus Status, int Amount, string Currency, Guid? MawidPaymentId);

public interface IPaymentGateway
{
    /// <summary>Returns null when the gateway doesn't know the payment.</summary>
    Task<GatewayPayment?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Returns the full amount.</summary>
    Task RefundAsync(Guid id, CancellationToken cancellationToken);
}
