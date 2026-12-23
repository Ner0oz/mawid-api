using System.ComponentModel.DataAnnotations;

namespace Mawid.Infrastructure.Payments;

/// <summary>All three are optional, so the API runs without payments until they are set.</summary>
public sealed class MoyasarOptions
{
    public const string SectionName = "Moyasar";

    // This project never takes real money, so live keys stop the app from starting.
    [RegularExpression("pk_test_.+", ErrorMessage = "Moyasar:PublishableKey must be a test key (pk_test_...).")]
    public string? PublishableKey { get; init; }

    [RegularExpression("sk_test_.+", ErrorMessage = "Moyasar:SecretKey must be a test key (sk_test_...).")]
    public string? SecretKey { get; init; }

    [RegularExpression(".{16,}", ErrorMessage = "Moyasar:WebhookSecret must be at least 16 characters.")]
    public string? WebhookSecret { get; init; }

    public bool CanTakePayments => !string.IsNullOrEmpty(PublishableKey) && !string.IsNullOrEmpty(SecretKey);
}
