using System.Buffers.Text;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Mawid.Infrastructure;
using Mawid.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Mawid.Api.Features.Auth;

public sealed class TokenService(
    MawidDbContext db,
    UserManager<AppUser> users,
    IOptions<JwtOptions> jwtOptions,
    TimeProvider clock)
{
    public static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(14);

    public async Task<TokenResponse> IssueAsync(AppUser user, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var expiresAt = now + AccessTokenLifetime;
        var accessToken = CreateAccessToken(user, await users.GetRolesAsync(user), now, expiresAt);
        var refreshToken = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(64));

        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = Hash(refreshToken),
            ExpiresAtUtc = now + RefreshTokenLifetime,
        });
        await db.SaveChangesAsync(cancellationToken);

        return new TokenResponse(accessToken, expiresAt, refreshToken);
    }

    /// <summary>Swaps a refresh token for a new pair, or returns null if it is unknown, expired or already used.</summary>
    public async Task<TokenResponse?> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var hash = Hash(refreshToken);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // One conditional UPDATE, so two requests racing with the same token can't both succeed.
        var revoked = await db.RefreshTokens
            .Where(t => t.TokenHash == hash && t.RevokedAtUtc == null && t.ExpiresAtUtc > now)
            .ExecuteUpdateAsync(set => set.SetProperty(t => t.RevokedAtUtc, now), cancellationToken);

        if (revoked == 0)
        {
            return null;
        }

        var user = await db.Users.SingleAsync(
            u => db.RefreshTokens.Any(t => t.TokenHash == hash && t.UserId == u.Id), cancellationToken);
        var tokens = await IssueAsync(user, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return tokens;
    }

    private string CreateAccessToken(AppUser user, IEnumerable<string> roles, DateTimeOffset now, DateTimeOffset expiresAt)
    {
        var jwt = jwtOptions.Value;

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            Subject = new ClaimsIdentity(
            [
                new Claim(AuthClaims.UserId, user.Id.ToString()),
                .. roles.Select(role => new Claim(AuthClaims.Role, role)),
            ]),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(jwt.GetSecurityKey(), SecurityAlgorithms.HmacSha256),
        });
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
