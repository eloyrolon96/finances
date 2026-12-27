using System.Text;
using CsvHelper;
using Finances.Domain;

namespace Finances.Infrastructure;

/// <summary>
/// The result of reading a file. With <see cref="Reason"/>, the whole file could not be read;
/// with <see cref="TotalErrors"/> above zero, there are invalid rows.
/// </summary>
public sealed record ParsedStatement(IReadOnlyList<StatementRow> Rows, IReadOnlyList<RowError> Errors, int TotalErrors, string? Reason);

/// <summary>Reads a bank's CSV. Error reasons never include the content of the file.</summary>
public static class CsvStatementReader
{
    public const int MaxRows = 10_000;
    public const int MaxErrors = 100;
    public const int MaxColumns = 200;

    private static readonly Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly Encoding Windows1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    public static ParsedStatement Read(byte[] content, ReadingOptions options)
    {
        // A null byte means the file is not text, such as an Excel file, or is UTF-16.
        if (content.Contains((byte)0))
        {
            return Unreadable("The file is not a readable CSV. It must be text in UTF-8 or Windows-1252.");
        }

        try
        {
            using var csv = CsvReader.FromText(Decode(content), new CsvReaderOptions
            {
                Separator = ReadingOptions.Delimiters[options.Delimiter][0],
                // Headers are read as one more row, to be able to detect repeated ones.
                HasHeader = false,
                SkipLines = options.HeaderRow - 1,
                TrackLineNumbers = true,
                // An unclosed quote would make the rest of the file be read as a single text.
                MalformedData = CsvMalformedDataHandling.Throw,
            });
            return ReadRows(csv, options);
        }
        catch (CsvFormatException error)
        {
            return Unreadable($"The file is not a readable CSV: there are unclosed or misplaced quotes from line {error.LineNumber}.");
        }
    }

    private static ParsedStatement ReadRows(CsvReader csv, ReadingOptions options)
    {
        if (!csv.Read())
        {
            return Unreadable("There are no column names in the given row.");
        }

        if (csv.Current.FieldCount > MaxColumns)
        {
            return Unreadable($"The file has more than {MaxColumns} columns.");
        }

        var names = csv.Current.ToArray().Select(name => name.Trim()).ToList();
        foreach (var (field, column) in new[]
        {
            ("dateColumn", options.DateColumn), ("descriptionColumn", options.DescriptionColumn),
            ("amountColumn", options.AmountColumn), ("outflowColumn", options.OutflowColumn),
            ("inflowColumn", options.InflowColumn),
        })
        {
            var matches = column is null ? 1 : names.Count(name => name == column.Trim());
            if (matches != 1)
            {
                return Unreadable(matches == 0
                    ? $"The file does not have the column given in {field}."
                    : $"The column given in {field} is repeated in the file.");
            }
        }

        var (date, description) = (Position(options.DateColumn), Position(options.DescriptionColumn));
        var (amount, outflow, inflow) =
            (Position(options.AmountColumn), Position(options.OutflowColumn), Position(options.InflowColumn));
        var namedColumns = names.FindLastIndex(name => name.Length > 0) + 1;
        var rows = new List<StatementRow>();
        var errors = new List<RowError>();
        var (rowsRead, totalErrors) = (0, 0);
        while (csv.Read())
        {
            var values = csv.Current.ToArray();
            if (values.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            if (++rowsRead > MaxRows)
            {
                return Unreadable($"The file has more than {MaxRows} data rows.");
            }

            // An unquoted delimiter inside a value shifts the columns, and a false amount would be read.
            var (row, problems) = values.Length > names.Count || values.Skip(namedColumns).Any(value => !string.IsNullOrWhiteSpace(value))
                ? (null, [new((int)csv.LineNumber, "columns", "The row has more columns than the headers. There may be a value with an unquoted delimiter, or an extra delimiter at the end.")])
                : RowReader.Read(
                    (int)csv.LineNumber,
                    Value(values, date),
                    Value(values, description),
                    Value(values, amount),
                    Value(values, outflow),
                    Value(values, inflow),
                    options);
            if (row is not null)
            {
                rows.Add(row);
            }

            totalErrors += problems.Count;
            errors.AddRange(problems.Take(MaxErrors - errors.Count));
        }

        return rowsRead == 0 ? Unreadable("The file has no data rows.") : new(rows, errors, totalErrors, Reason: null);

        int Position(string? column) => column is null ? -1 : names.IndexOf(column.Trim());

        static string? Value(string[] values, int position) => position >= 0 && position < values.Length ? values[position] : null;
    }

    private static string Decode(byte[] content)
    {
        try
        {
            return StrictUtf8.GetString(content).TrimStart('\uFEFF');
        }
        catch (DecoderFallbackException)
        {
            return Windows1252.GetString(content);
        }
    }

    private static ParsedStatement Unreadable(string reason) => new([], [], 0, reason);
}
