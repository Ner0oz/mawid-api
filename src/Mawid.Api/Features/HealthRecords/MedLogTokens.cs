using System.Security.Claims;
using System.Text;
using Mawid.Api.Features.Auth;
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

    private static readonly TimeSpan PatientLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan VisitLifetime = TimeSpan.FromMinutes(1);

    /// <summary>Lets the patient's own browser open their MedLog record.</summary>
    public MedLogTokenResponse ForPatient(Guid patientId, string patientName) =>
        Create(patientId, patientName, PatientAudience, PatientLifetime);

    /// <summary>Lets this server act for a doctor on one patient's record. Never sent to a browser.</summary>
    public string ForVisit(Guid patientId, string patientName, string doctorName) =>
        Create(patientId, patientName, VisitAudience, VisitLifetime, new Claim(DoctorClaim, doctorName)).AccessToken;

    private MedLogTokenResponse Create(Guid patientId, string patientName, string audience, TimeSpan lifetime, params Claim[] extra)
    {
        var now = clock.GetUtcNow();
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = jwt.Value.Issuer,
            Audience = audience,
            Subject = new ClaimsIdentity([new Claim("sub", patientId.ToString()), new Claim("name", patientName), .. extra]),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = (now + lifetime).UtcDateTime,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Value.SigningKey!)), SecurityAlgorithms.HmacSha256),
        });

        return new MedLogTokenResponse(token, now + lifetime);
    }
}
