using System.ComponentModel.DataAnnotations;
using Mawid.Api.Features.Auth;
using Microsoft.Extensions.Options;

namespace Mawid.Api.Features.HealthRecords;

/// <summary>Both are optional, so the API runs without MedLog until they are set.</summary>
public sealed class MedLogOptions
{
    public const string SectionName = "MedLog";

    [RegularExpression("https?://.+", ErrorMessage = "MedLog:BaseUrl must start with http:// or https://.")]
    public string? BaseUrl { get; init; }

    /// <summary>The address a browser can reach. Only needed when it differs from BaseUrl.</summary>
    [RegularExpression("https?://.+", ErrorMessage = "MedLog:PublicUrl must start with http:// or https://.")]
    public string? PublicUrl { get; init; }

    /// <summary>Secret, shared with MedLog only. It is not the key for Mawid's own tokens, so neither system can sign in to the other as a user.</summary>
    [RegularExpression(".{32,}", ErrorMessage = "MedLog:SigningKey must be at least 32 characters.")]
    public string? SigningKey { get; init; }

    public bool IsConfigured => !string.IsNullOrEmpty(BaseUrl) && !string.IsNullOrEmpty(SigningKey);
}

public sealed class MedLogOptionsValidator(IOptions<JwtOptions> jwt) : IValidateOptions<MedLogOptions>
{
    public ValidateOptionsResult Validate(string? name, MedLogOptions options) =>
        !string.IsNullOrEmpty(options.SigningKey) && options.SigningKey == jwt.Value.SigningKey
            ? ValidateOptionsResult.Fail("MedLog:SigningKey must differ from Jwt:SigningKey.")
            : ValidateOptionsResult.Success;
}
