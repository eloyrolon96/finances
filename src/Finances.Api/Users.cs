using System.Security.Claims;
using Finances.Domain;
using Finances.Infrastructure;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Finances.Api;

internal sealed record Credentials(string? Email, string? Password);

internal sealed record UserResponse(Guid Id, string Email);

internal static class Users
{
    public static void MapUsers(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/users", RegisterAsync)
            .AllowAnonymous()
            .WithSummary("Creates a user")
            .WithDescription("The password must have between 12 and 128 characters.")
            .ProducesProblem(StatusCodes.Status409Conflict);

        routes.MapGet("/users/me", GetCurrentAsync)
            .WithSummary("Shows the user of the session")
            .ProducesProblem(StatusCodes.Status401Unauthorized);
    }

    private static async Task<Results<Created<UserResponse>, ValidationProblem, ProblemHttpResult>> RegisterAsync(
        Credentials input,
        FinancesDbContext db,
        IPasswordHasher<Email> hasher,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (!Email.TryCreate(input.Email, out var email))
        {
            errors["email"] = ["The email is not valid."];
        }

        if (!User.IsValidPassword(input.Password))
        {
            errors["password"] =
                [$"The password must have between {User.MinPasswordLength} and {User.MaxPasswordLength} characters."];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        if (await db.Users.AnyAsync(candidate => candidate.Email == email, cancellationToken))
        {
            return DuplicateEmail();
        }

        var user = new User(Guid.CreateVersion7(), email!, hasher.HashPassword(email!, input.Password!), clock.GetUtcNow());

        await using var dbTransaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Another registration with the same email may be saved between the query and the insert. With ON CONFLICT
        // the database discards it without an error: the error would leave the email in the PostgreSQL logs.
        var inserted = await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO users (id, email, password_hash, created_at)
            VALUES ({user.Id}, {user.Email.Value}, {user.PasswordHash}, {user.CreatedAt})
            ON CONFLICT (email) DO NOTHING
            """,
            cancellationToken);
        if (inserted == 0)
        {
            return DuplicateEmail();
        }

        db.Categories.AddRange(Category.InitialNames.Select(name => new Category(Guid.CreateVersion7(), user.Id, name)));
        await db.SaveChangesAsync(cancellationToken);
        await dbTransaction.CommitAsync(cancellationToken);

        return TypedResults.Created("/users/me", new UserResponse(user.Id, user.Email.Value));
    }

    private static async Task<Ok<UserResponse>> GetCurrentAsync(ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken)
    {
        var id = SessionAuthentication.UserId(principal);
        var user = await db.Users.AsNoTracking().SingleAsync(owned => owned.Id == id, cancellationToken);
        return TypedResults.Ok(new UserResponse(user.Id, user.Email.Value));
    }

    private static ProblemHttpResult DuplicateEmail() =>
        TypedResults.Problem("A user with that email already exists.", statusCode: StatusCodes.Status409Conflict);
}
