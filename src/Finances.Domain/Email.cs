using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Finances.Domain;

/// <summary>A valid, normalized email: trimmed and in lower case.</summary>
public sealed partial record Email
{
    public const int MaxLength = 254;

    private Email(string value) => Value = value;

    public string Value { get; }

    public static bool TryCreate(string? text, [NotNullWhen(true)] out Email? email)
    {
        var value = text?.Trim().ToLowerInvariant() ?? "";
        email = value.Length <= MaxLength && Format().IsMatch(value) ? new Email(value) : null;
        return email is not null;
    }

    // Keeps the email out of the logs when the object is interpolated.
    public override string ToString() => "(email)";

    [GeneratedRegex(@"\A[^@\s\p{C}]+@[^@\s\p{C}.]+(\.[^@\s\p{C}.]+)+\z")]
    private static partial Regex Format();
}
