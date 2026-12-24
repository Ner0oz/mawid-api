using System.Globalization;
using System.Security.Claims;
using System.Text;
using Mawid.Api.Features.Auth;
using Mawid.Infrastructure.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Mawid.Api.Features.HealthRecords;

/// <summary>Makes the two short-lived passes MedLog accepts. Each has its own audience, so one never works as the other.</summary>
public sealed class MedLogTokens(IOptions<MedLogOptions> options, IOptions<JwtOptions> jwt, TimeProvider clock)
{
    public const string PatientAudience = "medlog";
    public const string VisitAudience = "medlog-visit";
    public const string DoctorClaim = "doctor";
    public const string DemoClaim = "demo_expires";

    private static readonly TimeSpan PatientLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan VisitLifetime = TimeSpan.FromMinutes(1);

    /// <summary>Lets the patient's own browser open their MedLog record.</summary>
    public MedLogTokenResponse ForPatient(AppUser patient)
    {
        var (token, expiresAt) = Create(patient, PatientAudience, PatientLifetime);
        var url = string.IsNullOrEmpty(options.Value.PublicUrl) ? options.Value.BaseUrl! : options.Value.PublicUrl;
        return new MedLogTokenResponse(token, expiresAt, url.TrimEnd('/'));
    }

    /// <summary>Lets this server act for a doctor on one patient's record. Never sent to a browser.</summary>
    public string ForVisit(AppUser patient, string doctorName) =>
        Create(patient, VisitAudience, VisitLifetime, new Claim(DoctorClaim, doctorName)).Token;

    private (string Token, DateTimeOffset ExpiresAt) Create(AppUser patient, string audience, TimeSpan lifetime, params Claim[] extra)
    {
        List<Claim> claims = [new("sub", patient.Id.ToString()), new("name", patient.FullName), .. extra];
        if (patient.DemoExpiresAtUtc is { } demoExpiresAt)
        {
            // Tells MedLog to start with sample data, and when to delete it.
            claims.Add(new Claim(DemoClaim, demoExpiresAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)));
        }

        var now = clock.GetUtcNow();
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = jwt.Value.Issuer,
            Audience = audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = (now + lifetime).UtcDateTime,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Value.SigningKey!)), SecurityAlgorithms.HmacSha256),
        });

        return (token, now + lifetime);
    }
}
