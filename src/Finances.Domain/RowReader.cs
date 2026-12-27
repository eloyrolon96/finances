using System.Globalization;
using System.Text.RegularExpressions;

namespace Finances.Domain;

/// <summary>A problem in a row. The reason does not include the content of the file.</summary>
public sealed record RowError(int Row, string Field, string Reason);

/// <summary>Turns the texts of a row into a transaction, following the options given by the person.</summary>
public static partial class RowReader
{
    private const string InvalidAmount =
        "The amount is not valid. It must be non-zero, with up to 12 integer digits and 2 decimals.";

    public static (StatementRow? Row, IReadOnlyList<RowError> Errors) Read(
        int number, string? date, string? description, string? amountText, string? outflow, string? inflow, ReadingOptions options)
    {
        var errors = new List<RowError>();
        if (!DateOnly.TryParseExact(
            date?.Trim(),
            ReadingOptions.DateFormats[options.DateFormat],
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsedDate))
        {
            errors.Add(new(number, "date", $"The date is missing, does not exist or is not in the format {options.DateFormat}."));
        }

        var text = Transaction.NormalizeDescription(description ?? "");
        if (!Transaction.IsValidDescription(text))
        {
            errors.Add(new(number, "description", "The description is missing or has invalid characters."));
        }

        var decimalSeparator = ReadingOptions.DecimalSeparators[options.DecimalSeparator][0];
        var (amount, reason) = options.AmountColumn is null
            ? ReadTwoColumns(outflow, inflow, decimalSeparator)
            : ReadOneColumn(amountText, decimalSeparator, options.InvertSign);
        if (reason is not null)
        {
            errors.Add(new(number, "amount", reason));
        }

        return errors.Count > 0 ? (null, errors) : (new StatementRow(parsedDate, amount, text), errors);
    }

    private static (decimal Amount, string? Reason) ReadOneColumn(string? text, char decimalSeparator, bool invert)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return (0, "The amount is missing.");
        }

        return Transaction.TryReadAmount(ToCommonFormat(text, decimalSeparator), out var amount)
            ? (invert ? -amount : amount, null)
            : (0, InvalidAmount);
    }

    private static (decimal Amount, string? Reason) ReadTwoColumns(string? outflow, string? inflow, char decimalSeparator)
    {
        var outflowText = ToCommonFormat(outflow ?? "", decimalSeparator);
        var inflowText = ToCommonFormat(inflow ?? "", decimalSeparator);
        var hasOutflow = !EmptyOrZero().IsMatch(outflowText);
        var hasInflow = !EmptyOrZero().IsMatch(inflowText);
        if (hasOutflow == hasInflow)
        {
            return (0, hasOutflow ? "The row has both an outflow and an inflow." : "The amount is missing.");
        }

        return Transaction.TryReadAmount(hasOutflow ? outflowText : inflowText, out var amount)
            ? (hasOutflow ? -Math.Abs(amount) : Math.Abs(amount), null)
            : (0, InvalidAmount);
    }

    /// <summary>Removes thousands separators and the plus sign, and uses a decimal dot. Anything else becomes a text that is rejected later.</summary>
    private static string ToCommonFormat(string text, char decimalSeparator)
    {
        var clean = text.Trim().Replace('\u2212', '-');
        var thousands = decimalSeparator == ',' ? '.' : ',';
        var shape = decimalSeparator == ',' ? WithDecimalComma() : WithDecimalDot();
        return shape.IsMatch(clean)
            ? clean.TrimStart('+').Replace(thousands.ToString(), "").Replace(decimalSeparator, '.')
            : clean.Length == 0 ? "" : "invalid";
    }

    [GeneratedRegex(@"\A[+-]?([0-9]{1,3}(\.[0-9]{3})+|[0-9]+)(,[0-9]+)?\z")]
    private static partial Regex WithDecimalComma();

    [GeneratedRegex(@"\A[+-]?([0-9]{1,3}(,[0-9]{3})+|[0-9]+)(\.[0-9]+)?\z")]
    private static partial Regex WithDecimalDot();

    [GeneratedRegex(@"\A(-?0+(\.0+)?)?\z")]
    private static partial Regex EmptyOrZero();
}
