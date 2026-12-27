using System.Text.Json;
using System.Text.Json.Serialization;

namespace Finances.Api;

/// <summary>
/// Reads anything that is not a string as <c>null</c>, so that validation can tell which field is wrong.
/// Without this, the whole request is rejected before reaching it.
/// </summary>
internal sealed class LenientString : JsonConverter<string?>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            reader.TrySkip();
            return null;
        }

        try
        {
            return reader.GetString();
        }
        catch (InvalidOperationException)
        {
            // Incomplete Unicode, such as "\ud800".
            return null;
        }
    }

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options) => writer.WriteStringValue(value);
}
