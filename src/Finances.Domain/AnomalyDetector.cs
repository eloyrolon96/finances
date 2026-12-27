using System.Text;

namespace Finances.Domain;

/// <summary>What is needed of a transaction to look for anomalies.</summary>
public sealed record Charge(Guid Id, DateOnly Date, decimal Amount, string Description);

/// <summary>
/// Something strange in a charge compared with previous ones. A duplicate has one previous charge, and an increase has
/// two: <paramref name="EarlierId"/> is the oldest.
/// </summary>
public sealed record Anomaly(string Type, Guid ChargeId, Guid PreviousId, Guid? EarlierId)
{
    public const string Duplicate = "duplicate";
    public const string Increase = "increase";
}

/// <summary>Looks for duplicate charges and subscriptions that went up among the transactions of one account.</summary>
public static class AnomalyDetector
{
    private const int MaxDuplicateDays = 3;
    private const int UsualCharges = 5;
    private const int UsualDays = 30;
    private const int MinMonthDays = 26;
    private const int MaxMonthDays = 35;

    /// <returns>From the oldest charge to the newest. The same transactions always give the same result.</returns>
    public static IReadOnlyList<Anomaly> Detect(IEnumerable<Charge> transactions)
    {
        var found = new List<(Charge Charge, Anomaly Anomaly)>();
        foreach (var merchant in transactions.Where(transaction => transaction.Amount < 0).GroupBy(charge => MerchantOf(charge.Description)))
        {
            var byAmount = merchant
                .GroupBy(charge => charge.Amount)
                .Select(charges => charges.OrderBy(charge => charge.Date).ThenBy(charge => charge.Id).ToArray())
                .ToList();
            foreach (var equal in byAmount)
            {
                found.AddRange(FindDuplicates(equal));
            }

            found.AddRange(FindIncreases(byAmount));
        }

        return [.. found
            .OrderBy(item => item.Charge.Date).ThenBy(item => item.Charge.Id).ThenBy(item => item.Anomaly.Type, StringComparer.Ordinal)
            .Select(item => item.Anomaly)];
    }

    /// <summary>Only the letters: banks add numbers and symbols that change with each charge.</summary>
    private static string MerchantOf(string description)
    {
        var letters = new StringBuilder(description.Length);
        foreach (var rune in description.EnumerateRunes().Where(Rune.IsLetter))
        {
            letters.Append(Rune.ToUpperInvariant(rune).ToString());
        }

        return letters.Length > 0 ? letters.ToString() : description;
    }

    /// <param name="equal">Charges for the same amount, from oldest to newest.</param>
    private static IEnumerable<(Charge, Anomaly)> FindDuplicates(Charge[] equal)
    {
        for (var index = 1; index < equal.Length; index++)
        {
            var (previous, charge) = (equal[index - 1], equal[index]);
            // The fifth one before the pair is recent enough: so are the four after it.
            var isUsual = index - 1 >= UsualCharges && DaysBetween(equal[index - 1 - UsualCharges], previous) <= UsualDays;
            if (DaysBetween(previous, charge) <= MaxDuplicateDays && !isUsual)
            {
                yield return (charge, new Anomaly(Anomaly.Duplicate, charge.Id, previous.Id, null));
            }
        }
    }

    /// <param name="byAmount">Charges grouped by amount, each group from oldest to newest.</param>
    private static IEnumerable<(Charge, Anomaly)> FindIncreases(List<Charge[]> byAmount)
    {
        // Charges that repeated the amount of the previous month and were not charged again the next one.
        var ended = byAmount
            .SelectMany(equal => equal
                .Where(charge => LastBetween(equal, charge.Date.DayNumber + MinMonthDays, charge.Date.DayNumber + MaxMonthDays) is null)
                .Select(charge => (Previous: charge, Earlier: MonthBefore(equal, charge))))
            .Where(pair => pair.Earlier is not null)
            .OrderBy(pair => pair.Previous.Date).ThenBy(pair => pair.Previous.Id)
            .ToList();
        var endedCharges = ended.Select(pair => pair.Previous).ToArray();

        foreach (var equal in byAmount)
        {
            foreach (var charge in equal)
            {
                var day = charge.Date.DayNumber;
                for (var index = CountUntil(endedCharges, day - MinMonthDays) - 1;
                    index >= 0 && endedCharges[index].Date.DayNumber >= day - MaxMonthDays;
                    index--)
                {
                    // Money going out is negative: a higher charge is a lower number.
                    if (endedCharges[index].Amount > charge.Amount)
                    {
                        if (MonthBefore(equal, charge) is null)
                        {
                            yield return (charge, new Anomaly(
                                Anomaly.Increase, charge.Id, endedCharges[index].Id, ended[index].Earlier!.Id));
                        }

                        break;
                    }
                }
            }
        }
    }

    /// <returns>The newest of the charges made a month before, or <c>null</c>.</returns>
    private static Charge? MonthBefore(Charge[] sorted, Charge charge) =>
        LastBetween(sorted, charge.Date.DayNumber - MaxMonthDays, charge.Date.DayNumber - MinMonthDays);

    private static Charge? LastBetween(Charge[] sorted, int firstDay, int lastDay)
    {
        var count = CountUntil(sorted, lastDay);
        return count > 0 && sorted[count - 1].Date.DayNumber >= firstDay ? sorted[count - 1] : null;
    }

    /// <summary>How many charges there are up to a day, included. A binary search: an account can have thousands of equal ones.</summary>
    private static int CountUntil(Charge[] sorted, int day)
    {
        var (low, high) = (0, sorted.Length);
        while (low < high)
        {
            var middle = (low + high) / 2;
            (low, high) = sorted[middle].Date.DayNumber <= day ? (middle + 1, high) : (low, middle);
        }

        return low;
    }

    private static int DaysBetween(Charge first, Charge second) => second.Date.DayNumber - first.Date.DayNumber;
}
