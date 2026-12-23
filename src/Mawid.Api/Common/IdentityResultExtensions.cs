using Microsoft.AspNetCore.Identity;

namespace Mawid.Api.Common;

public static class IdentityResultExtensions
{
    /// <summary>For failures that are bugs, not something the caller can fix.</summary>
    public static void ThrowIfFailed(this IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"Identity error: {string.Join(", ", result.Errors.Select(e => e.Code))}");
        }
    }
}
