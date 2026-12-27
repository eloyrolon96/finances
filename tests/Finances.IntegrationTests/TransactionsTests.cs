using System.Net;
using System.Text.Json;
using Npgsql;

namespace Finances.IntegrationTests;

[Collection(PostgresCollection.Name)]
public class TransactionsTests(Postgres postgres)
{
    [Theory]
    [InlineData("-0.01")]
    [InlineData("1234.5")]
    [InlineData("999999999999.99")]
    [InlineData("-999999999999.99")]
    public async Task A_transaction_keeps_its_data_and_the_account_currency(string amount)
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync(currency: "DKK");

        var path = await alice.CreateTransactionAsync(account, Json("2028-02-29", amount, " Café ñ € "));

        var transaction = await alice.ReadAsync(path);
        Assert.Equal("2028-02-29", transaction.GetProperty("date").GetString());
        Assert.Equal(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), transaction.GetProperty("amount").GetDecimal());
        Assert.Equal("DKK", transaction.GetProperty("currency").GetString());
        Assert.Equal(" Café ñ € ", transaction.GetProperty("description").GetString());
    }

    [Fact]
    public async Task Updating_and_deleting_affect_only_that_transaction()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        var other = await alice.CreateTransactionAsync(account);
        var path = await alice.CreateTransactionAsync(account);

        Assert.Equal(HttpStatusCode.OK, (await alice.SendAsync("PUT", path, Json("2026-12-31", "5.50", "Refund"))).Status);

        var corrected = await alice.ReadAsync(path);
        Assert.Equal("2026-12-31", corrected.GetProperty("date").GetString());
        Assert.Equal(5.50m, corrected.GetProperty("amount").GetDecimal());
        Assert.Equal("Refund", corrected.GetProperty("description").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await alice.SendAsync("DELETE", path)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await alice.SendAsync("GET", path)).Status);
        Assert.Equal(["Purchase"], await GetDescriptionsAsync(alice, account));
        Assert.Equal("2027-01-15", (await alice.ReadAsync(other)).GetProperty("date").GetString());
    }

    public static TheoryData<string, string> InvalidTransactions => new()
    {
        { """{"amount":1,"description":"x"}""", "date" },
        { """{"date":20270115,"amount":1,"description":"x"}""", "date" },
        { """{"date":"2027-01-15","amount":1,"description":5}""", "description" },
        { Json("2027-02-30", "1", "x"), "date" },
        { Json("15/01/2027", "1", "x"), "date" },
        { """{"date":"2027-01-15","description":"x"}""", "amount" },
        { Json("2027-01-15", "\"1\"", "x"), "amount" },
        { Json("2027-01-15", "0", "x"), "amount" },
        { Json("2027-01-15", "1.001", "x"), "amount" },
        { Json("2027-01-15", "1.00000000000000000000000000000000001", "x"), "amount" },
        { Json("2027-01-15", "1000000000000", "x"), "amount" },
        { Json("2027-01-15", "1e40", "x"), "amount" },
        { Json("2027-01-15", "1", ""), "description" },
        { Json("2027-01-15", "1", "a\0b"), "description" },
        { Json("2027-01-15", "1", new string('x', 201)), "description" },
    };

    [Theory]
    [MemberData(nameof(InvalidTransactions))]
    public async Task An_invalid_transaction_returns_400_on_create_and_update(string json, string field)
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        var path = await alice.CreateTransactionAsync(account);
        var before = (await alice.ReadAsync($"{account}/transactions")).GetRawText();

        foreach (var (status, body) in new[]
        {
            await alice.SendAsync("POST", $"{account}/transactions", json),
            await alice.SendAsync("PUT", path, json),
        })
        {
            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.Equal([field], Requests.FailedFields(body));
        }

        Assert.Equal(before, (await alice.ReadAsync($"{account}/transactions")).GetRawText());
    }

    [Fact]
    public async Task Two_equal_transactions_are_both_saved()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();

        await alice.CreateTransactionAsync(account);
        await alice.CreateTransactionAsync(account);

        Assert.Equal(["Purchase", "Purchase"], await GetDescriptionsAsync(alice, account));
    }

    [Theory]
    [InlineData("", "jan-31", "jan-15", "jan-01", "dec-31")]
    [InlineData("?from=2027-01-01", "jan-31", "jan-15", "jan-01")]
    [InlineData("?to=2027-01-15", "jan-15", "jan-01", "dec-31")]
    [InlineData("?from=2027-01-01&to=2027-01-15", "jan-15", "jan-01")]
    [InlineData("?from=2027-01-15&to=2027-01-15", "jan-15")]
    [InlineData("?from=2027-02-01")]
    public async Task The_list_goes_from_newest_to_oldest_and_includes_both_ends(string filter, params string[] expected)
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        foreach (var (date, description) in new[]
        {
            ("2027-01-15", "jan-15"), ("2026-12-31", "dec-31"), ("2027-01-31", "jan-31"), ("2027-01-01", "jan-01"),
        })
        {
            await alice.CreateTransactionAsync(account, Json(date, "-1", description));
        }

        Assert.Equal(expected, await GetDescriptionsAsync(alice, account, filter));
    }

    [Fact]
    public async Task Going_through_the_pages_returns_every_transaction_once()
    {
        // Without indexes: the one on transactions already returns sorted data and would hide a missing tie-break by id.
        var connectionString = new NpgsqlConnectionStringBuilder(await postgres.CreateMigratedDatabaseAsync())
        {
            Options = "-c enable_indexscan=off -c enable_indexonlyscan=off -c enable_bitmapscan=off",
        }.ConnectionString;
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        // Only two dates: almost every page break falls between transactions of the same day.
        await Task.WhenAll(Enumerable.Range(0, 51)
            .Select(number => alice.CreateTransactionAsync(account, Json(number % 2 == 0 ? "2027-01-01" : "2027-01-02", "-1", $"{number}"))));

        foreach (var (pageSize, pages) in new[] { (7, 8), (17, 3), (50, 2), (100, 1) })
        {
            var received = new List<string>();
            var keys = new List<string>();
            for (var page = 1; page <= pages; page++)
            {
                var response = await alice.ReadAsync($"{account}/transactions?pageSize={pageSize}&page={page}");
                received.AddRange(Descriptions(response));
                keys.AddRange(response.GetProperty("transactions").EnumerateArray()
                    .Select(transaction => $"{transaction.GetProperty("date")} {transaction.GetProperty("id")}"));
                Assert.Equal(page < pages, response.GetProperty("hasMore").GetBoolean());
            }

            Assert.Equal(Enumerable.Range(0, 51), received.Select(int.Parse).Order());
            Assert.Equal(keys.OrderDescending(StringComparer.Ordinal), keys);
        }

        Assert.Equal(50, (await GetDescriptionsAsync(alice, account)).Length);
    }

    [Theory]
    [InlineData("from=2027-02-30", "from")]
    [InlineData("to=yesterday", "to")]
    [InlineData("from=2027-01-02&to=2027-01-01", "to")]
    [InlineData("pageSize=0", "pageSize")]
    [InlineData("pageSize=101", "pageSize")]
    [InlineData("pageSize=x", "pageSize")]
    [InlineData("page=0", "page")]
    [InlineData("page=2147483647", "page")]
    public async Task An_invalid_filter_returns_400(string filter, string field)
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();

        var (status, body) = await alice.SendAsync("GET", $"{account}/transactions?{filter}");

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal([field], Requests.FailedFields(body));
    }

    [Fact]
    public async Task Logs_do_not_include_amounts_descriptions_or_names()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        // Values unique to this test: the PostgreSQL server and its logs are shared with the others.
        var account = await alice.CreateAccountAsync("PrivateName");
        var empty = await alice.CreateAccountAsync("PrivateName");
        var path = await alice.CreateTransactionAsync(account, Json("2027-01-15", "-7654321.09", "PrivateDescription"));
        await alice.SendAsync("PUT", path, Json("2027-01-16", "7654321.08", "PrivateDescription"));
        await alice.ReadAsync($"{account}/transactions");
        await alice.SendAsync("PUT", account, """{"name":"PrivateName"}""");
        await alice.SendAsync("POST", "/accounts", """{"name":"PrivateName","type":"other"}""");
        await alice.SendAsync("POST", $"{account}/transactions", Json("2027-02-30", "7654321.001", "PrivateDescription\0"));
        Assert.Equal(HttpStatusCode.Conflict, (await alice.SendAsync("DELETE", account)).Status);
        var creations = Enumerable.Range(0, 5).Select(_ => alice.SendAsync("POST", $"{empty}/transactions", Json("2027-01-15", "7654321.09", "PrivateDescription")));
        await Task.WhenAll(creations.Append(alice.SendAsync("DELETE", empty)));

        // An error of our own, to check that the database logs got this far.
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        await Assert.ThrowsAsync<PostgresException>(() => dataSource.CreateCommand("SELECT 'log_marker'::int").ExecuteScalarAsync());
        var (output, errors) = await postgres.Container.GetLogsAsync();
        var apiLogs = string.Join('\n', api.Logs);
        Assert.Contains("log_marker", output + errors);
        Assert.Contains("/transactions", apiLogs);
        foreach (var privateValue in new[] { "PrivateName", "PrivateDescription", "7654321" })
        {
            Assert.DoesNotContain(privateValue, apiLogs);
            Assert.DoesNotContain(privateValue, output + errors);
        }
    }

    private static string Json(string date, string amount, string description) =>
        $$"""{"date":"{{date}}","amount":{{amount}},"description":{{JsonSerializer.Serialize(description)}}}""";

    private static string[] Descriptions(JsonElement page) =>
        [.. page.GetProperty("transactions").EnumerateArray().Select(transaction => transaction.GetProperty("description").GetString()!)];

    private static async Task<string[]> GetDescriptionsAsync(HttpClient client, string account, string filter = "") =>
        Descriptions(await client.ReadAsync($"{account}/transactions{filter}"));

    private async Task<TestApi> CreateApiAsync() => new(await postgres.CreateMigratedDatabaseAsync());
}
