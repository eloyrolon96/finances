using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Finances.Domain;
using Finances.Infrastructure;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Finances.Api;

internal sealed record RuleInput(
    [property: JsonConverter(typeof(LenientString))]
    [property: Description("What the description must contain, ignoring uppercase and lowercase. From 1 to 200 characters, without the spaces at the ends.")]
    string? Text,
    [property: JsonConverter(typeof(LenientString)), Description("The category it assigns.")] string? CategoryId);

internal sealed record RuleResponse(Guid Id, string Text, Guid CategoryId);

internal sealed record ApplicationResponse([property: Description("How many transactions got a category.")] int Changed);

internal static class Rules
{
    public static void MapRules(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/rules").ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("", ListAsync).WithSummary("Lists your categorization rules");

        group.MapPost("", CreateAsync)
            .WithSummary("Creates a rule")
            .WithDescription(
                $"It applies to new transactions. If several match, the longest text wins. Up to {CategoryRule.MaxPerUser} per person, with different texts.")
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/{ruleId:guid}", GetAsync)
            .WithSummary("Shows a rule")
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/{ruleId:guid}", UpdateAsync)
            .WithSummary("Updates a rule")
            .WithDescription("Existing transactions do not change.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapDelete("/{ruleId:guid}", DeleteAsync)
            .WithSummary("Deletes a rule")
            .WithDescription("Existing transactions do not change.")
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/apply", ApplyAsync)
            .WithSummary("Applies the rules to all your transactions without a category")
            .WithDescription("The ones that already have a category do not change.");
    }

    private static async Task<Ok<ApplicationResponse>> ApplyAsync(
        ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken) =>
        TypedResults.Ok(new ApplicationResponse(
            await db.ApplyRulesAsync(SessionAuthentication.UserId(principal), cancellationToken)));

    private static async Task<Ok<List<RuleResponse>>> ListAsync(
        ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken) =>
        TypedResults.Ok(await db.RulesOf(principal)
            .OrderBy(rule => rule.TextKey)
            .Select(rule => new RuleResponse(rule.Id, rule.Text, rule.CategoryId))
            .ToListAsync(cancellationToken));

    private static async Task<Results<Created<RuleResponse>, ValidationProblem, ProblemHttpResult>> CreateAsync(
        RuleInput input, ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken)
    {
        if (!TryRead(input, out var text, out var categoryId, out var errors))
        {
            return TypedResults.ValidationProblem(errors);
        }

        var rule = new CategoryRule(Guid.CreateVersion7(), SessionAuthentication.UserId(principal), categoryId, text);
        await using var dbTransaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.LockUserAsync(rule.UserId, cancellationToken);
        if (!await db.LockCategoryAsync(rule.UserId, categoryId, cancellationToken))
        {
            return UnknownCategory("categoryId");
        }

        if (await db.RulesOf(principal).AnyAsync(other => other.TextKey == rule.TextKey, cancellationToken))
        {
            return Repeated();
        }

        if (await db.RulesOf(principal).CountAsync(cancellationToken) >= CategoryRule.MaxPerUser)
        {
            return TypedResults.Problem(
                $"There can be at most {CategoryRule.MaxPerUser} rules.", statusCode: StatusCodes.Status409Conflict);
        }

        db.CategoryRules.Add(rule);
        await db.SaveChangesAsync(cancellationToken);
        await dbTransaction.CommitAsync(cancellationToken);
        return TypedResults.Created($"/rules/{rule.Id}", new RuleResponse(rule.Id, rule.Text, rule.CategoryId));
    }

    private static async Task<Results<Ok<RuleResponse>, ProblemHttpResult>> GetAsync(
        Guid ruleId, ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken)
    {
        var owned = await db.RulesOf(principal)
            .Where(rule => rule.Id == ruleId)
            .Select(rule => new RuleResponse(rule.Id, rule.Text, rule.CategoryId))
            .SingleOrDefaultAsync(cancellationToken);
        return owned is null ? Accounts.NotFound() : TypedResults.Ok(owned);
    }

    private static async Task<Results<Ok<RuleResponse>, ValidationProblem, ProblemHttpResult>> UpdateAsync(
        Guid ruleId, RuleInput input, ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken)
    {
        if (!TryRead(input, out var text, out var categoryId, out var errors))
        {
            return TypedResults.ValidationProblem(errors);
        }

        var (userId, key) = (SessionAuthentication.UserId(principal), CategoryRule.KeyOf(text));
        await using var dbTransaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.LockUserAsync(userId, cancellationToken);
        if (!await db.RulesOf(principal).AnyAsync(rule => rule.Id == ruleId, cancellationToken))
        {
            return Accounts.NotFound();
        }

        if (!await db.LockCategoryAsync(userId, categoryId, cancellationToken))
        {
            return UnknownCategory("categoryId");
        }

        if (await db.RulesOf(principal).AnyAsync(rule => rule.Id != ruleId && rule.TextKey == key, cancellationToken))
        {
            return Repeated();
        }

        var updated = await db.RulesOf(principal)
            .Where(rule => rule.Id == ruleId)
            .ExecuteUpdateAsync(
                changes => changes
                    .SetProperty(rule => rule.Text, text)
                    .SetProperty(rule => rule.TextKey, key)
                    .SetProperty(rule => rule.CategoryId, categoryId),
                cancellationToken);
        await dbTransaction.CommitAsync(cancellationToken);
        // It may have been deleted in the meantime, together with its previous category.
        return updated == 0 ? Accounts.NotFound() : TypedResults.Ok(new RuleResponse(ruleId, text, categoryId));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        Guid ruleId, ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken)
    {
        var deleted = await db.RulesOf(principal).Where(rule => rule.Id == ruleId).ExecuteDeleteAsync(cancellationToken);
        return deleted == 0 ? Accounts.NotFound() : TypedResults.NoContent();
    }

    /// <summary>The same response for a category that belongs to others and one that does not exist.</summary>
    public static ValidationProblem UnknownCategory(string field) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [CategoryError] });

    public const string CategoryError = "It must be the identifier of one of your categories.";

    private static IQueryable<CategoryRule> RulesOf(this FinancesDbContext db, ClaimsPrincipal principal)
    {
        var userId = SessionAuthentication.UserId(principal);
        return db.CategoryRules.AsNoTracking().Where(rule => rule.UserId == userId);
    }

    private static bool TryRead(
        RuleInput input, [NotNullWhen(true)] out string? text, out Guid categoryId, out Dictionary<string, string[]> errors)
    {
        errors = [];
        text = input.Text?.Trim();
        if (!CategoryRule.IsValidText(text))
        {
            errors["text"] = [$"The text must have between 1 and {CategoryRule.MaxTextLength} characters, without line breaks."];
        }

        if (!Guid.TryParse(input.CategoryId, out categoryId))
        {
            errors["categoryId"] = [CategoryError];
        }

        return errors.Count == 0;
    }

    private static ProblemHttpResult Repeated() =>
        TypedResults.Problem("There is already a rule with that text.", statusCode: StatusCodes.Status409Conflict);
}
