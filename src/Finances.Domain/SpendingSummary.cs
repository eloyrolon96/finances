namespace Finances.Domain;

/// <summary>
/// Transactions already added up. The ones without a category come in different groups depending on whether the money
/// goes out or comes in.
/// </summary>
public sealed record SpendingGroup(
    string Currency, Guid? CategoryId, string? CategoryName, bool Excluded, decimal Amount, int Transactions);

/// <summary>What was spent on a category, or what came in from it. Without a category, the identifier and the name are <c>null</c>.</summary>
public sealed record CategoryAmount(Guid? CategoryId, string? Name, decimal Amount, int Transactions);

/// <summary>What was spent and what came in, in one currency. Spending is a positive number.</summary>
public sealed record SpendingSummary(
    string Currency,
    decimal Spending,
    decimal Income,
    decimal Difference,
    int ExcludedTransactions,
    IReadOnlyList<CategoryAmount> SpendingByCategory,
    IReadOnlyList<CategoryAmount> IncomeByCategory)
{
    /// <returns>One summary for each currency.</returns>
    public static IReadOnlyList<SpendingSummary> Of(IEnumerable<SpendingGroup> groups) =>
        [.. groups.GroupBy(group => group.Currency).OrderBy(currency => currency.Key, StringComparer.Ordinal).Select(OfCurrency)];

    private static SpendingSummary OfCurrency(IGrouping<string, SpendingGroup> groups)
    {
        // A refund reduces what was spent on its category. Without a category they can be unrelated, so they are not netted.
        var categories = groups
            .Where(group => !group.Excluded)
            .GroupBy(group => (group.CategoryId, IncomeWithoutCategory: group.CategoryId is null && group.Amount > 0))
            .Select(category => new CategoryAmount(
                category.Key.CategoryId,
                category.First().CategoryName,
                category.Sum(group => group.Amount),
                category.Sum(group => group.Transactions)))
            .ToList();
        var spending = Sort(categories.Where(category => category.Amount <= 0).Select(category => category with { Amount = decimal.Abs(category.Amount) }));
        var income = Sort(categories.Where(category => category.Amount > 0));
        var (spent, received) = (spending.Sum(category => category.Amount), income.Sum(category => category.Amount));

        return new(
            groups.Key,
            spent,
            received,
            received - spent,
            groups.Where(group => group.Excluded).Sum(group => group.Transactions),
            spending,
            income);
    }

    private static List<CategoryAmount> Sort(IEnumerable<CategoryAmount> categories) =>
        [.. categories
            .OrderByDescending(category => category.Amount)
            .ThenBy(category => category.Name is null)
            .ThenBy(category => category.Name, StringComparer.OrdinalIgnoreCase)];
}
