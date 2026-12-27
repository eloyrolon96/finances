namespace Finances.Domain;

/// <summary>Decides which category the rules of a person give to a description.</summary>
public sealed class CategoryMatcher(IEnumerable<CategoryRule> rules)
{
    // The longest text wins. The key breaks ties, so the result is always the same.
    private readonly CategoryRule[] ordered =
        [.. rules.OrderByDescending(rule => rule.Text.Length).ThenBy(rule => rule.TextKey, StringComparer.Ordinal)];

    public bool IsEmpty => ordered.Length == 0;

    /// <returns><c>null</c> if no rule matches.</returns>
    public Guid? Find(string description) =>
        Array.Find(ordered, rule => description.Contains(rule.Text, StringComparison.OrdinalIgnoreCase))?.CategoryId;
}
