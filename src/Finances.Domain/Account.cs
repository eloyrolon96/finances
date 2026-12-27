using System.Diagnostics.CodeAnalysis;

namespace Finances.Domain;

/// <summary>A person's bank account, card or cash. The type and the currency never change.</summary>
public sealed class Account(Guid id, Guid userId, string name, string type, string currency, DateTimeOffset createdAt)
{
    public const int MaxNameLength = 100;

    public static readonly IReadOnlyList<string> Types = ["bank", "card", "cash"];

    // They all use two decimals: Transaction relies on it.
    public static readonly IReadOnlyList<string> Currencies = ["EUR", "USD", "DKK"];

    public Guid Id { get; } = id;

    public Guid UserId { get; } = userId;

    public string Name { get; } = name;

    public string Type { get; } = type;

    public string Currency { get; } = currency;

    public DateTimeOffset CreatedAt { get; } = createdAt;

    public static bool IsValidName([NotNullWhen(true)] string? name) => TextRules.IsValid(name, MaxNameLength);

    public static bool IsValidType([NotNullWhen(true)] string? type) => type is not null && Types.Contains(type);

    public static bool IsValidCurrency([NotNullWhen(true)] string? currency) => currency is not null && Currencies.Contains(currency);
}
