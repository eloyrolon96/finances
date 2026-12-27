using Finances.Domain;
using Microsoft.EntityFrameworkCore;

namespace Finances.Infrastructure;

/// <summary>What was spent and what came in, added up by the database.</summary>
public static class SpendingReports
{
    /// <summary>A single query, so that all the months come from the same moment.</summary>
    /// <param name="accountId"><c>null</c> for all the accounts of the person.</param>
    /// <returns>The groups of each month with transactions, identified by its first day.</returns>
    public static async Task<ILookup<DateOnly, SpendingGroup>> GetSpendingAsync(
        this FinancesDbContext db, Guid userId, Guid? accountId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var accounts = db.Accounts.Where(account => account.UserId == userId && (accountId == null || account.Id == accountId));
        var groups = await db.Transactions
            .Where(transaction => transaction.Date >= from && transaction.Date <= to
                && accounts.Any(account => account.Id == transaction.AccountId))
            .LeftJoin(
                db.Categories,
                transaction => transaction.CategoryId,
                category => category.Id,
                (transaction, category) => new
                {
                    transaction.Date.Year,
                    transaction.Date.Month,
                    transaction.Currency,
                    transaction.CategoryId,
                    CategoryName = category == null ? null : category.Name,
                    Excluded = category != null && category.ExcludedFromReports,
                    // Without a category, what goes out and what comes in are not netted.
                    IncomeWithoutCategory = transaction.CategoryId == null && transaction.Amount > 0,
                    transaction.Amount,
                })
            .GroupBy(row => new { row.Year, row.Month, row.Currency, row.CategoryId, row.CategoryName, row.Excluded, row.IncomeWithoutCategory })
            .Select(group => new { group.Key, Amount = group.Sum(row => row.Amount), Transactions = group.Count() })
            .ToListAsync(cancellationToken);

        return groups.ToLookup(
            group => new DateOnly(group.Key.Year, group.Key.Month, 1),
            group => new SpendingGroup(
                group.Key.Currency, group.Key.CategoryId, group.Key.CategoryName, group.Key.Excluded, group.Amount, group.Transactions));
    }
}
