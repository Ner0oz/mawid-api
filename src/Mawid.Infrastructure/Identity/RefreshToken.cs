namespace Mawid.Infrastructure.Identity;

public class RefreshToken
{
    public Guid Id { get; init; }

    public required Guid UserId { get; init; }

    /// <summary>SHA-256 of the token as hex. The token itself is never stored.</summary>
    public required string TokenHash { get; init; }

    public required DateTimeOffset ExpiresAtUtc { get; init; }

    public DateTimeOffset? RevokedAtUtc { get; init; }
}
