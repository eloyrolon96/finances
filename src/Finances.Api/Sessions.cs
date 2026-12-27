using System.Security.Claims;
using Finances.Domain;
using Finances.Infrastructure;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Finances.Api;

internal sealed record SessionResponse(string Token, DateTimeOffset ExpiresAt);

internal static class Sessions
{
    // Hash of a password nobody uses: it evens out the response time when the email does not exist.
    private static string? placeholderHash;

    public static void MapSessions(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/sessions", StartAsync)
            .AllowAnonymous()
            .WithSummary("Logs in")
            .WithDescription(
                "Returns the token to send in all other requests as \"Authorization: Bearer\". "
                + "It expires after 7 days without use. Five failures in a row block the email for 15 minutes.")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        routes.MapDelete("/sessions/current", EndAsync)
            .WithSummary("Logs out of the current session")
            .ProducesProblem(StatusCodes.Status401Unauthorized);
    }

    private static async Task<Results<Ok<SessionResponse>, ValidationProblem, ProblemHttpResult>> StartAsync(
        Credentials input,
        FinancesDbContext db,
        LoginAttemptGuard attempts,
        IPasswordHasher<Email> hasher,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (!Email.TryCreate(input.Email, out var email))
        {
            errors["email"] = ["The email is not valid."];
        }

        if (string.IsNullOrEmpty(input.Password))
        {
            errors["password"] = ["The password is missing."];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        if (!await attempts.RegisterAsync(email!, cancellationToken))
        {
            return TypedResults.Problem(
                "Too many failed attempts. Try again later.", statusCode: StatusCodes.Status429TooManyRequests);
        }

        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Email == email, cancellationToken);
        var hash = user?.PasswordHash ?? (placeholderHash ??= hasher.HashPassword(email!, SessionToken.Generate()));
        var matches = hasher.VerifyHashedPassword(email!, hash, input.Password!) != PasswordVerificationResult.Failed;
        if (user is null || !matches)
        {
            return TypedResults.Problem("The email or the password is incorrect.", statusCode: StatusCodes.Status401Unauthorized);
        }

        await attempts.ForgetAsync(email!, cancellationToken);

        var token = SessionToken.Generate();
        var now = clock.GetUtcNow();
        db.Sessions.Add(new Session(Guid.CreateVersion7(), user.Id, SessionToken.Hash(token), now, now));
        await db.SaveChangesAsync(cancellationToken);

        return TypedResults.Ok(new SessionResponse(token, now + Session.MaxLifetime));
    }

    private static async Task<NoContent> EndAsync(ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken)
    {
        var id = SessionAuthentication.SessionId(principal);
        await db.Sessions.Where(session => session.Id == id).ExecuteDeleteAsync(cancellationToken);
        return TypedResults.NoContent();
    }
}
