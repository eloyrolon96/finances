using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Finances.Domain;
using Finances.Infrastructure;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Finances.Api;

/// <summary>The mark arrives unconverted, to tell a missing value from an invalid one.</summary>
internal sealed record CategoryInput(
    [property: JsonConverter(typeof(LenientString)), Description("From 1 to 50 characters, without the spaces at the ends.")] string? Name,
    JsonElement ExcludedFromReports);

internal sealed record CategoryResponse(
    Guid Id, string Name, [property: Description("Whether its transactions are left out of the reports.")] bool ExcludedFromReports);

internal static class Categories
{
    public static void MapCategories(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/categories").ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("", ListAsync).WithSummary("Lists your categories");

        group.MapPost("", CreateAsync)
            .WithSummary("Creates a category")
            .WithDescription($"Up to {Category.MaxPerUser} per person, with different names.")
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/{categoryId:guid}", GetAsync)
            .WithSummary("Shows a category")
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/{categoryId:guid}", RenameAsync)
            .WithSummary("Renames a category")
            .WithDescription("Without excludedFromReports, it keeps the one it had.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapDelete("/{categoryId:guid}", DeleteAsync)
            .WithSummary("Deletes a category and its rules")
            .WithDescription("Its transactions remain without a category.")
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>The categories of whoever makes the request.</summary>
    public static IQueryable<Category> CategoriesOf(this FinancesDbContext db, ClaimsPrincipal principal)
    {
        var userId = SessionAuthentication.UserId(principal);
        return db.Categories.AsNoTracking().Where(category => category.UserId == userId);
    }

    private static async Task<Ok<List<CategoryResponse>>> ListAsync(
        ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken) =>
        TypedResults.Ok(await db.CategoriesOf(principal)
            .OrderBy(category => category.NameKey)
            .Select(category => new CategoryResponse(category.Id, category.Name, category.ExcludedFromReports))
            .ToListAsync(cancellationToken));

    private static async Task<Results<Created<CategoryResponse>, ValidationProblem, ProblemHttpResult>> CreateAsync(
        CategoryInput input, ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken)
    {
        if (!TryRead(input, out var name, out var excluded, out var errors))
        {
            return TypedResults.ValidationProblem(errors);
        }

        var category = new Category(
            Guid.CreateVersion7(), SessionAuthentication.UserId(principal), name, excludedFromReports: excluded ?? false);
        await using var dbTransaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.LockUserAsync(category.UserId, cancellationToken);
        if (await db.CategoriesOf(principal).AnyAsync(other => other.NameKey == category.NameKey, cancellationToken))
        {
            return Repeated();
        }

        if (await db.CategoriesOf(principal).CountAsync(cancellationToken) >= Category.MaxPerUser)
        {
            return TypedResults.Problem(
                $"There can be at most {Category.MaxPerUser} categories.", statusCode: StatusCodes.Status409Conflict);
        }

        db.Categories.Add(category);
        await db.SaveChangesAsync(cancellationToken);
        await dbTransaction.CommitAsync(cancellationToken);
        return TypedResults.Created($"/categories/{category.Id}", new CategoryResponse(category.Id, category.Name, category.ExcludedFromReports));
    }

    private static async Task<Results<Ok<CategoryResponse>, ProblemHttpResult>> GetAsync(
        Guid categoryId, ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken)
    {
        var owned = await db.CategoriesOf(principal)
            .Where(category => category.Id == categoryId)
            .Select(category => new CategoryResponse(category.Id, category.Name, category.ExcludedFromReports))
            .SingleOrDefaultAsync(cancellationToken);
        return owned is null ? Accounts.NotFound() : TypedResults.Ok(owned);
    }

    private static async Task<Results<Ok<CategoryResponse>, ValidationProblem, ProblemHttpResult>> RenameAsync(
        Guid categoryId, CategoryInput input, ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken)
    {
        if (!TryRead(input, out var name, out var excluded, out var errors))
        {
            return TypedResults.ValidationProblem(errors);
        }

        var key = Category.KeyOf(name);
        await using var dbTransaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.LockUserAsync(SessionAuthentication.UserId(principal), cancellationToken);
        if (!await db.CategoriesOf(principal).AnyAsync(category => category.Id == categoryId, cancellationToken))
        {
            return Accounts.NotFound();
        }

        if (await db.CategoriesOf(principal)
            .AnyAsync(category => category.Id != categoryId && category.NameKey == key, cancellationToken))
        {
            return Repeated();
        }

        await db.CategoriesOf(principal)
            .Where(category => category.Id == categoryId)
            .ExecuteUpdateAsync(
                changes => changes
                    .SetProperty(category => category.Name, name)
                    .SetProperty(category => category.NameKey, key)
                    .SetProperty(category => category.ExcludedFromReports, category => excluded ?? category.ExcludedFromReports),
                cancellationToken);

        // It may have been deleted in the meantime: then this query does not find it.
        var response = await GetAsync(categoryId, principal, db, cancellationToken);
        await dbTransaction.CommitAsync(cancellationToken);
        return response.Result is Ok<CategoryResponse> owned ? owned : Accounts.NotFound();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        Guid categoryId, ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken)
    {
        // The database deletes its rules and leaves its transactions without a category.
        var deleted = await db.CategoriesOf(principal)
            .Where(category => category.Id == categoryId)
            .ExecuteDeleteAsync(cancellationToken);
        return deleted == 0 ? Accounts.NotFound() : TypedResults.NoContent();
    }

    /// <param name="excluded"><c>null</c> if the request does not mention it.</param>
    private static bool TryRead(
        CategoryInput input, [NotNullWhen(true)] out string? name, out bool? excluded, out Dictionary<string, string[]> errors)
    {
        errors = [];
        name = input.Name?.Trim();
        if (!Category.IsValidName(name))
        {
            errors["name"] = [$"The name must have between 1 and {Category.MaxNameLength} characters, without line breaks."];
        }

        var mark = input.ExcludedFromReports.ValueKind;
        excluded = mark is JsonValueKind.True or JsonValueKind.False ? mark == JsonValueKind.True : null;
        if (excluded is null && mark != JsonValueKind.Undefined)
        {
            errors["excludedFromReports"] = ["It must be true or false."];
        }

        return errors.Count == 0;
    }

    private static ProblemHttpResult Repeated() =>
        TypedResults.Problem("There is already a category with that name.", statusCode: StatusCodes.Status409Conflict);
}
