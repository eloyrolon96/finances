using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Finances.Domain;

/// <summary>Money going into (positive) or out of (negative) an account, in the currency of that account.</summary>
public sealed partial class Transaction(
    Guid id,
    Guid accountId,
    DateOnly date,
    decimal amount,
    string currency,
    string description,
    byte[]? sourceFingerprint = null,
    Guid? categoryId = null)
{
    public const int MaxDescriptionLength = 200;

    public Guid Id { get; } = id;

    public Guid AccountId { get; } = accountId;

    public DateOnly Date { get; } = date;

    public decimal Amount { get; } = amount;

    public string Currency { get; } = currency;

    public string Description { get; } = description;

    /// <summary>
    /// The fingerprint of the row it was imported from, or that recognized it if it was entered by hand; <c>null</c> if no
    /// statement brought it. Corrections do not change it, so the transaction is recognized if the same statement is imported again.
    /// </summary>
    public byte[]? SourceFingerprint { get; } = sourceFingerprint;

    /// <summary><c>null</c> if it has no category.</summary>
    public Guid? CategoryId { get; } = categoryId;

    public Money Money => new(Amount, Currency);

    public static bool IsValidDescription([NotNullWhen(true)] string? description) =>
        TextRules.IsValid(description, MaxDescriptionLength);

    /// <summary>Collapses consecutive spaces and line breaks into one space, and cuts to the maximum length.</summary>
    public static string NormalizeDescription(string text)
    {
        var clean = Whitespace().Replace(text, " ").Trim();
        if (clean.Length <= MaxDescriptionLength)
        {
            return clean;
        }

        // An emoji takes two positions: do not split it.
        var length = char.IsHighSurrogate(clean[MaxDescriptionLength - 1]) ? MaxDescriptionLength - 1 : MaxDescriptionLength;
        return clean[..length].TrimEnd();
    }

    /// <summary>
    /// Reads a non-zero amount with up to 12 integer digits and 2 decimals.
    /// The text is checked because <c>decimal</c> silently rounds what it cannot represent.
    /// </summary>
    public static bool TryReadAmount(string text, out decimal amount)
    {
        amount = 0;
        return AmountFormat().IsMatch(text)
            && decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount)
            && amount != 0;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"\A-?[0-9]{1,12}(\.[0-9]{1,2})?\z")]
    private static partial Regex AmountFormat();
}
