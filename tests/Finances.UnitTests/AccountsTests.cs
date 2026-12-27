using Finances.Domain;

namespace Finances.UnitTests;

public class AccountsTests
{
    [Theory]
    [InlineData(1, true)]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void A_name_has_up_to_100_characters(int length, bool valid) =>
        Assert.Equal(valid, Account.IsValidName(new string('x', length)));

    [Theory]
    [InlineData(1, true)]
    [InlineData(200, true)]
    [InlineData(201, false)]
    public void A_description_has_up_to_200_characters(int length, bool valid) =>
        Assert.Equal(valid, Transaction.IsValidDescription(new string('x', length)));

    // A null character would make PostgreSQL fail.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("a\0b")]
    [InlineData("a\nb")]
    [InlineData("a\u2028b")]
    [InlineData("\u200b")]
    public void Text_that_is_empty_or_has_control_characters_is_rejected(string? text)
    {
        Assert.False(Account.IsValidName(text));
        Assert.False(Transaction.IsValidDescription(text));
    }

    // A compound emoji includes an invisible joining character.
    [Fact]
    public void Text_with_emojis_and_accents_is_accepted() => Assert.True(Account.IsValidName("Café 👩\u200d💻"));

    [Theory]
    [InlineData("bank", true)]
    [InlineData("card", true)]
    [InlineData("cash", true)]
    [InlineData("Bank", false)]
    [InlineData("other", false)]
    [InlineData(null, false)]
    public void Only_known_types_are_accepted(string? type, bool valid) => Assert.Equal(valid, Account.IsValidType(type));

    [Theory]
    [InlineData("EUR", true)]
    [InlineData("USD", true)]
    [InlineData("DKK", true)]
    [InlineData("eur", false)]
    [InlineData("ARS", false)]
    [InlineData(null, false)]
    public void Only_known_currencies_are_accepted(string? currency, bool valid) =>
        Assert.Equal(valid, Account.IsValidCurrency(currency));

    [Theory]
    [InlineData("0.01", "0.01")]
    [InlineData("-12.5", "-12.5")]
    [InlineData("7", "7")]
    [InlineData("999999999999.99", "999999999999.99")]
    [InlineData("-999999999999.99", "-999999999999.99")]
    public void A_valid_amount_is_read_unchanged(string text, string expected)
    {
        Assert.True(Transaction.TryReadAmount(text, out var amount));
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), amount);
    }

    // The second to last has more digits than decimal can hold: converting it would round it to 1.
    [Theory]
    [InlineData("0")]
    [InlineData("-0.00")]
    [InlineData("1.001")]
    [InlineData("1000000000000")]
    [InlineData("-1000000000000.00")]
    [InlineData("1.00000000000000000000000000000000001")]
    [InlineData("1e40")]
    public void An_amount_that_is_zero_too_large_or_has_over_two_decimals_is_rejected(string text) =>
        Assert.False(Transaction.TryReadAmount(text, out _));
}
