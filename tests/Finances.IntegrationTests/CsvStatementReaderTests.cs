using System.Text;
using Finances.Domain;
using Finances.Infrastructure;

namespace Finances.IntegrationTests;

public class CsvStatementReaderTests
{
    private static readonly ReadingOptions Common =
        new("Date", "Text", "Amount", null, null, "YYYY-MM-DD", "comma", "dot", 1, false);

    [Theory]
    [InlineData("comma", "Date,Text,Amount\n2027-01-02,\"Café, \"\"La Ñ\"\"\",-2.50\n")]
    [InlineData("semicolon", "Balance;Amount;Date;Text\r\n1;-2.50;2027-01-02;Café, \"La Ñ\"\r\n", true)]
    [InlineData("semicolon", "Balance;Amount;Date;Text\r\n1;-2.50;2027-01-02;\"Café, \"\"La Ñ\"\"\"")]
    [InlineData("tab", "Date\t Text \tAmount\n2027-01-02\t\"Café, \"\"La Ñ\"\"\"\t-2.50\n\n")]
    public void Reads_every_delimiter_and_quoted_text(string delimiter, string csv, bool strayQuotes = false)
    {
        var parsed = CsvStatementReader.Read(Encoding.UTF8.GetBytes(csv), Common with { Delimiter = delimiter });

        if (strayQuotes)
        {
            // Quotes inside unquoted text: it is not standard CSV and is rejected instead of guessing.
            Assert.Contains("quotes", parsed.Reason);
            return;
        }

        Assert.Null(parsed.Reason);
        Assert.Equal([new StatementRow(new DateOnly(2027, 1, 2), -2.5m, "Café, \"La Ñ\"")], parsed.Rows);
    }

    public static TheoryData<byte[]> Encodings => new()
    {
        Encoding.UTF8.GetBytes(WithAccents),
        Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(WithAccents)).ToArray(),
        CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetBytes(WithAccents),
    };

    private const string WithAccents = "Date,Text,Amount\n2027-01-02,ñáü æøå ÆØÅ €,1\n";

    [Theory]
    [MemberData(nameof(Encodings))]
    public void Keeps_accents_in_every_encoding(byte[] content) =>
        Assert.Equal("ñáü æøå ÆØÅ €", Assert.Single(CsvStatementReader.Read(content, Common).Rows).Description);

    [Fact]
    public void Errors_give_the_line_in_the_file()
    {
        const string csv = "Example Bank\n\nDate,Text,Amount\n2027-01-01,\"two\nlines\",1\n\n,,\n2027-02-30,x,1\n2027-01-01\n";

        var parsed = CsvStatementReader.Read(Encoding.UTF8.GetBytes(csv), Common with { HeaderRow = 3 });

        Assert.Null(parsed.Reason);
        Assert.Equal("two lines", Assert.Single(parsed.Rows).Description);
        Assert.Equal([(8, "date"), (9, "description"), (9, "amount")], parsed.Errors.Select(error => (error.Row, error.Field)));
        Assert.Equal(3, parsed.TotalErrors);
    }

    [Theory]
    [InlineData("", "column names")]
    [InlineData("\n", "column names")]
    [InlineData("Date,Text,Amount\n\n", "data rows")]
    [InlineData("Date,Amount\n2027-01-01,1\n", "descriptionColumn")]
    [InlineData("Date,Text,Amount,Text\n2027-01-01,x,1,y\n", "repeated")]
    [InlineData("Date,Text,Amount\n2027-01-01,\"x,1\n2027-01-02,y,2\n", "quotes")]
    [InlineData("Date,Text,Amount\n2027-01-01,\"x\"z,1\n", "quotes")]
    [InlineData("PK\u0003\u0004\0\0", "not a readable CSV")]
    public void An_unreadable_file_explains_the_reason(string csv, string reason)
    {
        var parsed = CsvStatementReader.Read(Encoding.UTF8.GetBytes(csv), Common);

        Assert.Contains(reason, parsed.Reason);
        Assert.Empty(parsed.Rows);
    }

    // An unquoted delimiter inside a value shifts the columns: the amount read would be false.
    [Theory]
    [InlineData("comma", "Date,Text,Amount\n2027-01-02,Café,-2,50\n")]
    [InlineData("comma", "Date,Text,Amount,Balance\n2027-01-02,Café,-2,50,\n")]
    [InlineData("semicolon", "Date;Text;Amount;Balance\n2027-01-02;Ref;123;-5;100\n")]
    [InlineData("comma", "Date,Text,Amount,\n2027-01-02,Café,-2,50\n")]
    [InlineData("comma", "Date,Text,Amount, ,\n2027-01-02,Café,-2,50,\n")]
    public void A_row_with_extra_columns_is_invalid(string delimiter, string csv)
    {
        var parsed = CsvStatementReader.Read(Encoding.UTF8.GetBytes(csv), Common with { Delimiter = delimiter });

        Assert.Empty(parsed.Rows);
        Assert.Equal((2, "columns"), Assert.Single(parsed.Errors.Select(error => (error.Row, error.Field))));
    }

    [Fact]
    public void A_trailing_column_without_name_or_data_is_accepted() => Assert.Single(
        CsvStatementReader.Read("Date,Text,,Amount,\n2027-01-02,x,data,-2.50,\n"u8.ToArray(), Common).Rows);

    [Fact]
    public void A_header_with_too_many_columns_is_rejected_right_away()
    {
        var csv = "x" + new string(',', 2_400_000) + "Date,Text,Amount\n" + string.Concat(Enumerable.Repeat("a\n", 10_000));
        var clock = System.Diagnostics.Stopwatch.StartNew();

        var parsed = CsvStatementReader.Read(Encoding.UTF8.GetBytes(csv), Common);

        Assert.Contains("columns", parsed.Reason);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"Took {clock.Elapsed}");
    }

    [Fact]
    public void A_header_row_past_the_end_is_reported() =>
        Assert.Contains("column names", CsvStatementReader.Read("a\nb"u8.ToArray(), Common with { HeaderRow = 9 }).Reason);

    [Fact]
    public void Reports_the_first_100_errors_and_the_total()
    {
        var parsed = CsvStatementReader.Read(File(150, "0"), Common);

        Assert.Equal(100, parsed.Errors.Count);
        Assert.Equal(150, parsed.TotalErrors);
    }

    [Fact]
    public void Accepts_up_to_10000_rows()
    {
        Assert.Equal(10_000, CsvStatementReader.Read(File(10_000, "1"), Common).Rows.Count);
        Assert.Contains("10000", CsvStatementReader.Read(File(10_001, "1"), Common).Reason);
    }

    private static byte[] File(int rows, string amount) => Encoding.UTF8.GetBytes(
        "Date,Text,Amount\n" + string.Concat(Enumerable.Range(0, rows).Select(number => $"2027-01-01,Purchase {number},{amount}\n")));
}
