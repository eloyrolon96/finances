using System.ComponentModel;
using System.Globalization;
using System.Security.Claims;
using Finances.Domain;
using Finances.Infrastructure;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;

namespace Finances.Api;

internal sealed record SpendingReport(
    DateOnly From,
    DateOnly To,
    [property: Description("One for each currency with transactions in the period.")] IReadOnlyList<SpendingSummary> Currencies);

internal static class Reports
{
    private const int MaxMonths = 36;

    private const string AmountsDescription =
        " Spending is a positive number, and the difference is income minus spending. A null categoryId means without a category.";

    public static void MapReports(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/reports").ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/summary", GetSummaryAsync)
            .WithSummary("Adds up what you spent and what came in during a period")
            .WithDescription(
                "Refunds reduce the spending of their category, and a category with more refunds than purchases counts as income. "
                + "Transactions without a category are not netted. The ones of excluded categories are only counted in excludedTransactions."
                + AmountsDescription)
            .WithRequiredPeriod();

        group.MapGet("/evolution", GetEvolutionAsync)
            .WithSummary("Adds up each month between two")
            .WithDescription(
                $"Up to {MaxMonths} months, each one equal to its summary. Refunds are netted within each month, "
                + "so the months may not add up to the spending of the whole period."
                + AmountsDescription)
            .WithRequiredPeriod();
    }

    /// <summary>They are declared as optional to give an error that says which one is missing.</summary>
    private static void WithRequiredPeriod(this RouteHandlerBuilder endpoint) =>
        endpoint.AddOpenApiOperationTransformer((operation, _, _) =>
        {
            foreach (var parameter in (operation.Parameters ?? []).OfType<OpenApiParameter>())
            {
                parameter.Required = parameter.Name is "from" or "to";
            }

            return Task.CompletedTask;
        });

    private static async Task<Results<Ok<SpendingReport>, ValidationProblem>> GetSummaryAsync(
        [Description("First date included, YYYY-MM-DD. Required.")] string? from,
        [Description("Last date included, YYYY-MM-DD. Required.")] string? to,
        [Description("Identifier of an account. Without it, all of them count.")] string? account,
        ClaimsPrincipal principal,
        FinancesDbContext db,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (!Transactions.TryReadDate(from, out var firstDate))
        {
            errors["from"] = [Transactions.DateError];
        }

        if (!Transactions.TryReadDate(to, out var lastDate))
        {
            errors["to"] = [Transactions.DateError];
        }

        if (errors.Count == 0 && lastDate < firstDate)
        {
            errors["to"] = [PeriodError];
        }

        var accountId = await ReadAccountAsync(account, principal, db, errors, cancellationToken);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var months = await db.GetSpendingAsync(
            SessionAuthentication.UserId(principal), accountId, firstDate, lastDate, cancellationToken);
        return TypedResults.Ok(new SpendingReport(firstDate, lastDate, SpendingSummary.Of(months.SelectMany(month => month))));
    }

    private static async Task<Results<Ok<List<SpendingReport>>, ValidationProblem>> GetEvolutionAsync(
        [Description("First month included, YYYY-MM. Required.")] string? from,
        [Description("Last month included, YYYY-MM. Required.")] string? to,
        [Description("Identifier of an account. Without it, all of them count.")] string? account,
        ClaimsPrincipal principal,
        FinancesDbContext db,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (!TryReadMonth(from, out var firstMonth))
        {
            errors["from"] = [MonthError];
        }

        if (!TryReadMonth(to, out var lastMonth))
        {
            errors["to"] = [MonthError];
        }

        var count = ((lastMonth.Year - firstMonth.Year) * 12) + lastMonth.Month - firstMonth.Month + 1;
        if (errors.Count == 0 && count is < 1 or > MaxMonths)
        {
            errors["to"] = [count < 1 ? PeriodError : $"There can be at most {MaxMonths} months."];
        }

        var accountId = await ReadAccountAsync(account, principal, db, errors, cancellationToken);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var spending = await db.GetSpendingAsync(
            SessionAuthentication.UserId(principal), accountId, firstMonth, LastDayOf(lastMonth), cancellationToken);
        return TypedResults.Ok(Enumerable.Range(0, count)
            .Select(firstMonth.AddMonths)
            .Select(month => new SpendingReport(month, LastDayOf(month), SpendingSummary.Of(spending[month])))
            .ToList());
    }

    /// <summary>The same error for an account that belongs to others and one that does not exist.</summary>
    internal static async Task<Guid?> ReadAccountAsync(
        string? account,
        ClaimsPrincipal principal,
        FinancesDbContext db,
        Dictionary<string, string[]> errors,
        CancellationToken cancellationToken)
    {
        if (account is null)
        {
            return null;
        }

        if (!Guid.TryParse(account, out var id) || !await db.AccountsOf(principal).AnyAsync(owned => owned.Id == id, cancellationToken))
        {
            errors["account"] = ["It must be the identifier of one of your accounts."];
        }

        return id;
    }

    private static DateOnly LastDayOf(DateOnly month) => new(month.Year, month.Month, DateTime.DaysInMonth(month.Year, month.Month));

    private static bool TryReadMonth(string? text, out DateOnly month) =>
        DateOnly.TryParseExact(text, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out month);

    private const string MonthError = "The month must exist and be in the format YYYY-MM.";

    private const string PeriodError = "The period ends before it starts.";
}
