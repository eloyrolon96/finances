using Finances.Domain;

namespace Finances.UnitTests;

public class MoneyTests
{
    [Fact]
    public void Adding_amounts_in_the_same_currency_is_exact()
    {
        var sum = new Money(0.10m, "ARS") + new Money(0.20m, "ARS");

        Assert.Equal(new Money(0.30m, "ARS"), sum);
    }

    // It has more digits than a double can hold: it fails if the sum goes through floating point.
    [Fact]
    public void Adding_a_cent_to_a_huge_amount_keeps_precision()
    {
        var sum = new Money(1234567890123456.78m, "ARS") + new Money(0.01m, "ARS");

        Assert.Equal(new Money(1234567890123456.79m, "ARS"), sum);
    }

    [Fact]
    public void Adding_amounts_in_different_currencies_is_rejected()
    {
        var pesos = new Money(1m, "ARS");
        var dollars = new Money(1m, "USD");

        var error = Assert.Throws<InvalidOperationException>(() => pesos + dollars);

        Assert.Contains("ARS", error.Message);
        Assert.Contains("USD", error.Message);
    }
}
