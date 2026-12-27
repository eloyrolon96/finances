using System.Globalization;
using Finances.Domain;

namespace Finances.UnitTests;

public class StatementReadingTests
{
    private static readonly ReadingOptions OneColumn =
        new("Date", "Text", "Amount", null, null, "YYYY-MM-DD", "comma", "dot", 1, false);

    private static readonly ReadingOptions TwoColumns = OneColumn with
    {
        AmountColumn = null,
        OutflowColumn = "Debit",
        InflowColumn = "Credit",
    };

    [Theory]
    [InlineData("YYYY-MM-DD", "2027-02-03")]
    [InlineData("DD/MM/YYYY", "03/02/2027")]
    [InlineData("DD-MM-YYYY", "03-02-2027")]
    [InlineData("DD.MM.YYYY", "03.02.2027")]
    [InlineData("MM/DD/YYYY", "02/03/2027")]
    public void Every_date_format_is_read(string format, string text)
    {
        var (row, errors) = RowReader.Read(2, text, "x", "1", null, null, OneColumn with { DateFormat = format });

        Assert.Empty(errors);
        Assert.Equal(new DateOnly(2027, 2, 3), row!.Date);
    }

    [Theory]
    [InlineData("comma", "1.234,56", "1234.56")]
    [InlineData("comma", "-1.234.567,8", "-1234567.8")]
    [InlineData("comma", "1234,56", "1234.56")]
    [InlineData("dot", "1,234.56", "1234.56")]
    [InlineData("dot", "+12", "12")]
    [InlineData("dot", " \u221212.50 ", "-12.50")]
    [InlineData("comma", "1.234", "1234")]
    public void Amounts_are_read_with_thousands_and_sign(string separator, string text, string expected)
    {
        var (row, _) = RowReader.Read(2, "2027-01-01", "x", text, null, null, OneColumn with { DecimalSeparator = separator });

        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), row!.Amount);
    }

    [Fact]
    public void Inverting_the_sign_changes_the_amount() => Assert.Equal(
        -12.5m, RowReader.Read(2, "2027-01-01", "x", "12.5", null, null, OneColumn with { InvertSign = true }).Row!.Amount);

    [Theory]
    [InlineData("12.5", "", "-12.5")]
    [InlineData("-12.5", "0.00", "-12.5")]
    [InlineData("", "12.5", "12.5")]
    [InlineData("0", "-12.5", "12.5")]
    public void With_two_columns_the_column_decides_the_sign(string outflow, string inflow, string expected)
    {
        var (row, _) = RowReader.Read(2, "2027-01-01", "x", null, outflow, inflow, TwoColumns);

        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), row!.Amount);
    }

    [Theory]
    [InlineData("1", "2")]
    [InlineData("", "")]
    [InlineData("0", "0.00")]
    [InlineData("x", "1")]
    [InlineData("1", "x")]
    public void With_two_columns_exactly_one_amount_is_required(string outflow, string inflow)
    {
        var (row, errors) = RowReader.Read(7, "2027-01-01", "x", null, outflow, inflow, TwoColumns);

        Assert.Null(row);
        var error = Assert.Single(errors);
        Assert.Equal((7, "amount"), (error.Row, error.Field));
    }

    [Theory]
    [InlineData("2027-02-30", "x", "1", "date")]
    [InlineData("03/02/2027", "x", "1", "date")]
    [InlineData("", "x", "1", "date")]
    [InlineData("2027-01-01", " ", "1", "description")]
    [InlineData("2027-01-01", "a\u0001b", "1", "description")]
    [InlineData("2027-01-01", "x", "", "amount")]
    [InlineData("2027-01-01", "x", "0", "amount")]
    [InlineData("2027-01-01", "x", "1.001", "amount")]
    [InlineData("2027-01-01", "x", "12,34", "amount")]
    [InlineData("2027-01-01", "x", "1,2345.00", "amount")]
    [InlineData("2027-01-01", "x", "1 EUR", "amount")]
    [InlineData("2027-01-01", "x", "1000000000000", "amount")]
    [InlineData("", "", "", "date", "description", "amount")]
    public void An_invalid_row_reports_every_field(string date, string description, string amount, params string[] fields)
    {
        var (row, errors) = RowReader.Read(2, date, description, amount, null, null, OneColumn);

        Assert.Null(row);
        Assert.Equal(fields.Order(), errors.Select(error => error.Field).Order());
    }

    [Theory]
    [InlineData("  Paid \r\n  by\tcard ", "Paid by card")]
    [InlineData("Café", "Café")]
    public void Whitespace_in_the_description_is_collapsed(string text, string expected) =>
        Assert.Equal(expected, Transaction.NormalizeDescription(text));

    [Fact]
    public void A_long_description_is_cut_without_splitting_an_emoji()
    {
        Assert.Equal(new string('x', 200), Transaction.NormalizeDescription(new string('x', 250)));
        Assert.Equal(new string('x', 199), Transaction.NormalizeDescription(new string('x', 199) + "💻 and more"));
    }

    [Fact]
    public void Only_the_difference_between_equal_rows_is_added()
    {
        var coffee = new StatementRow(new DateOnly(2027, 1, 1), -2.5m, "Café");
        var other = coffee with { Description = "Other" };

        ExistingTransaction[] two = [Imported(coffee, coffee), Imported(coffee, coffee)];

        Assert.Equal([coffee, other], StatementMatcher.Match([coffee, coffee, coffee, other], two).Missing);
        Assert.Empty(StatementMatcher.Match([coffee], two).Missing);
    }

    [Fact]
    public void A_corrected_transaction_counts_only_once()
    {
        var original = new StatementRow(new DateOnly(2027, 1, 1), -5m, "PENDING PMT");
        var current = original with { Description = "Café" };
        ExistingTransaction[] corrected = [Imported(original, current)];

        Assert.Empty(StatementMatcher.Match([original], corrected).Missing);
        Assert.Empty(StatementMatcher.Match([current], corrected).Missing);
        Assert.Equal([current], StatementMatcher.Match([current, original], corrected).Missing);
    }

    // Among those from equal rows, the one that no other row needs is used first.
    [Theory]
    [InlineData("X", "Y")]
    [InlineData("Y", "X")]
    [InlineData("Y", "Z")]
    [InlineData("Z", "Y")]
    public void Among_equal_rows_the_corrected_one_stays_available_for_its_current_data(string first, string second)
    {
        var x = new StatementRow(new DateOnly(2027, 1, 1), -5m, "X");
        ExistingTransaction[] existing =
            [Imported(x, x with { Description = first }), Imported(x, x with { Description = second })];

        Assert.Empty(StatementMatcher.Match([x, x with { Description = "Y" }], existing).Missing);
    }

    [Fact]
    public void A_matching_manual_transaction_is_recognized()
    {
        var row = new StatementRow(new DateOnly(2027, 1, 1), -5m, "Café");
        var manual = new ExistingTransaction(Guid.NewGuid(), null, row.Fingerprint);

        var matcher = StatementMatcher.Match([row], [manual]);

        Assert.Empty(matcher.Missing);
        Assert.Equal([manual.Id], matcher.Recognized.Select(recognized => recognized.Id));
    }

    private static ExistingTransaction Imported(StatementRow original, StatementRow current) =>
        new(Guid.NewGuid(), original.Fingerprint, current.Fingerprint);

    [Fact]
    public void The_fingerprint_ignores_trailing_zeros_and_tells_every_value_apart()
    {
        var row = new StatementRow(new DateOnly(2027, 1, 1), -2.5m, "Café");

        Assert.Equal(row.Fingerprint, (row with { Amount = -2.50m }).Fingerprint);
        Assert.Equal(4, new[]
        {
            row, row with { Amount = 2.5m }, row with { Description = "café" }, row with { Date = new DateOnly(2027, 1, 2) },
        }.Select(item => Convert.ToHexString(item.Fingerprint)).Distinct().Count());
    }
}
