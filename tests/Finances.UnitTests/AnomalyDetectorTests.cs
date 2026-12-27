using Finances.Domain;

namespace Finances.UnitTests;

public class AnomalyDetectorTests
{
    private static readonly DateOnly Start = new(2027, 1, 31);

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public void Equal_charges_up_to_3_days_apart_are_a_duplicate(int days, bool duplicate)
    {
        var (first, second) = (Charge(0, -10), Charge(days, -10));

        foreach (var order in new[] { new[] { first, second }, [second, first] })
        {
            var anomalies = AnomalyDetector.Detect(order);
            if (!duplicate)
            {
                Assert.Empty(anomalies);
                continue;
            }

            var anomaly = Assert.Single(anomalies);
            Assert.Equal(Anomaly.Duplicate, anomaly.Type);
            Assert.Null(anomaly.EarlierId);
            Assert.Equal(new[] { first.Id, second.Id }.Order(), new[] { anomaly.PreviousId, anomaly.ChargeId }.Order());
            if (days > 0)
            {
                Assert.Equal(second.Id, anomaly.ChargeId);
            }
        }
    }

    [Fact]
    public void Another_amount_another_merchant_and_money_coming_in_are_not_duplicates()
    {
        Assert.Empty(AnomalyDetector.Detect([Charge(0, -10), Charge(0, -10.01m)]));
        Assert.Empty(AnomalyDetector.Detect([Charge(0, -10), Charge(0, -10, "Other")]));
        Assert.Empty(AnomalyDetector.Detect([Charge(0, 10), Charge(0, 10)]));
        Assert.Empty(AnomalyDetector.Detect([Charge(0, -10), Charge(0, 10)]));
    }

    [Theory]
    [InlineData("NETFLIX.COM 0123", "Netflix.com  0456", true)]
    [InlineData("Café*Nord", "CAFÉ nord", true)]
    [InlineData("Cafe", "Café", false)]
    [InlineData("Netflix", "Netflix Inc", false)]
    [InlineData("1234", "1234", true)]
    [InlineData("1234", "1235", false)]
    [InlineData("1234", "Shop", false)]
    public void Merchants_are_compared_by_their_letters(string first, string second, bool same) =>
        Assert.Equal(same, AnomalyDetector.Detect([Charge(0, -10, first), Charge(1, -10, second)]).Count == 1);

    [Fact]
    public void Three_equal_charges_in_a_row_give_two_alerts_with_the_closest_previous_one()
    {
        var charges = new[] { Charge(0, -10), Charge(1, -10), Charge(2, -10) };

        var anomalies = AnomalyDetector.Detect(charges);

        Assert.Equal(
            [(charges[0].Id, charges[1].Id), (charges[1].Id, charges[2].Id)],
            anomalies.Select(anomaly => (anomaly.PreviousId, anomaly.ChargeId)));
    }

    [Theory]
    [InlineData(4, 30, true)]
    [InlineData(5, 30, false)]
    [InlineData(5, 31, true)]
    public void A_usual_expense_is_not_a_duplicate(int others, int oldestDaysBefore, bool duplicate)
    {
        // Every 5 days, so they are not duplicates of each other.
        var previous = Enumerable.Range(0, others).Select(number => Charge(number == 0 ? -oldestDaysBefore : -5 * number, -10));

        var anomalies = AnomalyDetector.Detect([.. previous, Charge(0, -10), Charge(1, -10)]);

        Assert.Equal(duplicate ? 1 : 0, anomalies.Count);
    }

    [Theory]
    [InlineData(26, 35, true)]
    [InlineData(35, 26, true)]
    [InlineData(25, 30, false)]
    [InlineData(36, 30, false)]
    [InlineData(30, 25, false)]
    [InlineData(30, 36, false)]
    public void A_higher_amount_after_two_equal_months_is_an_increase(int firstGap, int secondGap, bool increase)
    {
        var charges = new[] { Charge(0, -10), Charge(firstGap, -10), Charge(firstGap + secondGap, -12) };

        var anomalies = AnomalyDetector.Detect(charges);

        Assert.Equal(increase ? [new Anomaly(Anomaly.Increase, charges[2].Id, charges[1].Id, charges[0].Id)] : [], anomalies);
    }

    [Theory]
    [InlineData(-10, -10, -10)]
    [InlineData(-10, -10, -9)]
    [InlineData(-10, -11, -12)]
    [InlineData(-10, -10, 12)]
    public void Other_monthly_amounts_are_not_an_increase(int first, int second, int third) =>
        Assert.Empty(AnomalyDetector.Detect([Charge(0, first), Charge(30, second), Charge(60, third)]));

    [Fact]
    public void Two_subscriptions_of_the_same_merchant_are_not_an_increase()
    {
        // The second one is five days later each month: 15 comes 35 days after 10.
        var charges = Enumerable.Range(0, 4).SelectMany(month => new[] { Charge(30 * month, -10), Charge((30 * month) + 5, -15) });

        Assert.Empty(AnomalyDetector.Detect(charges));
    }

    [Fact]
    public void A_separate_higher_purchase_is_not_an_increase_if_the_old_amount_is_still_charged()
    {
        var charges = new[] { Charge(0, -10), Charge(30, -10), Charge(58, -80) };
        Assert.Single(AnomalyDetector.Detect(charges));

        Assert.Empty(AnomalyDetector.Detect([.. charges, Charge(60, -10)]));
    }

    [Fact]
    public void After_an_increase_the_new_amount_does_not_alert_again()
    {
        var charges = Enumerable.Range(0, 6).Select(month => Charge(30 * month, month < 3 ? -10 : -12)).ToArray();

        var anomaly = Assert.Single(AnomalyDetector.Detect(charges));

        Assert.Equal((charges[3].Id, charges[2].Id, charges[1].Id), (anomaly.ChargeId, anomaly.PreviousId, anomaly.EarlierId));
    }

    [Fact]
    public void The_result_does_not_depend_on_the_order()
    {
        // Several charges on the same day: which one goes with which must be stable.
        var charges = new[] { 0, 0, 0, 30, 30, 60, 60 }.Select((day, index) => Charge(day, index < 5 ? -10 : -12)).ToArray();
        var expected = AnomalyDetector.Detect(charges);

        Assert.NotEmpty(expected);
        for (var seed = 0; seed < 20; seed++)
        {
            var shuffled = charges.ToArray();
            new Random(seed).Shuffle(shuffled);
            Assert.Equal(expected, AnomalyDetector.Detect(shuffled));
        }
    }

    private static Charge Charge(int day, decimal amount, string description = "Shop") =>
        new(Guid.CreateVersion7(), Start.AddDays(day), amount, description);
}
