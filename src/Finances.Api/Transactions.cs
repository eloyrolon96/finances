using System.ComponentModel;
using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Finances.Domain;
using Finances.Infrastructure;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Finances.Api;

/// <summary>
/// The date and the amount arrive unconverted: automatic conversion rejects the request without saying
/// which field is wrong, and rounds amounts with too many decimals.
/// </summary>
internal record TransactionInput(
    [property: JsonConverter(typeof(LenientString)), Description("In the format YYYY-MM-DD.")] string? Date,
    JsonElement? Amount,
    [property: JsonConverter(typeof(LenientString)), Description("From 1 to 200 characters.")] string? Description);

/// <summary>Only when creating: correcting a transaction does not touch its category.</summary>
internal sealed record NewTransactionInput(string? Date, JsonElement? Amount, string? Description, JsonElement CategoryId)
    : TransactionInput(Date, Amount, Description);

/// <summary>The category arrives unconverted, to tell <c>null</c> from a missing or invalid value.</summary>
internal sealed record CategoryAssignment(JsonElement CategoryId);

internal sealed record TransactionResponse(
    Guid Id, DateOnly Date, decimal Amount, string Currency, string Description, Guid? CategoryId);

internal sealed record TransactionPage(IReadOnlyList<TransactionResponse> Transactions, int Page, int PageSize, bool HasMore);

internal static class Transactions
{
    internal const int DefaultPageSize = 50;
    internal const int MaxPageSize = 100;
    internal const int MaxPage = 1_000_000;
    private const string WithoutCategory = "none";

    public static void MapTransactions(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/accounts/{accountId:guid}/transactions")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("", ListAsync)
            .WithSummary("Lists the transactions of an account")
            .WithDescription("From newest to oldest.");
        group.MapPost("", CreateAsync)
            .WithSummary("Adds a transaction")
            .WithDescription("Without a category, it gets the one of the rules, if any matches.");
        group.MapGet("/{transactionId:guid}", GetAsync).WithSummary("Shows a transaction");
        group.MapPut("/{transactionId:guid}", UpdateAsync)
            .WithSummary("Updates a transaction")
            .WithDescription("Its category does not change.");
        group.MapPut("/{transactionId:guid}/category", AssignCategoryAsync)
            .WithSummary("Assigns a category to a transaction, or removes it");
        group.MapDelete("/{transactionId:guid}", DeleteAsync).WithSummary("Deletes a transaction");
    }

    private static async Task<Results<Ok<TransactionPage>, ValidationProblem, ProblemHttpResult>> ListAsync(
        Guid accountId,
        [Description("First date included, YYYY-MM-DD.")] string? from,
        [Description("Last date included, YYYY-MM-DD.")] string? to,
        [Description("Identifier of a category, or none for the transactions without one.")] string? category,
        [Description("Page number, starting at 1.")] string? page,
        [Description("Transactions per page, from 1 to 100. Defaults to 50.")] string? pageSize,
        ClaimsPrincipal principal,
        FinancesDbContext db,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        DateOnly firstDate = default, lastDate = default;
        if (from is not null && !TryReadDate(from, out firstDate))
        {
            errors["from"] = [DateError];
        }

        if (to is not null && !TryReadDate(to, out lastDate))
        {
            errors["to"] = [DateError];
        }

        if (errors.Count == 0 && from is not null && to is not null && lastDate < firstDate)
        {
            errors["to"] = ["The period ends before it starts."];
        }

        Guid categoryId = default;
        if (category is not null and not WithoutCategory && !Guid.TryParse(category, out categoryId))
        {
            errors["category"] = [Rules.CategoryError];
        }

        if (!TryReadInteger(page, 1, MaxPage, out var pageNumber))
        {
            errors["page"] = [$"The page must be a number between 1 and {MaxPage}."];
        }

        if (!TryReadInteger(pageSize, DefaultPageSize, MaxPageSize, out var size))
        {
            errors["pageSize"] = [$"The page size must be a number between 1 and {MaxPageSize}."];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        if (!await db.AccountsOf(principal).AnyAsync(account => account.Id == accountId, cancellationToken))
        {
            return Accounts.NotFound();
        }

        var query = db.TransactionsOf(principal, accountId);
        if (from is not null)
        {
            query = query.Where(transaction => transaction.Date >= firstDate);
        }

        if (to is not null)
        {
            query = query.Where(transaction => transaction.Date <= lastDate);
        }

        if (category == WithoutCategory)
        {
            query = query.Where(transaction => transaction.CategoryId == null);
        }
        else if (category is not null)
        {
            if (!await db.CategoriesOf(principal).AnyAsync(owned => owned.Id == categoryId, cancellationToken))
            {
                return Rules.UnknownCategory("category");
            }

            query = query.Where(transaction => transaction.CategoryId == categoryId);
        }

        // Asks for one extra to know if there is another page. The id breaks ties on the same date.
        var transactions = await query
            .OrderByDescending(transaction => transaction.Date).ThenByDescending(transaction => transaction.Id)
            .Skip((pageNumber - 1) * size)
            .Take(size + 1)
            .Select(transaction => new TransactionResponse(
                transaction.Id, transaction.Date, transaction.Amount, transaction.Currency, transaction.Description, transaction.CategoryId))
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(new TransactionPage(
            [.. transactions.Take(size)], pageNumber, size, HasMore: transactions.Count > size));
    }

    private static async Task<Results<Created<TransactionResponse>, ValidationProblem, ProblemHttpResult>> CreateAsync(
        Guid accountId,
        NewTransactionInput input,
        ClaimsPrincipal principal,
        FinancesDbContext db,
        ReviewWorker reviews,
        CancellationToken cancellationToken)
    {
        var errors = Validate(input, out var date, out var amount);
        Guid? categoryId = null;
        if (input.CategoryId.ValueKind != JsonValueKind.Undefined && !TryReadCategory(input.CategoryId, out categoryId))
        {
            errors["categoryId"] = [Rules.CategoryError];
        }

        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var currency = await db.AccountsOf(principal)
            .Where(account => account.Id == accountId)
            .Select(account => account.Currency)
            .SingleOrDefaultAsync(cancellationToken);
        if (currency is null)
        {
            return Accounts.NotFound();
        }

        var userId = SessionAuthentication.UserId(principal);
        await using var dbTransaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (categoryId is null)
        {
            categoryId = (await db.LockRulesAsync(userId, cancellationToken)).Find(input.Description!);
        }
        else if (!await db.LockCategoryAsync(userId, categoryId.Value, cancellationToken))
        {
            return Rules.UnknownCategory("categoryId");
        }

        var transaction = new Transaction(
            Guid.CreateVersion7(), accountId, date, amount, currency, input.Description!, categoryId: categoryId);
        db.Transactions.Add(transaction);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await db.RequestReviewAsync(accountId, cancellationToken);
            await dbTransaction.CommitAsync(cancellationToken);
            reviews.Notify();
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.ForeignKeyViolation,
        })
        {
            // The account was deleted between the query and the insert.
            return Accounts.NotFound();
        }

        return TypedResults.Created(
            $"/accounts/{accountId}/transactions/{transaction.Id}",
            new TransactionResponse(transaction.Id, date, amount, currency, transaction.Description, categoryId));
    }

    private static async Task<Results<Ok<TransactionResponse>, ProblemHttpResult>> GetAsync(
        Guid accountId, Guid transactionId, ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken)
    {
        var owned = await db.TransactionsOf(principal, accountId)
            .Where(transaction => transaction.Id == transactionId)
            .Select(transaction => new TransactionResponse(
                transaction.Id, transaction.Date, transaction.Amount, transaction.Currency, transaction.Description, transaction.CategoryId))
            .SingleOrDefaultAsync(cancellationToken);
        return owned is null ? Accounts.NotFound() : TypedResults.Ok(owned);
    }

    private static async Task<Results<Ok<TransactionResponse>, ValidationProblem, ProblemHttpResult>> UpdateAsync(
        Guid accountId,
        Guid transactionId,
        TransactionInput input,
        ClaimsPrincipal principal,
        FinancesDbContext db,
        ReviewWorker reviews,
        CancellationToken cancellationToken)
    {
        var errors = Validate(input, out var date, out var amount);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        await using var dbTransaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.TransactionsOf(principal, accountId)
            .Where(transaction => transaction.Id == transactionId)
            .ExecuteUpdateAsync(
                changes => changes
                    .SetProperty(transaction => transaction.Date, date)
                    .SetProperty(transaction => transaction.Amount, amount)
                    .SetProperty(transaction => transaction.Description, input.Description),
                cancellationToken);

        // If it is not theirs nothing was changed, and this query does not find it either.
        var response = await GetAsync(accountId, transactionId, principal, db, cancellationToken);
        if (response.Result is not Ok<TransactionResponse> owned)
        {
            return Accounts.NotFound();
        }

        await db.RequestReviewAsync(accountId, cancellationToken);
        await dbTransaction.CommitAsync(cancellationToken);
        reviews.Notify();
        return owned;
    }

    private static async Task<Results<Ok<TransactionResponse>, ValidationProblem, ProblemHttpResult>> AssignCategoryAsync(
        Guid accountId,
        Guid transactionId,
        CategoryAssignment input,
        ClaimsPrincipal principal,
        FinancesDbContext db,
        CancellationToken cancellationToken)
    {
        if (!TryReadCategory(input.CategoryId, out var categoryId))
        {
            return Rules.UnknownCategory("categoryId");
        }

        await using var dbTransaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (categoryId is not null
            && !await db.LockCategoryAsync(SessionAuthentication.UserId(principal), categoryId.Value, cancellationToken))
        {
            return Rules.UnknownCategory("categoryId");
        }

        await db.TransactionsOf(principal, accountId)
            .Where(transaction => transaction.Id == transactionId)
            .ExecuteUpdateAsync(changes => changes.SetProperty(transaction => transaction.CategoryId, categoryId), cancellationToken);

        // As when updating: if it is not theirs, this query does not find it.
        var response = await GetAsync(accountId, transactionId, principal, db, cancellationToken);
        await dbTransaction.CommitAsync(cancellationToken);
        return response.Result is Ok<TransactionResponse> owned ? owned : Accounts.NotFound();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        Guid accountId,
        Guid transactionId,
        ClaimsPrincipal principal,
        FinancesDbContext db,
        ReviewWorker reviews,
        CancellationToken cancellationToken)
    {
        await using var dbTransaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var deleted = await db.TransactionsOf(principal, accountId)
            .Where(transaction => transaction.Id == transactionId)
            .ExecuteDeleteAsync(cancellationToken);
        if (deleted == 0)
        {
            return Accounts.NotFound();
        }

        await db.RequestReviewAsync(accountId, cancellationToken);
        await dbTransaction.CommitAsync(cancellationToken);
        reviews.Notify();
        return TypedResults.NoContent();
    }

    private static IQueryable<Transaction> TransactionsOf(this FinancesDbContext db, ClaimsPrincipal principal, Guid accountId)
    {
        var ownAccounts = db.AccountsOf(principal);
        return db.Transactions.AsNoTracking()
            .Where(transaction => transaction.AccountId == accountId && ownAccounts.Any(account => account.Id == transaction.AccountId));
    }

    private static Dictionary<string, string[]> Validate(TransactionInput input, out DateOnly date, out decimal amount)
    {
        var errors = new Dictionary<string, string[]>();
        if (!TryReadDate(input.Date, out date))
        {
            errors["date"] = [DateError];
        }

        amount = 0;
        if (input.Amount is not { ValueKind: JsonValueKind.Number } value
            || !Transaction.TryReadAmount(value.GetRawText(), out amount))
        {
            errors["amount"] =
                ["The amount must be a non-zero number, with up to 12 integer digits and 2 decimals, without exponential notation."];
        }

        if (!Transaction.IsValidDescription(input.Description))
        {
            errors["description"] =
                [$"The description must have between 1 and {Transaction.MaxDescriptionLength} characters, without line breaks."];
        }

        return errors;
    }

    /// <returns><c>true</c> with an identifier or with <c>null</c>, which means no category.</returns>
    private static bool TryReadCategory(JsonElement value, out Guid? categoryId)
    {
        categoryId = null;
        try
        {
            categoryId = value.ValueKind == JsonValueKind.String && value.TryGetGuid(out var id) ? id : null;
        }
        catch (InvalidOperationException)
        {
            // Incomplete Unicode, such as "\ud800".
        }

        return categoryId is not null || value.ValueKind == JsonValueKind.Null;
    }

    internal static bool TryReadDate(string? text, out DateOnly date) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    internal static bool TryReadInteger(string? text, int defaultValue, int max, out int number)
    {
        number = defaultValue;
        return text is null
            || (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number >= 1 && number <= max);
    }

    internal const string DateError = "The date must exist and be in the format YYYY-MM-DD.";
}
