using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Mawid.Infrastructure.Payments;

/// <summary>https://docs.moyasar.com</summary>
public sealed class MoyasarGateway : IPaymentGateway
{
    public const string PaymentIdMetadataKey = "mawid_payment_id";

    private readonly HttpClient _http;

    public MoyasarGateway(HttpClient http, IOptions<MoyasarOptions> options)
    {
        _http = http;
        _http.BaseAddress = new Uri("https://api.moyasar.com/v1/");
        _http.Timeout = TimeSpan.FromSeconds(10);
        // Basic auth with the secret key as the user name and no password.
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{options.Value.SecretKey}:")));
    }

    public async Task<GatewayPayment?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(new Uri($"payments/{id}", UriKind.Relative), cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        var payment = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        return new GatewayPayment(
            payment.GetProperty("id").GetGuid(),
            ParseStatus(payment.GetProperty("status").GetString()),
            payment.GetProperty("amount").GetInt32(),
            payment.GetProperty("currency").GetString() ?? "",
            FindOurId(payment));
    }

    public async Task RefundAsync(Guid id, CancellationToken cancellationToken)
    {
        using var response = await _http.PostAsync(new Uri($"payments/{id}/refund", UriKind.Relative), null, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    private static GatewayStatus ParseStatus(string? status) => status switch
    {
        "paid" or "captured" => GatewayStatus.Paid,
        "failed" => GatewayStatus.Failed,
        "refunded" or "voided" => GatewayStatus.Refunded,
        _ => GatewayStatus.Pending,
    };

    private static Guid? FindOurId(JsonElement payment) =>
        payment.TryGetProperty("metadata", out var metadata)
        && metadata.ValueKind == JsonValueKind.Object
        && metadata.TryGetProperty(PaymentIdMetadataKey, out var value)
        && value.ValueKind == JsonValueKind.String
        && Guid.TryParse(value.GetString(), out var id)
            ? id
            : null;
}
