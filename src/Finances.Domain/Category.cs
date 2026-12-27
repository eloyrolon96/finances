using System.Diagnostics.CodeAnalysis;

namespace Finances.Domain;

/// <summary>What a person's money goes on or comes from. Each person has their own.</summary>
public sealed class Category(Guid id, Guid userId, string name, bool excludedFromReports = false)
{
    public const int MaxNameLength = 50;
    public const int MaxPerUser = 100;

    /// <summary>The ones every person starts with. The migration that created the table has its own copy.</summary>
    public static readonly IReadOnlyList<string> InitialNames =
    [
        "Groceries", "Eating out", "Housing", "Utilities", "Transport", "Health", "Shopping",
        "Entertainment", "Subscriptions", "Travel", "Income", Transfers, "Other",
    ];

    /// <summary>The initial one for moving money between own accounts, which is neither spending nor income.</summary>
    private const string Transfers = "Transfers";

    public Guid Id { get; } = id;

    public Guid UserId { get; } = userId;

    public string Name { get; } = name;

    /// <summary>Equal for names that only differ in uppercase and lowercase.</summary>
    public string NameKey { get; private set; } = KeyOf(name);

    /// <summary>Its transactions do not count in the reports.</summary>
    public bool ExcludedFromReports { get; } = excludedFromReports;

    public static IEnumerable<Category> InitialFor(Guid userId) =>
        InitialNames.Select(name => new Category(Guid.CreateVersion7(), userId, name, excludedFromReports: name == Transfers));

    public static string KeyOf(string name) => name.ToUpperInvariant();

    public static bool IsValidName([NotNullWhen(true)] string? name) => TextRules.IsValid(name, MaxNameLength);
}
