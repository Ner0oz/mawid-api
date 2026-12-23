using Mawid.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Mawid.Infrastructure.Payments;

/// <summary>
/// Applies what the gateway says about a payment. The app's verify call and the webhook both end here, in any order
/// and any number of times, so everything must be safe to repeat.
/// </summary>
public sealed partial class PaymentProcessor(
    MawidDbContext db, IPaymentGateway gateway, TimeProvider clock, ILogger<PaymentProcessor> logger)
{
    /// <param name="expectedPaymentId">When set, the gateway payment must have been made for this payment of ours.</param>
    /// <returns>False when the gateway payment is unknown or isn't ours.</returns>
    public async Task<bool> ProcessAsync(Guid providerPaymentId, Guid? expectedPaymentId, CancellationToken cancellationToken)
    {
        var received = await gateway.FindAsync(providerPaymentId, cancellationToken);
        if (received?.MawidPaymentId is not { } paymentId || (expectedPaymentId ?? paymentId) != paymentId)
        {
            return false;
        }

        var appointmentId = await db.Payments.Where(p => p.Id == paymentId)
            .Select(p => (Guid?)p.AppointmentId).SingleOrDefaultAsync(cancellationToken);
        if (appointmentId is null)
        {
            return false;
        }

        Guid? toRefund;
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            // Everything about one visit's money happens one step at a time.
            await db.Database.ExecuteSqlAsync($"SELECT 1 FROM appointments WHERE id = {appointmentId} FOR UPDATE", cancellationToken);
            var appointment = await db.Appointments.Include(a => a.Payments).SingleAsync(a => a.Id == appointmentId, cancellationToken);
            toRefund = Apply(received, appointment, appointment.Payments.Single(p => p.Id == paymentId));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        if (toRefund is { } refundId)
        {
            await TryRefundAsync(refundId, cancellationToken);
        }

        return true;
    }

    /// <summary>
    /// Refunds a payment that is waiting for it. If the gateway is unreachable the payment keeps waiting,
    /// and <see cref="Jobs.RefundJob"/> tries again.
    /// </summary>
    public async Task TryRefundAsync(Guid paymentId, CancellationToken cancellationToken)
    {
        var payment = await db.Payments.SingleAsync(p => p.Id == paymentId, cancellationToken);
        if (payment is not { Status: PaymentStatus.RefundPending, ProviderPaymentId: { } providerPaymentId })
        {
            return;
        }

        try
        {
            // Ask first: an earlier attempt may have worked even though its answer never arrived.
            var current = await gateway.FindAsync(providerPaymentId, cancellationToken);
            if (current?.Status is not GatewayStatus.Refunded)
            {
                await gateway.RefundAsync(providerPaymentId, cancellationToken);
            }
        }
        catch (Exception e) when (e is HttpRequestException || (e is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogRefundFailed(logger, paymentId, e);
            return;
        }

        payment.MarkRefunded();
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <returns>The id of a payment to refund, if any.</returns>
    private Guid? Apply(GatewayPayment received, Appointment appointment, Payment payment)
    {
        var known = appointment.Payments.SingleOrDefault(p => p.ProviderPaymentId == received.Id);
        switch (received.Status)
        {
            case GatewayStatus.Paid when known is null:
                return TakeMoney(received, appointment, payment);
            case GatewayStatus.Failed:
                payment.MarkFailed();
                return null;
            case GatewayStatus.Refunded:
                known?.MarkRefunded();
                return null;
            default:
                return null;
        }
    }

    private Guid? TakeMoney(GatewayPayment received, Appointment appointment, Payment payment)
    {
        var isExpected = payment.AwaitsPayment && received.Amount == payment.AmountHalalas && received.Currency == Payment.Currency;
        if (!isExpected)
        {
            // A wrong amount, or a second payment for the same visit.
            LogUnexpectedMoney(logger, received.Id, payment.Id);
            var stray = Payment.ToReturn(appointment.Id, received.Id, received.Amount, clock.GetUtcNow());
            db.Payments.Add(stray);
            return stray.Id;
        }

        if (appointment.TryConfirm(clock.GetUtcNow()))
        {
            payment.MarkPaid(received.Id);
            return null;
        }

        // The hold ran out or the visit was cancelled before the money arrived.
        payment.MarkPaidTooLate(received.Id);
        return payment.Id;
    }

    [LoggerMessage(LogLevel.Warning, "Refund of payment {PaymentId} failed and will be tried again.")]
    private static partial void LogRefundFailed(ILogger logger, Guid paymentId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Gateway payment {ProviderPaymentId} doesn't match payment {PaymentId} and is being refunded.")]
    private static partial void LogUnexpectedMoney(ILogger logger, Guid providerPaymentId, Guid paymentId);
}
