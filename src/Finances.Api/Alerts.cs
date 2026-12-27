using System.ComponentModel;
using System.Security.Claims;
using Finances.Domain;
using Finances.Infrastructure;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Finances.Api;

internal sealed record AlertTransaction(Guid Id, DateOnly Date, decimal Amount, string Currency, string Description);

internal sealed record AlertResponse(
    Guid Id,
    [property: Description("duplicate: a possible duplicate charge. increase: a subscription that went up.")] string Type,
    Guid AccountId,
    bool Dismissed,
    [property: Description("From oldest to newest: two in a duplicate and three in an increase. The last one is the strange one.")]
    IReadOnlyList<AlertTransaction> Transactions);

internal sealed record AlertPage(IReadOnlyList<AlertResponse> Alerts, int Page, int PageSize, bool HasMore);

internal static class Alerts
{
    private const string Active = "active";
    private const string Dismissed = "dismissed";

    public static void MapAlerts(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/alerts").ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("", ListAsync)
            .WithSummary("Lists your alerts")
            .WithDescription(
                "Possible duplicate charges and subscriptions that went up, from the most recent charge to the oldest. "
                + "They are updated on their own a few seconds after the transactions change.");

        group.MapGet("/{alertId:guid}", GetAsync)
            .WithSummary("Shows an alert")
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPut("/{alertId:guid}/dismissal", DismissAsync)
            .WithSummary("Dismisses an alert")
            .WithDescription("It does not come back for the same transactions.")
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/{alertId:guid}/dismissal", RestoreAsync)
            .WithSummary("Restores a dismissed alert")
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<Results<Ok<AlertPage>, ValidationProblem>> ListAsync(
        [Description("active or dismissed. Defaults to active.")] string? status,
        [Description("Identifier of an account. Without it, those of all of them.")] string? account,
        [Description("Page number, starting at 1.")] string? page,
        [Description("Alerts per page, from 1 to 100. Defaults to 50.")] string? pageSize,
        ClaimsPrincipal principal,
        FinancesDbContext db,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (status is not (null or Active or Dismissed))
        {
            errors["status"] = [$"The status must be {Active} or {Dismissed}."];
        }

        if (!Transactions.TryReadInteger(page, 1, Transactions.MaxPage, out var pageNumber))
        {
            errors["page"] = [$"The page must be a number between 1 and {Transactions.MaxPage}."];
        }

        if (!Transactions.TryReadInteger(pageSize, Transactions.DefaultPageSize, Transactions.MaxPageSize, out var size))
        {
            errors["pageSize"] = [$"The page size must be a number between 1 and {Transactions.MaxPageSize}."];
        }

        var accountId = await Reports.ReadAccountAsync(account, principal, db, errors, cancellationToken);
        if (errors.Count > 0)
        {
            return TypedResults.ValidationProblem(errors);
        }

        var dismissed = status == Dismissed;
        var alerts = await db.ReadAsync(
            db.AlertsOf(principal).Where(alert => alert.Dismissed == dismissed && (accountId == null || alert.AccountId == accountId)),
            skip: (pageNumber - 1) * size,
            // One extra to know if there is another page.
            take: size + 1,
            cancellationToken);
        return TypedResults.Ok(new AlertPage([.. alerts.Take(size)], pageNumber, size, HasMore: alerts.Count > size));
    }

    private static async Task<Results<Ok<AlertResponse>, ProblemHttpResult>> GetAsync(
        Guid alertId, ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken)
    {
        var alerts = await db.ReadAsync(db.AlertsOf(principal).Where(alert => alert.Id == alertId), 0, 1, cancellationToken);
        return alerts is [var owned] ? TypedResults.Ok(owned) : Accounts.NotFound();
    }

    private static Task<Results<Ok<AlertResponse>, ProblemHttpResult>> DismissAsync(
        Guid alertId, ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken) =>
        SetDismissedAsync(alertId, true, principal, db, cancellationToken);

    private static Task<Results<Ok<AlertResponse>, ProblemHttpResult>> RestoreAsync(
        Guid alertId, ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken) =>
        SetDismissedAsync(alertId, false, principal, db, cancellationToken);

    private static async Task<Results<Ok<AlertResponse>, ProblemHttpResult>> SetDismissedAsync(
        Guid alertId, bool dismissed, ClaimsPrincipal principal, FinancesDbContext db, CancellationToken cancellationToken)
    {
        await db.AlertsOf(principal)
            .Where(alert => alert.Id == alertId)
            .ExecuteUpdateAsync(changes => changes.SetProperty(alert => alert.Dismissed, dismissed), cancellationToken);
        return await GetAsync(alertId, principal, db, cancellationToken);
    }

    private static IQueryable<Alert> AlertsOf(this FinancesDbContext db, ClaimsPrincipal principal)
    {
        var ownAccounts = db.AccountsOf(principal);
        return db.Alerts.AsNoTracking().Where(alert => ownAccounts.Any(account => account.Id == alert.AccountId));
    }

    /// <summary>With the current data of their transactions. The id breaks ties on the same date.</summary>
    private static async Task<List<AlertResponse>> ReadAsync(
        this FinancesDbContext db, IQueryable<Alert> alerts, int skip, int take, CancellationToken cancellationToken)
    {
        var transactions = db.Transactions.AsNoTracking();
        var rows = await (
            from alert in alerts
            join charge in transactions on alert.ChargeId equals charge.Id
            join previous in transactions on alert.PreviousId equals previous.Id
            join match in transactions on alert.EarlierId equals match.Id into matches
            from earlier in matches.DefaultIfEmpty()
            orderby charge.Date descending, alert.Id descending
            select new { alert, charge, previous, earlier })
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        return [.. rows.Select(row => new AlertResponse(
            row.alert.Id,
            row.alert.Type,
            row.alert.AccountId,
            row.alert.Dismissed,
            [.. new[] { row.earlier, row.previous, row.charge }.OfType<Transaction>().Select(transaction => new AlertTransaction(
                transaction.Id, transaction.Date, transaction.Amount, transaction.Currency, transaction.Description))]))];
    }
}
