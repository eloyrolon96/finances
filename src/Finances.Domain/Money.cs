namespace Finances.Domain;

/// <summary>An amount of money with its currency.</summary>
public sealed record Money(decimal Amount, string Currency)
{
    public static Money operator +(Money a, Money b)
    {
        if (a.Currency != b.Currency)
        {
            throw new InvalidOperationException($"Cannot add amounts in {a.Currency} and {b.Currency}.");
        }

        return a with { Amount = a.Amount + b.Amount };
    }
}
