using System.Diagnostics.CodeAnalysis;

namespace Finances.Domain;

/// <summary>"If the description contains this text, use this category".</summary>
public sealed class CategoryRule(Guid id, Guid userId, Guid categoryId, string text)
{
    public const int MaxTextLength = Transaction.MaxDescriptionLength;
    public const int MaxPerUser = 500;

    public Guid Id { get; } = id;

    public Guid UserId { get; } = userId;

    public Guid CategoryId { get; } = categoryId;

    public string Text { get; } = text;

    /// <summary>Equal for texts that only differ in uppercase and lowercase.</summary>
    public string TextKey { get; private set; } = KeyOf(text);

    public static string KeyOf(string text) => text.ToUpperInvariant();

    public static bool IsValidText([NotNullWhen(true)] string? text) => TextRules.IsValid(text, MaxTextLength);
}
