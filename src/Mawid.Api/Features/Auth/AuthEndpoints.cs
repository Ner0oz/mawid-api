using System.Security.Claims;
using Mawid.Api.Common;
using Mawid.Domain;
using Mawid.Infrastructure;
using Mawid.Infrastructure.Identity;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Mawid.Api.Features.Auth;

public static class AuthEndpoints
{
    // Checked when the email is unknown, so response time doesn't reveal which emails have accounts.
    private static readonly AppUser DummyUser = new() { FullName = "" };
    private static readonly string DummyPasswordHash = new PasswordHasher<AppUser>().HashPassword(DummyUser, Guid.NewGuid().ToString());

    public static void MapAuthEndpoints(this IEndpointRouteBuilder routes)
    {
        var auth = routes.MapGroup("/auth").WithTags("Auth");

        auth.MapPost("/register", RegisterAsync)
            .Validate<RegisterRequest>()
            .RequireRateLimiting(AuthSetup.RateLimitPolicy)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithSummary("Create a patient account");

        auth.MapPost("/login", LoginAsync)
            .Validate<LoginRequest>()
            .RequireRateLimiting(AuthSetup.RateLimitPolicy)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithSummary("Get an access token and a refresh token");

        // Anonymous on purpose: the access token has usually expired, and the refresh token is the credential.
        auth.MapPost("/refresh", RefreshAsync)
            .Validate<RefreshRequest>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithSummary("Swap a refresh token for a new pair");

        routes.MapGet("/me", GetMeAsync)
            .RequireAuthorization()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithTags("Auth")
            .WithSummary("Get the signed-in user's profile");
    }

    private static async Task<Results<Created<UserResponse>, ProblemHttpResult>> RegisterAsync(
        RegisterRequest request, UserManager<AppUser> users, MawidDbContext db, CancellationToken cancellationToken)
    {
        var user = new AppUser
        {
            UserName = request.Email,
            Email = request.Email,
            FullName = request.FullName.Trim(),
            PhoneNumber = request.PhoneNumber,
        };

        // The account and its role are saved together or not at all.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var created = await users.CreateAsync(user, request.Password);
            if (created.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName)))
            {
                return EmailTaken();
            }

            ThrowIfFailed(created);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Two registrations raced past Identity's own check, and the database stopped the second.
            return EmailTaken();
        }

        ThrowIfFailed(await users.AddToRoleAsync(user, Roles.Patient));
        await transaction.CommitAsync(cancellationToken);

        return TypedResults.Created("/api/v1/me", ToResponse(user, Roles.Patient));
    }

    private static async Task<Results<Ok<TokenResponse>, ProblemHttpResult>> LoginAsync(
        LoginRequest request, UserManager<AppUser> users, TokenService tokens, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(request.Email);
        if (user is null)
        {
            users.PasswordHasher.VerifyHashedPassword(DummyUser, DummyPasswordHash, request.Password);
        }

        if (user is null || !await users.CheckPasswordAsync(user, request.Password))
        {
            return Unauthorized("The email or password is wrong.");
        }

        return TypedResults.Ok(await tokens.IssueAsync(user, cancellationToken));
    }

    private static async Task<Results<Ok<TokenResponse>, ProblemHttpResult>> RefreshAsync(
        RefreshRequest request, TokenService tokens, CancellationToken cancellationToken) =>
        await tokens.RefreshAsync(request.RefreshToken, cancellationToken) is { } pair
            ? TypedResults.Ok(pair)
            : Unauthorized("The refresh token is invalid or has expired. Sign in again.");

    private static async Task<Results<Ok<UserResponse>, UnauthorizedHttpResult>> GetMeAsync(
        ClaimsPrincipal principal, UserManager<AppUser> users)
    {
        // Null when the account was deleted after the token was issued.
        var user = await users.FindByIdAsync(principal.FindFirstValue(AuthClaims.UserId)!);

        return user is null
            ? TypedResults.Unauthorized()
            : TypedResults.Ok(ToResponse(user, (await users.GetRolesAsync(user)).Single()));
    }

    private static UserResponse ToResponse(AppUser user, string role) =>
        new(user.Id, user.Email!, user.FullName, user.PhoneNumber!, role);

    private static ProblemHttpResult EmailTaken() =>
        TypedResults.Problem("An account with this email already exists.", statusCode: StatusCodes.Status409Conflict);

    private static ProblemHttpResult Unauthorized(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status401Unauthorized);

    private static void ThrowIfFailed(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"Identity error: {string.Join(", ", result.Errors.Select(e => e.Code))}");
        }
    }
}
