using Finances.Domain;

namespace Finances.UnitTests;

public class SpendingSummaryTests
{
    private static readonly Guid Shopping = Guid.CreateVersion7();
    private static readonly Guid Health = Guid.CreateVersion7();
    private static readonly Guid Salary = Guid.CreateVersion7();

    [Fact]
    public void Totals_are_the_sum_of_the_net_amount_of_each_category()
    {
        // Shopping arrives in two groups, such as two months.
        var summary = Assert.Single(SpendingSummary.Of(
        [
            Group(Shopping, "Shopping", -100.10m, 3), Group(Shopping, "Shopping", 20, 1),
            Group(Health, "Health", -5.05m, 1), Group(Salary, "Salary", 1000, 1),
        ]));

        Assert.Equal(("EUR", 85.15m, 1000m, 914.85m), (summary.Currency, summary.Spending, summary.Income, summary.Difference));
        Assert.Equal([new(Shopping, "Shopping", 80.10m, 4), new(Health, "Health", 5.05m, 1)], summary.SpendingByCategory);
        Assert.Equal([new(Salary, "Salary", 1000, 1)], summary.IncomeByCategory);
    }

    [Fact]
    public void A_category_with_more_refunds_is_income_and_one_that_cancels_out_is_zero()
    {
        var summary = Assert.Single(SpendingSummary.Of(
        [
            Group(Shopping, "Shopping", -10, 1), Group(Shopping, "Shopping", 15, 1),
            Group(Health, "Health", -7, 1), Group(Health, "Health", 7, 1),
        ]));

        Assert.Equal((0m, 5m), (summary.Spending, summary.Income));
        Assert.Equal([new(Health, "Health", 0, 2)], summary.SpendingByCategory);
        Assert.Equal([new(Shopping, "Shopping", 5, 2)], summary.IncomeByCategory);
    }

    [Fact]
    public void Transactions_without_a_category_are_not_netted()
    {
        var summary = Assert.Single(SpendingSummary.Of(
            [Group(null, null, -30, 2), Group(null, null, 1000, 1), Group(null, null, -1, 1)]));

        Assert.Equal((31m, 1000m, 969m), (summary.Spending, summary.Income, summary.Difference));
        Assert.Equal([new(null, null, 31, 3)], summary.SpendingByCategory);
        Assert.Equal([new(null, null, 1000, 1)], summary.IncomeByCategory);
    }

    [Fact]
    public void Currencies_are_separate_and_excluded_categories_only_count_as_left_out()
    {
        var summaries = SpendingSummary.Of(
        [
            Group(Shopping, "Shopping", -1, 1, "USD"), Group(Shopping, "Shopping", -2, 1),
            Group(Health, "Transfers", -500, 2, excluded: true), Group(Health, "Transfers", 300, 1, "DKK", excluded: true),
        ]);

        Assert.Equal(["DKK", "EUR", "USD"], summaries.Select(summary => summary.Currency));
        Assert.Equal([0m, 2m, 1m], summaries.Select(summary => summary.Spending));
        Assert.Equal([0m, 0m, 0m], summaries.Select(summary => summary.Income));
        Assert.Equal([1, 2, 0], summaries.Select(summary => summary.ExcludedTransactions));
        Assert.Empty(summaries[0].SpendingByCategory);
        Assert.Single(summaries[1].SpendingByCategory);
    }

    [Fact]
    public void The_highest_amounts_go_first_and_ties_are_resolved_by_name()
    {
        SpendingGroup[] groups =
        [
            Group(null, null, -5, 1), Group(Guid.CreateVersion7(), "b", -5, 1), Group(Guid.CreateVersion7(), "A", -5, 1),
            Group(Guid.CreateVersion7(), "z", -9, 1), Group(Guid.CreateVersion7(), "d", 1, 1), Group(Guid.CreateVersion7(), "e", 2, 1),
        ];

        foreach (var order in new[] { groups, [.. groups.Reverse()] })
        {
            var summary = Assert.Single(SpendingSummary.Of(order));
            Assert.Equal(new[] { "z", "A", "b", null }.AsEnumerable(), summary.SpendingByCategory.Select(category => category.Name));
            Assert.Equal(["e", "d"], summary.IncomeByCategory.Select(category => category.Name));
        }
    }

    [Fact]
    public void Nothing_gives_no_currencies_and_the_largest_amounts_are_exact()
    {
        Assert.Empty(SpendingSummary.Of([]));

        var summary = Assert.Single(SpendingSummary.Of(
            Enumerable.Repeat(Group(Shopping, "Shopping", -999_999_999_999.99m * 50_000, 50_000), 100)));
        Assert.Equal(4_999_999_999_999_950_000.00m, summary.Spending);
    }

    private static SpendingGroup Group(
        Guid? category, string? name, decimal amount, int transactions, string currency = "EUR", bool excluded = false) =>
        new(currency, category, name, excluded, amount, transactions);
}
