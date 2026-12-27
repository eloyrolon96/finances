using System.Diagnostics.CodeAnalysis;

namespace Finances.Domain;

/// <summary>What a person's money goes on or comes from. Each person has their own.</summary>
public sealed class Category(Guid id, Guid userId, string name)
{
    public const int MaxNameLength = 50;
    public const int MaxPerUser = 100;

    /// <summary>The ones every person starts with. The migration that created the table has its own copy.</summary>
    public static readonly IReadOnlyList<string> InitialNames =
    [
        "Groceries", "Eating out", "Housing", "Utilities", "Transport", "Health", "Shopping",
        "Entertainment", "Subscriptions", "Travel", "Income", "Transfers", "Other",
    ];

    public Guid Id { get; } = id;

    public Guid UserId { get; } = userId;

    public string Name { get; } = name;

    /// <summary>Equal for names that only differ in uppercase and lowercase.</summary>
    public string NameKey { get; private set; } = KeyOf(name);

    public static string KeyOf(string name) => name.ToUpperInvariant();

    public static bool IsValidName([NotNullWhen(true)] string? name) => TextRules.IsValid(name, MaxNameLength);
}
