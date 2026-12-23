using System.Collections.Concurrent;
using Mawid.Infrastructure.Payments;

namespace Mawid.IntegrationTests;

/// <summary>Stands in for Moyasar and remembers what was refunded.</summary>
public sealed class FakePaymentGateway : IPaymentGateway
{
    private readonly ConcurrentDictionary<Guid, GatewayPayment> _payments = new();
    private readonly ConcurrentQueue<Guid> _refunds = new();

    public IReadOnlyCollection<Guid> Refunds => _refunds;

    public bool IsDown { get; set; }

    /// <summary>What Moyasar's form does: creates a payment that carries our id as metadata.</summary>
    public Guid Add(Guid? mawidPaymentId, int amount, GatewayStatus status = GatewayStatus.Paid, string currency = "SAR")
    {
        var payment = new GatewayPayment(Guid.NewGuid(), status, amount, currency, mawidPaymentId);
        _payments[payment.Id] = payment;
        return payment.Id;
    }

    public void Reset()
    {
        _payments.Clear();
        _refunds.Clear();
        IsDown = false;
    }

    public Task<GatewayPayment?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        ThrowIfDown();
        return Task.FromResult(_payments.GetValueOrDefault(id));
    }

    public Task RefundAsync(Guid id, CancellationToken cancellationToken)
    {
        ThrowIfDown();
        _payments[id] = _payments[id] with { Status = GatewayStatus.Refunded };
        _refunds.Enqueue(id);
        return Task.CompletedTask;
    }

    private void ThrowIfDown()
    {
        if (IsDown)
        {
            throw new HttpRequestException("The gateway is down.");
        }
    }
}
