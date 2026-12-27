using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Finances.Domain;

internal static class TextRules
{
    /// <summary>
    /// Requires visible content and rejects line breaks and control characters: PostgreSQL does not accept null.
    /// Format characters are accepted next to others, because some emojis and alphabets use them.
    /// </summary>
    public static bool IsValid([NotNullWhen(true)] string? text, int maxLength) =>
        text is not null
        && text.Length <= maxLength
        && text.Any(IsVisible)
        && !text.Any(IsControlOrLineBreak);

    private static bool IsVisible(char character) =>
        !char.IsWhiteSpace(character) && char.GetUnicodeCategory(character) != UnicodeCategory.Format;

    private static bool IsControlOrLineBreak(char character) => char.GetUnicodeCategory(character)
        is UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;
}
