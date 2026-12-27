using Finances.Domain;
using Microsoft.EntityFrameworkCore;

namespace Finances.Infrastructure;

/// <summary>
/// Access to categories and rules with locks held until the current database transaction ends. Categories are always locked before changing transactions:
/// deleting a category does it in that order too, and the opposite would cause deadlocks.
/// </summary>
public static class Categorization
{
    /// <summary>Makes simultaneous changes to the categories and rules of a person go one after the other.</summary>
    public static Task LockUserAsync(this FinancesDbContext db, Guid userId, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<Guid>($"""SELECT id AS "Value" FROM users WHERE id = {userId} FOR NO KEY UPDATE""")
            .ToListAsync(cancellationToken);

    /// <summary>Prevents a category from being deleted.</summary>
    /// <returns><c>false</c> if the person does not have it.</returns>
    public static async Task<bool> LockCategoryAsync(
        this FinancesDbContext db, Guid userId, Guid categoryId, CancellationToken cancellationToken) =>
        (await db.Database
            .SqlQuery<Guid>($"""SELECT id AS "Value" FROM categories WHERE id = {categoryId} AND user_id = {userId} FOR KEY SHARE""")
            .ToListAsync(cancellationToken)).Count > 0;

    /// <summary>
    /// Reads the rules of a person and prevents all their categories from being deleted, also the ones without rules:
    /// existing transactions that are about to change may have them.
    /// </summary>
    public static async Task<CategoryMatcher> LockRulesAsync(
        this FinancesDbContext db, Guid userId, CancellationToken cancellationToken)
    {
        var locked = await db.Database
            .SqlQuery<Guid>($"""SELECT id AS "Value" FROM categories WHERE user_id = {userId} FOR KEY SHARE""")
            .ToListAsync(cancellationToken);

        // A category created since then is not locked: its rules are left out.
        return new(await db.CategoryRules.AsNoTracking()
            .Where(rule => rule.UserId == userId && locked.Contains(rule.CategoryId))
            .ToListAsync(cancellationToken));
    }

    /// <summary>Gives a category to the transactions of a person that have none and match a rule.</summary>
    /// <returns>How many changed.</returns>
    public static async Task<int> ApplyRulesAsync(this FinancesDbContext db, Guid userId, CancellationToken cancellationToken)
    {
        await using var dbTransaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Waits for the imports and applications in progress: they change the same transactions in another order.
        await db.Database
            .SqlQuery<Guid>($"""SELECT id AS "Value" FROM accounts WHERE user_id = {userId} ORDER BY id FOR NO KEY UPDATE""")
            .ToListAsync(cancellationToken);
        var matcher = await db.LockRulesAsync(userId, cancellationToken);
        if (matcher.IsEmpty)
        {
            return 0;
        }

        var uncategorized = await db.Transactions
            .Where(transaction => transaction.CategoryId == null
                && db.Accounts.Any(account => account.Id == transaction.AccountId && account.UserId == userId))
            .Select(transaction => new { transaction.Id, transaction.Description })
            .ToListAsync(cancellationToken);
        var matches = uncategorized
            .Select(transaction => (transaction.Id, CategoryId: matcher.Find(transaction.Description)))
            .Where(match => match.CategoryId is not null)
            .ToList();
        var ids = matches.Select(match => match.Id).ToArray();
        var categoryIds = matches.Select(match => match.CategoryId!.Value).ToArray();

        // The person may have assigned one by hand since they were read: that one is kept.
        var changed = await db.Database.ExecuteSqlAsync(
            $"""
            UPDATE transactions SET category_id = matches.category_id
            FROM unnest({ids}, {categoryIds}) AS matches (id, category_id)
            WHERE transactions.id = matches.id AND transactions.category_id IS NULL
            """,
            cancellationToken);
        await dbTransaction.CommitAsync(cancellationToken);
        return changed;
    }
}
