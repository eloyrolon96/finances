using System.ComponentModel;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Finances.Domain;
using Finances.Infrastructure;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Finances.Api;

internal sealed record AccountInput(
    [property: JsonConverter(typeof(LenientString)), Description("From 1 to 100 characters.")] string? Name,
    [property: JsonConverter(typeof(LenientString)), Description("bank, card or cash.")] string? Type,
    [property: JsonConverter(typeof(LenientString)), Description("EUR, USD or DKK.")] string? Currency);

internal sealed record RenameInput([property: JsonConverter(typeof(LenientString)), Description("From 1 to 100 characters.")] string? Name);

internal sealed record AccountResponse(Guid Id, string Name, string Type, string Currency);

internal static class Accounts
{
    public static void MapAccounts(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/accounts").ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("", ListAsync).WithSummary("Lists your accounts");

        group.MapPost("", CreateAsync)
            .WithSummary("Creates an account")
            .WithDescription("The type and the currency cannot be changed later.");

        group.MapGet("/{accountId:guid}", GetAsync)
            .WithSummary("Shows an account")
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/{accountId:guid}", RenameAsync)
            .WithSummary("Renames an account")
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/{accountId:guid}", DeleteAsync)
            .WithSummary("Deletes an account without transactions")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    /// <summary>The accounts of whoever makes the request. All access to accounts and transactions starts here.</summary>
    public static IQueryable<Account> AccountsOf(this FinancesDbContext db, ClaimsPrincipal principal)
    {
        var userId = SessionAuthentication.UserId(principal);
        return db.Accounts.AsNoTracking().Where(account => account.UserId == userId);
    }

    /// <summary>The same response for what belongs to others and what does not exist.</summary>
    public static ProblemHttpResult NotFound() => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound);

    private static async Task<Ok<List<AccountResponse>>> ListAsync(
        ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken) =>
        TypedResults.Ok(await db.AccountsOf(principal)
            .OrderBy(account => account.CreatedAt).ThenBy(account => account.Id)
            .Select(account => new AccountResponse(account.Id, account.Name, account.Type, account.Currency))
            .ToListAsync(cancellationToken));

    private static async Task<Results<Created<AccountResponse>, ValidationProblem>> CreateAsync(
        AccountInput input, ClaimsPrincipal principal, FinancesDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (!Account.IsValidName(input.Name))
        {
            errors["name"] = [NameError];
        }

        if (!Account.IsValidType(input.Type))
        {
            errors["type"] = [$"The type must be one of these: {string.Join(", ", Account.Types)}."];
        }

        if (!Account.IsValidCurrency(input.Currency))
        {
            errors["currency"] = [$"The currency must be one of these: {string.Join(", ", Account.Currencies)}."];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var account = new Account(
            Guid.CreateVersion7(),
            SessionAuthentication.UserId(principal),
            input.Name!,
            input.Type!,
            input.Currency!,
            clock.GetUtcNow());
        db.Accounts.Add(account);
        await db.SaveChangesAsync(cancellationToken);

        return TypedResults.Created(
            $"/accounts/{account.Id}", new AccountResponse(account.Id, account.Name, account.Type, account.Currency));
    }

    private static async Task<Results<Ok<AccountResponse>, ProblemHttpResult>> GetAsync(
        Guid accountId, ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken)
    {
        var owned = await db.AccountsOf(principal)
            .Where(account => account.Id == accountId)
            .Select(account => new AccountResponse(account.Id, account.Name, account.Type, account.Currency))
            .SingleOrDefaultAsync(cancellationToken);
        return owned is null ? NotFound() : TypedResults.Ok(owned);
    }

    private static async Task<Results<Ok<AccountResponse>, ValidationProblem, ProblemHttpResult>> RenameAsync(
        Guid accountId, RenameInput input, ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken)
    {
        if (!Account.IsValidName(input.Name))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["name"] = [NameError] });
        }

        await db.AccountsOf(principal)
            .Where(account => account.Id == accountId)
            .ExecuteUpdateAsync(changes => changes.SetProperty(account => account.Name, input.Name), cancellationToken);

        // If it is not theirs nothing was changed, and this query does not find it either.
        var response = await GetAsync(accountId, principal, db, cancellationToken);
        return response.Result is Ok<AccountResponse> owned ? owned : NotFound();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        Guid accountId, ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken)
    {
        // Before locking the account: if an import is using it, respond without waiting for it.
        if (await HasPendingImportsAsync())
        {
            return WithPendingImport();
        }

        var userId = SessionAuthentication.UserId(principal);
        await using var dbTransaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // While the account is locked, no transactions or imports can be added to it.
        var locked = await db.Database
            .SqlQuery<Guid>($"""SELECT id AS "Value" FROM accounts WHERE id = {accountId} AND user_id = {userId} FOR UPDATE""")
            .ToListAsync(cancellationToken);
        if (locked.Count == 0)
        {
            return NotFound();
        }

        if (await HasPendingImportsAsync())
        {
            return WithPendingImport();
        }

        if (await db.Transactions.AnyAsync(transaction => transaction.AccountId == accountId, cancellationToken))
        {
            return TypedResults.Problem("The account has transactions.", statusCode: StatusCodes.Status409Conflict);
        }

        await db.Imports.Where(import => import.AccountId == accountId).ExecuteDeleteAsync(cancellationToken);
        await db.AccountsOf(principal).Where(account => account.Id == accountId).ExecuteDeleteAsync(cancellationToken);
        await dbTransaction.CommitAsync(cancellationToken);
        return TypedResults.NoContent();

        Task<bool> HasPendingImportsAsync() => db.AccountsOf(principal).AnyAsync(
            account => account.Id == accountId && db.Imports.Any(
                import => import.AccountId == account.Id && import.Status == StatementImport.Pending),
            cancellationToken);
    }

    private static ProblemHttpResult WithPendingImport() =>
        TypedResults.Problem("The account has a pending import.", statusCode: StatusCodes.Status409Conflict);

    private static readonly string NameError =
        $"The name must have between 1 and {Account.MaxNameLength} characters, without line breaks.";
}
