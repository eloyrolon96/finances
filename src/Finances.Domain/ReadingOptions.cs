namespace Finances.Domain;

/// <summary>How to read a bank's CSV. The amount comes in one column, or split into outflows and inflows.</summary>
public sealed record ReadingOptions(
    string DateColumn,
    string DescriptionColumn,
    string? AmountColumn,
    string? OutflowColumn,
    string? InflowColumn,
    string DateFormat,
    string Delimiter,
    string DecimalSeparator,
    int HeaderRow,
    bool InvertSign)
{
    public static readonly IReadOnlyDictionary<string, string> DateFormats = new Dictionary<string, string>
    {
        ["YYYY-MM-DD"] = "yyyy-MM-dd",
        ["DD/MM/YYYY"] = "dd/MM/yyyy",
        ["DD-MM-YYYY"] = "dd-MM-yyyy",
        ["DD.MM.YYYY"] = "dd.MM.yyyy",
        ["MM/DD/YYYY"] = "MM/dd/yyyy",
    };

    public static readonly IReadOnlyDictionary<string, string> Delimiters = new Dictionary<string, string>
    {
        ["comma"] = ",",
        ["semicolon"] = ";",
        ["tab"] = "\t",
    };

    public static readonly IReadOnlyDictionary<string, string> DecimalSeparators = new Dictionary<string, string>
    {
        ["comma"] = ",",
        ["dot"] = ".",
    };
}
