using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Npgsql;
using Xunit.Abstractions;

namespace Finances.IntegrationTests;

[Collection(PostgresCollection.Name)]
public class ReportsTests(Postgres postgres, ITestOutputHelper output)
{
    private const string January = "/reports/summary?from=2027-01-01&to=2027-01-31";

    [Fact]
    public async Task The_summary_adds_up_each_category_and_currency_in_the_period()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var (euros, more, dollars) = (
            await alice.CreateAccountAsync(), await alice.CreateAccountAsync(), await alice.CreateAccountAsync(currency: "USD"));
        await AddAsync(alice, euros, "2027-01-01", "-100.10", "Shopping");
        await AddAsync(alice, more, "2027-01-31", "20", "Shopping");
        await AddAsync(alice, euros, "2027-01-15", "-5", "Health");
        await AddAsync(alice, euros, "2027-01-15", "2000", "Income");
        await AddAsync(alice, euros, "2027-01-15", "-7", null);
        await AddAsync(alice, euros, "2027-01-15", "3", null);
        await AddAsync(alice, euros, "2027-01-15", "-500", "Transfers");
        await AddAsync(alice, dollars, "2027-01-15", "-1", "Health");
        // Just outside the period.
        await AddAsync(alice, euros, "2026-12-31", "-1000", "Health");
        await AddAsync(alice, euros, "2027-02-01", "-1000", "Health");

        var report = await alice.ReadAsync(January);

        Assert.Equal(("2027-01-01", "2027-01-31"), (report.GetProperty("from").GetString(), report.GetProperty("to").GetString()));
        Assert.Equal(
            [
                "EUR -92.10 +2003.00 =1910.90 x1 | Shopping 80.10 (2), - 7.00 (1), Health 5.00 (1) | Income 2000.00 (1), - 3.00 (1)",
                "USD -1.00 +0 =-1.00 x0 | Health 1.00 (1) | ",
            ],
            Describe(report));
        Assert.Equal(
            await alice.CategoryIdAsync("Shopping"),
            report.GetProperty("currencies")[0].GetProperty("spendingByCategory")[0].GetProperty("categoryId").GetString());

        // One account only.
        Assert.Equal(["EUR -0 +20.00 =20.00 x0 |  | Shopping 20.00 (1)"], Describe(await alice.ReadAsync($"{January}&account={more[10..]}")));
    }

    [Fact]
    public async Task A_summary_of_several_months_nets_a_refund_from_another_month()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        await AddAsync(alice, account, "2026-12-15", "-100", "Shopping");
        await AddAsync(alice, account, "2027-02-15", "20", "Shopping");
        await AddAsync(alice, account, "2027-03-15", "-7", null);

        var report = await alice.ReadAsync("/reports/summary?from=2026-12-01&to=2027-03-31");

        Assert.Equal(["EUR -87.00 +0 =-87.00 x0 | Shopping 80.00 (2), - 7.00 (1) | "], Describe(report));
    }

    [Fact]
    public async Task A_period_without_transactions_is_empty_and_one_with_only_excluded_ones_is_zero()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        Assert.Empty(Describe(await alice.ReadAsync(January)));

        await AddAsync(alice, await alice.CreateAccountAsync(), "2027-01-15", "-5", "Transfers");

        Assert.Equal(["EUR -0 +0 =0 x1 |  | "], Describe(await alice.ReadAsync(January)));
    }

    [Fact]
    public async Task Reports_reflect_changes_right_away()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        var path = await AddAsync(alice, account, "2027-01-15", "-5", null);
        await AssertReportAsync("EUR -5.00 +0 =-5.00 x0 | - 5.00 (1) | ");

        await alice.SendAsync("PUT", path, """{"date":"2027-01-16","amount":-6,"description":"x"}""");
        var health = await alice.CategoryIdAsync("Health");
        await alice.SendAsync("PUT", $"{path}/category", $$"""{"categoryId":"{{health}}"}""");
        await AssertReportAsync("EUR -6.00 +0 =-6.00 x0 | Health 6.00 (1) | ");

        await alice.SendAsync("PUT", $"/categories/{health}", """{"name":"Wellbeing","excludedFromReports":true}""");
        await AssertReportAsync("EUR -0 +0 =0 x1 |  | ");
        await alice.SendAsync("PUT", $"/categories/{health}", """{"name":"Wellbeing","excludedFromReports":false}""");
        await AssertReportAsync("EUR -6.00 +0 =-6.00 x0 | Wellbeing 6.00 (1) | ");

        await alice.SendAsync("DELETE", path);
        await AssertReportAsync();

        async Task AssertReportAsync(params string[] expected) => Assert.Equal(expected, Describe(await alice.ReadAsync(January)));
    }

    [Fact]
    public async Task The_largest_amounts_are_added_exactly()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        for (var number = 0; number < 11; number++)
        {
            await AddAsync(alice, account, "2027-01-15", "-999999999999.99", "Health");
        }

        Assert.Equal(["EUR -10999999999999.89 +0 =-10999999999999.89 x0 | Health 10999999999999.89 (11) | "], Describe(await alice.ReadAsync(January)));
    }

    [Fact]
    public async Task Each_month_of_the_evolution_is_equal_to_its_summary()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var (first, second) = (await alice.CreateAccountAsync(), await alice.CreateAccountAsync(currency: "DKK"));
        foreach (var (account, date, amount, category) in new[]
        {
            (first, "2027-11-30", "-1", "Health"), (first, "2027-12-01", "-2", "Health"), (first, "2027-12-31", "3", "Health"),
            (second, "2027-12-31", "-4", null), (first, "2028-02-29", "-5", "Shopping"), (first, "2028-02-01", "-6", "Transfers"),
            (first, "2028-03-01", "-7", "Health"),
        })
        {
            await AddAsync(alice, account, date, amount, category);
        }

        foreach (var filter in new[] { "", $"&account={first[10..]}" })
        {
            var months = (await alice.ReadAsync($"/reports/evolution?from=2027-12&to=2028-02{filter}")).EnumerateArray().ToList();

            Assert.Equal(["2027-12-01", "2028-01-01", "2028-02-01"], months.Select(month => month.GetProperty("from").GetString()));
            Assert.Equal(["2027-12-31", "2028-01-31", "2028-02-29"], months.Select(month => month.GetProperty("to").GetString()));
            Assert.Empty(Describe(months[1]));
            Assert.Equal(filter.Length == 0 ? 2 : 1, Describe(months[0]).Length);
            foreach (var month in months)
            {
                var summary = await alice.ReadAsync($"/reports/summary?from={month.GetProperty("from")}&to={month.GetProperty("to")}{filter}");
                Assert.Equal(summary.GetRawText(), month.GetRawText());
            }
        }
    }

    [Theory]
    [InlineData("2027-01", "2029-12", 36)]
    [InlineData("2027-01", "2030-01", null)]
    [InlineData("9999-12", "9999-12", 1)]
    [InlineData("0001-01", "9999-12", null)]
    public async Task The_evolution_has_at_most_36_months(string from, string to, int? months)
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");

        var (status, body) = await alice.SendAsync("GET", $"/reports/evolution?from={from}&to={to}");

        if (months is null)
        {
            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.Equal(["to"], Requests.FailedFields(body));
        }
        else
        {
            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Equal(months, JsonDocument.Parse(body).RootElement.GetArrayLength());
        }
    }

    [Fact]
    public async Task An_invalid_request_returns_400_with_the_field()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        using var bob = await api.SignInAsAsync("bob@example.com");

        foreach (var (query, fields) in new (string, string[])[]
        {
            ("summary", ["from", "to"]),
            ("summary?from=2027-01-01", ["to"]),
            ("summary?from=2027-02-30&to=2027-03-01", ["from"]),
            ("summary?from=2027-01-01&to=2027-01", ["to"]),
            ("summary?from=2027-01-02&to=2027-01-01", ["to"]),
            ("evolution", ["from", "to"]),
            ("evolution?to=2027-01", ["from"]),
            ("evolution?from=2027-13&to=2028-01", ["from"]),
            ("evolution?from=2027-01&to=2027-01-31", ["to"]),
            ("evolution?from=2027-02&to=2027-01", ["to"]),
        })
        {
            var (status, body) = await alice.SendAsync("GET", $"/reports/{query}");
            Assert.True(status == HttpStatusCode.BadRequest, query);
            Assert.Equal(fields, Requests.FailedFields(body).Order());
        }

        var notOwned = (await bob.CreateAccountAsync())[10..];
        foreach (var report in new[] { January, "/reports/evolution?from=2027-01&to=2027-01" })
        {
            var responses = new List<string>();
            foreach (var account in new[] { "x", Guid.CreateVersion7().ToString(), notOwned })
            {
                var (status, body) = await alice.SendAsync("GET", $"{report}&account={account}");
                Assert.Equal(HttpStatusCode.BadRequest, status);
                Assert.Equal(["account"], Requests.FailedFields(body));
                responses.Add(body);
            }

            Assert.Single(responses.Distinct());
        }
    }

    [Fact]
    public async Task Nothing_of_another_person_is_counted_or_logged()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        using var bob = await api.SignInAsAsync("bob@example.com");
        // Values unique to this test: the PostgreSQL logs are shared with the others.
        await alice.CreateCategoryAsync("HiddenCategory");
        await AddAsync(alice, await alice.CreateAccountAsync(), "2027-01-15", "-6543217.89", "HiddenCategory");
        await AddAsync(bob, await bob.CreateAccountAsync(), "2027-01-15", "-1", "Health");
        const string evolution = "/reports/evolution?from=2027-01&to=2027-01";

        Assert.Equal(["EUR -1.00 +0 =-1.00 x0 | Health 1.00 (1) | "], Describe(await bob.ReadAsync(January)));
        Assert.Equal(["EUR -1.00 +0 =-1.00 x0 | Health 1.00 (1) | "], Describe((await bob.ReadAsync(evolution))[0]));
        Assert.Contains("HiddenCategory 6543217.89", Assert.Single(Describe(await alice.ReadAsync(January))));
        await alice.ReadAsync(evolution);
        await alice.SendAsync("PUT", await alice.CategoryAsync("HiddenCategory"), """{"name":"HiddenCategory","excludedFromReports":"x"}""");

        var databaseLogs = await postgres.GetLogsAsync();
        var apiLogs = string.Join('\n', api.Logs);
        Assert.Contains("/reports/summary", apiLogs);
        foreach (var privateValue in new[] { "HiddenCategory", "6543217" })
        {
            Assert.DoesNotContain(privateValue, apiLogs);
            Assert.DoesNotContain(privateValue, databaseLogs);
        }
    }

    [Fact]
    public async Task Three_years_with_fifty_thousand_transactions_are_added_up_in_a_reasonable_time()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        await dataSource.CreateCommand($"""
            WITH own AS (SELECT array_agg(id) AS ids FROM categories)
            INSERT INTO transactions (id, account_id, date, amount, currency, description, category_id)
            SELECT gen_random_uuid(), '{account[10..]}', date '2027-01-01' + number % 1096, -1, 'EUR', 'Purchase', ids[number % 14 + 1]
            FROM own, generate_series(1, 50000) AS number
            """).ExecuteNonQueryAsync();

        var clock = Stopwatch.StartNew();
        var months = await alice.ReadAsync("/reports/evolution?from=2027-01&to=2029-12");

        output.WriteLine($"Evolution of 50,000 transactions: {clock.ElapsedMilliseconds} ms");
        Assert.Equal(36, months.GetArrayLength());
        Assert.Equal(50_000, months.EnumerateArray().Select(month => month.GetProperty("currencies")[0]).Sum(currency =>
            currency.GetProperty("excludedTransactions").GetInt32()
            + currency.GetProperty("spendingByCategory").EnumerateArray().Sum(category => category.GetProperty("transactions").GetInt32())));
        // The goal is 2 seconds on the development machine: the margin is for slower ones.
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"It took {clock.Elapsed}.");
    }

    /// <summary>One line for each currency: spending, income, difference, left out, and the detail.</summary>
    private static string[] Describe(JsonElement report) =>
        [.. report.GetProperty("currencies").EnumerateArray().Select(currency =>
            $"{currency.GetProperty("currency")} -{currency.GetProperty("spending").GetRawText()} +{currency.GetProperty("income").GetRawText()}"
            + $" ={currency.GetProperty("difference").GetRawText()} x{currency.GetProperty("excludedTransactions")}"
            + $" | {Detail(currency, "spendingByCategory")} | {Detail(currency, "incomeByCategory")}")];

    private static string Detail(JsonElement currency, string list) => string.Join(", ", currency.GetProperty(list).EnumerateArray().Select(category =>
        $"{category.GetProperty("name").GetString() ?? "-"} {category.GetProperty("amount").GetRawText()} ({category.GetProperty("transactions")})"));

    private static async Task<string> AddAsync(HttpClient client, string account, string date, string amount, string? category)
    {
        var id = category is null ? "null" : $"\"{await client.CategoryIdAsync(category)}\"";
        return await client.CreateTransactionAsync(
            account, $$"""{"date":"{{date}}","amount":{{amount}},"description":"x","categoryId":{{id}}}""");
    }

    private async Task<TestApi> CreateApiAsync() => new(await postgres.CreateMigratedDatabaseAsync());
}
