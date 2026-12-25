using Microsoft.AspNetCore.Identity;

namespace Mawid.Infrastructure.Identity;

/// <summary>Holds only what booking needs: no date of birth, ID number or medical data.</summary>
public class AppUser : IdentityUser<Guid>
{
    public required string FullName { get; set; }

    /// <summary>Set for the accounts of a demo visitor. They have no password, and are deleted after this.</summary>
    public DateTimeOffset? DemoExpiresAtUtc { get; init; }
}
