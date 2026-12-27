using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Finances.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit.Abstractions;

namespace Finances.IntegrationTests;

[Collection(PostgresCollection.Name)]
public class AlertsTests(Postgres postgres, ITestOutputHelper output)
{
    [Fact]
    public async Task Alerts_follow_the_transactions_entered_corrected_and_deleted()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync(currency: "DKK");
        var first = await alice.CreateTransactionAsync(account, Json("2027-01-01", "-10", "Gym 1"));
        var second = await alice.CreateTransactionAsync(account, Json("2027-01-02", "-10.00", "GYM 2"));
        await WaitForReviewsAsync(connectionString);

        var alert = Assert.Single(await ListAsync(alice));
        Assert.Equal("duplicate", alert.GetProperty("type").GetString());
        Assert.Equal(account[10..], alert.GetProperty("accountId").GetString());
        Assert.False(alert.GetProperty("dismissed").GetBoolean());
        Assert.Equal(["2027-01-01 -10.00 DKK Gym 1", "2027-01-02 -10.00 DKK GYM 2"], Describe(alert));
        Assert.Equal(first[^36..], alert.GetProperty("transactions")[0].GetProperty("id").GetString());
        Assert.Equal(alert.GetRawText(), (await alice.ReadAsync($"/alerts/{Id(alert)}")).GetRawText());

        // Still a duplicate: it is the same alert, with the new data.
        await alice.SendAsync("PUT", second, Json("2027-01-03", "-10", "Gym 3"));
        await WaitForReviewsAsync(connectionString);
        var corrected = Assert.Single(await ListAsync(alice));
        Assert.Equal(Id(alert), Id(corrected));
        Assert.Equal(["2027-01-01 -10.00 DKK Gym 1", "2027-01-03 -10.00 DKK Gym 3"], Describe(corrected));

        await alice.SendAsync("PUT", second, Json("2027-01-03", "-11", "Gym"));
        await WaitForReviewsAsync(connectionString);
        Assert.Empty(await ListAsync(alice));

        await alice.SendAsync("PUT", second, Json("2027-01-03", "-10", "Gym"));
        await WaitForReviewsAsync(connectionString);
        Assert.Single(await ListAsync(alice));
        Assert.Equal(HttpStatusCode.NoContent, (await alice.SendAsync("DELETE", first)).Status);
        await WaitForReviewsAsync(connectionString);
        Assert.Empty(await ListAsync(alice));
    }

    [Fact]
    public async Task An_import_gives_alerts_and_importing_again_does_not_repeat_them()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        const string csv = "Date,Text,Amount\n2027-01-05,Stream 01,-9.99\n2027-02-05,Stream 02,-9.99\n2027-03-05,Stream 03,-12.99\n"
            + "2027-03-01,Shop,-50\n2027-03-02,Shop,-50\n";

        for (var time = 0; time < 2; time++)
        {
            await ImportAsync(alice, account, csv);
            await WaitForReviewsAsync(connectionString);

            var alerts = await ListAsync(alice);
            Assert.Equal(["increase", "duplicate"], alerts.Select(alert => alert.GetProperty("type").GetString()));
            Assert.Equal(
                ["2027-01-05 -9.99 EUR Stream 01", "2027-02-05 -9.99 EUR Stream 02", "2027-03-05 -12.99 EUR Stream 03"], Describe(alerts[0]));
        }
    }

    [Fact]
    public async Task Dismissing_and_restoring_move_the_alert_and_can_be_repeated()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        var paths = await CreateDuplicateAsync(alice, account);
        await WaitForReviewsAsync(connectionString);
        var id = Id(Assert.Single(await ListAsync(alice)));

        for (var time = 0; time < 2; time++)
        {
            var (status, body) = await alice.SendAsync("PUT", $"/alerts/{id}/dismissal");
            Assert.Equal(HttpStatusCode.OK, status);
            Assert.True(JsonDocument.Parse(body).RootElement.GetProperty("dismissed").GetBoolean());
        }

        // A new review does not activate it again.
        await alice.CreateTransactionAsync(account, Json("2027-06-01", "-1", "Other"));
        await WaitForReviewsAsync(connectionString);
        Assert.Empty(await ListAsync(alice));
        Assert.Empty(await ListAsync(alice, "?status=active"));
        Assert.Equal(id, Id(Assert.Single(await ListAsync(alice, "?status=dismissed"))));

        for (var time = 0; time < 2; time++)
        {
            Assert.Equal(HttpStatusCode.OK, (await alice.SendAsync("DELETE", $"/alerts/{id}/dismissal")).Status);
        }

        Assert.Equal(id, Id(Assert.Single(await ListAsync(alice))));
        Assert.Empty(await ListAsync(alice, "?status=dismissed"));

        // A dismissed one also disappears when there is nothing strange anymore.
        await alice.SendAsync("PUT", $"/alerts/{id}/dismissal");
        await alice.SendAsync("PUT", paths[1], Json("2027-01-02", "-77", "Shop"));
        await WaitForReviewsAsync(connectionString);
        Assert.Empty(await ListAsync(alice, "?status=dismissed"));
        Assert.Equal(HttpStatusCode.NotFound, (await alice.SendAsync("GET", $"/alerts/{id}")).Status);
    }

    [Fact]
    public async Task An_alert_is_the_same_one_if_a_correction_changes_the_order_of_its_charges()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        var first = await alice.CreateTransactionAsync(account, Json("2027-01-01", "-10", "Gym"));
        await alice.CreateTransactionAsync(account, Json("2027-01-02", "-10", "Gym"));
        await WaitForReviewsAsync(connectionString);
        var id = Id(Assert.Single(await ListAsync(alice)));
        await alice.SendAsync("PUT", $"/alerts/{id}/dismissal");

        await alice.SendAsync("PUT", first, Json("2027-01-03", "-10", "Gym"));
        await WaitForReviewsAsync(connectionString);

        Assert.Empty(await ListAsync(alice));
        var alert = Assert.Single(await ListAsync(alice, "?status=dismissed"));
        Assert.Equal(id, Id(alert));
        Assert.Equal(["2027-01-02 -10.00 EUR Gym", "2027-01-03 -10.00 EUR Gym"], Describe(alert));
    }

    [Fact]
    public async Task Deleting_a_charge_reviews_the_others_and_accounts_are_not_mixed()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var (account, other) = (await alice.CreateAccountAsync(), await alice.CreateAccountAsync());
        await alice.CreateTransactionAsync(account, Json("2027-01-01", "-10", "Gym"));
        var middle = await alice.CreateTransactionAsync(account, Json("2027-01-02", "-10", "Gym"));
        await alice.CreateTransactionAsync(account, Json("2027-01-03", "-10", "Gym"));
        await alice.CreateTransactionAsync(other, Json("2027-01-02", "-10", "Gym"));
        await WaitForReviewsAsync(connectionString);
        Assert.Equal(2, (await ListAsync(alice)).Count);

        await alice.SendAsync("DELETE", middle);
        await WaitForReviewsAsync(connectionString);

        Assert.Equal(["2027-01-01 -10.00 EUR Gym", "2027-01-03 -10.00 EUR Gym"], Describe(Assert.Single(await ListAsync(alice))));
    }

    [Fact]
    public async Task The_list_goes_from_newest_to_oldest_by_pages_and_accounts()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var (first, second) = (await alice.CreateAccountAsync(), await alice.CreateAccountAsync());
        // Several with the same date: the page breaks fall between them.
        foreach (var (account, merchant, day) in new[]
        {
            (first, "a", "01"), (first, "b", "05"), (second, "c", "05"), (first, "d", "05"), (second, "e", "05"), (first, "f", "09"),
        })
        {
            await CreateDuplicateAsync(alice, account, merchant, $"2027-01-{day}");
        }

        await WaitForReviewsAsync(connectionString);

        var received = new List<JsonElement>();
        for (var page = 1; page <= 3; page++)
        {
            var response = await alice.ReadAsync($"/alerts?pageSize=2&page={page}");
            Assert.Equal((page, 2, page < 3), (
                response.GetProperty("page").GetInt32(), response.GetProperty("pageSize").GetInt32(), response.GetProperty("hasMore").GetBoolean()));
            received.AddRange(response.GetProperty("alerts").EnumerateArray());
        }

        Assert.Equal(6, received.Select(Id).Distinct().Count());
        Assert.Equal(["09", "05", "05", "05", "05", "01"], received.Select(alert => Describe(alert)[1][8..10]));
        Assert.Equal("abdf", await MerchantsAsync($"?account={first[10..]}"));
        Assert.Equal("ce", await MerchantsAsync($"?account={second[10..]}"));

        async Task<string> MerchantsAsync(string filter) =>
            string.Concat((await ListAsync(alice, filter)).Select(alert => Describe(alert)[0][^1]).Order());
    }

    [Fact]
    public async Task An_invalid_filter_returns_400()
    {
        await using var api = new TestApi(await postgres.CreateMigratedDatabaseAsync());
        using var alice = await api.SignInAsAsync("alice@example.com");
        using var bob = await api.SignInAsAsync("bob@example.com");
        var notOwned = (await bob.CreateAccountAsync())[10..];

        foreach (var (filter, field) in new[]
        {
            ("status=other", "status"), ("status=", "status"), ("page=0", "page"), ("pageSize=101", "pageSize"), ("pageSize=0", "pageSize"),
            ("account=x", "account"), ($"account={Guid.CreateVersion7()}", "account"), ($"account={notOwned}", "account"),
        })
        {
            var (status, body) = await alice.SendAsync("GET", $"/alerts?{filter}");
            Assert.True(status == HttpStatusCode.BadRequest, filter);
            Assert.Equal([field], Requests.FailedFields(body));
        }
    }

    [Fact]
    public async Task Alerts_of_others_look_nonexistent()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        using var bob = await api.SignInAsAsync("bob@example.com");
        await CreateDuplicateAsync(alice, await alice.CreateAccountAsync());
        await WaitForReviewsAsync(connectionString);
        var alert = Assert.Single(await ListAsync(alice));

        foreach (var (method, suffix) in new[] { ("GET", ""), ("PUT", "/dismissal"), ("DELETE", "/dismissal") })
        {
            var response = await bob.SendAsync(method, $"/alerts/{Id(alert)}{suffix}");
            Assert.Equal(HttpStatusCode.NotFound, response.Status);
            Assert.Equal(await bob.SendAsync(method, $"/alerts/{Guid.CreateVersion7()}{suffix}"), response);
        }

        Assert.Empty(await ListAsync(bob));
        Assert.Empty(await ListAsync(bob, "?status=dismissed"));
        Assert.Equal(alert.GetRawText(), Assert.Single(await ListAsync(alice)).GetRawText());
    }

    [Fact]
    public async Task Transactions_from_before_the_feature_are_reviewed_without_asking()
    {
        var connectionString = await postgres.CreateEmptyDatabaseAsync();
        await using var db = Postgres.CreateContext(connectionString);
        await db.GetService<IMigrator>().MigrateAsync("CategoriesExcludedFromReports");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO users (id, email, password_hash, created_at) VALUES (gen_random_uuid(), 'before@example.com', 'hash', now());
            INSERT INTO accounts (id, user_id, name, type, currency, created_at) SELECT gen_random_uuid(), id, 'Bank', 'bank', 'EUR', now() FROM users;
            INSERT INTO transactions (id, account_id, date, amount, currency, description)
            SELECT gen_random_uuid(), id, '2027-01-01', -10, 'EUR', 'Shop' FROM accounts CROSS JOIN generate_series(1, 2)
            """);

        await db.Database.MigrateAsync();
        await using var api = new TestApi(connectionString);
        api.CreateClient();
        await WaitForReviewsAsync(connectionString);

        Assert.Equal(1, await db.Alerts.CountAsync());
    }

    [Fact]
    public async Task An_account_with_a_pending_review_can_be_deleted()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        var paths = await CreateDuplicateAsync(alice, account);
        await WaitForReviewsAsync(connectionString);
        // Holds the lock of the review, so that it stays pending.
        await using (await Postgres.BlockAsync(connectionString, $"SELECT pg_advisory_xact_lock(hashtextextended('{account[10..]}', 0))"))
        {
            foreach (var path in paths)
            {
                Assert.Equal(HttpStatusCode.NoContent, (await alice.SendAsync("DELETE", path)).Status);
            }

            Assert.Empty(await ListAsync(alice));
            Assert.Equal(HttpStatusCode.NoContent, (await alice.SendAsync("DELETE", account)).Status);
        }

        await WaitForReviewsAsync(connectionString);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_interrupted_review_is_done_afterwards(bool restartApi)
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        var api = new TestApi(connectionString);
        try
        {
            using var alice = await api.SignInAsAsync("alice@example.com");
            var token = await api.GetTokenAsync("alice@example.com");
            var account = await alice.CreateAccountAsync();
            await using (await Postgres.BlockAsync(connectionString, "LOCK TABLE alerts IN SHARE MODE"))
            {
                await CreateDuplicateAsync(alice, account);
                await Postgres.WaitForBlockedAsync(connectionString, 1);
                if (restartApi)
                {
                    await api.DisposeAsync();
                    api = new TestApi(connectionString);
                }
                else
                {
                    await RunAsync(connectionString, """
                        SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'
                        """);
                }
            }

            using var after = api.ClientWith(token);
            await WaitForReviewsAsync(connectionString);
            Assert.Single(await ListAsync(after));
        }
        finally
        {
            await api.DisposeAsync();
        }
    }

    [Fact]
    public async Task Simultaneous_changes_in_two_instances_end_with_the_right_alerts()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        await using var second = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        using var fromSecond = second.ClientWith(await api.GetTokenAsync("alice@example.com"));
        var account = await alice.CreateAccountAsync();

        // Twenty merchants with four charges each. Meanwhile, half of the charges are deleted or corrected.
        await Task.WhenAll(Enumerable.Range(0, 80).Select(async number =>
        {
            var client = number % 2 == 0 ? alice : fromSecond;
            var merchant = $"Shop {(char)('a' + (number % 20))}";
            var path = await client.CreateTransactionAsync(account, Json($"2027-01-0{1 + (number / 20)}", "-10", merchant));
            if (number % 4 == 0)
            {
                Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync("DELETE", path)).Status);
            }
            else if (number % 4 == 1)
            {
                Assert.Equal(HttpStatusCode.OK, (await client.SendAsync("PUT", path, Json("2027-01-02", "-10", merchant))).Status);
            }
        }));
        await WaitForReviewsAsync(connectionString);

        await using var db = Postgres.CreateContext(connectionString);
        var charges = await db.Transactions
            .Select(transaction => new Charge(transaction.Id, transaction.Date, transaction.Amount, transaction.Description)).ToListAsync();
        var expected = AnomalyDetector.Detect(charges);
        Assert.NotEmpty(expected);
        var alerts = await db.Alerts.AsNoTracking().ToListAsync();
        Assert.Equal(expected.OrderBy(anomaly => anomaly.ChargeId), alerts.Select(alert => alert.Anomaly).OrderBy(anomaly => anomaly.ChargeId));
        Assert.DoesNotContain(api.Logs.Concat(second.Logs), line => line.Contains("unexpected error", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Dismissing_and_importing_do_not_wait_for_a_review_in_progress()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        await CreateDuplicateAsync(alice, account);
        await WaitForReviewsAsync(connectionString);
        var id = Id(Assert.Single(await ListAsync(alice)));
        var blocked = await alice.CreateTransactionAsync(account, Json("2027-03-01", "-5", "Bakery"));
        await WaitForReviewsAsync(connectionString);

        // The review stops when it is about to save the new duplicate.
        await using (await Postgres.BlockAsync(connectionString, $"SELECT id FROM transactions WHERE id = '{blocked[^36..]}' FOR UPDATE"))
        {
            await alice.CreateTransactionAsync(account, Json("2027-03-01", "-5", "Bakery"));
            await Postgres.WaitForBlockedAsync(connectionString, 1);

            Assert.Equal(HttpStatusCode.OK, (await alice.SendAsync("PUT", $"/alerts/{id}/dismissal")).Status);
            await ImportAsync(alice, account, "Date,Text,Amount\n2027-05-01,Museum,-3\n2027-05-01,Museum,-3\n");
        }

        await WaitForReviewsAsync(connectionString);
        Assert.Equal(id, Id(Assert.Single(await ListAsync(alice, "?status=dismissed"))));
        Assert.Equal(2, (await ListAsync(alice)).Count);
    }

    // Deleting a transaction locks it before its alerts: the opposite order in a review could deadlock with it.
    [Fact]
    public async Task A_review_locks_the_transactions_before_the_alerts()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        var gym = await CreateDuplicateAsync(alice, account, "Gym");
        var bakery = await alice.CreateTransactionAsync(account, Json("2027-03-01", "-5", "Bakery"));
        await WaitForReviewsAsync(connectionString);
        var obsolete = Id(Assert.Single(await ListAsync(alice)));
        var cinema = await alice.CreateTransactionAsync(account, Json("2027-02-01", "-8", "Cinema"));
        await alice.CreateTransactionAsync(account, Json("2027-02-02", "-8", "Cinema"));
        await WaitForReviewsAsync(connectionString);
        var reordered = Id((await ListAsync(alice))[0]);
        // Directly, so that a single review has an alert to delete, another one to reorder and another one to add.
        await RunAsync(connectionString, $"""
            UPDATE transactions SET amount = -77 WHERE id = '{gym[0][^36..]}';
            UPDATE transactions SET date = '2027-02-03' WHERE id = '{cinema[^36..]}'
            """);

        await using (await Postgres.BlockAsync(connectionString, $"SELECT id FROM transactions WHERE id = '{bakery[^36..]}' FOR UPDATE"))
        {
            await alice.CreateTransactionAsync(account, Json("2027-03-01", "-5", "Bakery"));
            await Postgres.WaitForBlockedAsync(connectionString, 1);

            await RunAsync(connectionString, $"BEGIN; SELECT id FROM alerts WHERE id IN ('{obsolete}', '{reordered}') FOR UPDATE NOWAIT; ROLLBACK");
        }

        await WaitForReviewsAsync(connectionString);
        var alerts = await ListAsync(alice);
        Assert.Equal(["Bakery", "Cinema"], alerts.Select(alert => alert.GetProperty("transactions")[0].GetProperty("description").GetString()));
        Assert.Equal(reordered, Id(alerts[1]));
        Assert.Equal("2027-02-03 -8.00 EUR Cinema", Describe(alerts[1])[1]);
    }

    [Fact]
    public async Task An_account_with_a_temporary_error_goes_after_the_others()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var (broken, healthy) = (await alice.CreateAccountAsync(), await alice.CreateAccountAsync());
        // Out of memory: worth retrying soon, but it can happen every time with the same account.
        await RunAsync(connectionString, $"""
            CREATE FUNCTION fail() RETURNS trigger LANGUAGE plpgsql AS 'BEGIN RAISE EXCEPTION ''broken'' USING ERRCODE = ''53200''; END';
            CREATE TRIGGER fail BEFORE INSERT ON alerts FOR EACH ROW WHEN (NEW.account_id = '{broken[10..]}') EXECUTE FUNCTION fail()
            """);

        await CreateDuplicateAsync(alice, broken);
        await CreateDuplicateAsync(alice, healthy);
        for (var clock = Stopwatch.StartNew(); (await ListAsync(alice)).Count == 0 && clock.Elapsed < TimeSpan.FromSeconds(20);)
        {
            await Task.Delay(100);
        }

        Assert.Equal(healthy[10..], Assert.Single(await ListAsync(alice)).GetProperty("accountId").GetString());
        await RunAsync(connectionString, "DROP TRIGGER fail ON alerts");
        await WaitForReviewsAsync(connectionString);
        Assert.Equal(2, (await ListAsync(alice)).Count);
    }

    [Fact]
    public async Task An_account_that_fails_does_not_stop_the_others_and_is_retried()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var (broken, healthy) = (await alice.CreateAccountAsync(), await alice.CreateAccountAsync());
        await RunAsync(connectionString, $"""
            CREATE FUNCTION fail() RETURNS trigger LANGUAGE plpgsql AS 'BEGIN RAISE EXCEPTION ''broken''; END';
            CREATE TRIGGER fail BEFORE INSERT ON alerts FOR EACH ROW WHEN (NEW.account_id = '{broken[10..]}') EXECUTE FUNCTION fail()
            """);

        await CreateDuplicateAsync(alice, broken);
        await WaitForReviewsAsync(connectionString);
        await CreateDuplicateAsync(alice, healthy);
        await ImportAsync(alice, broken, "Date,Text,Amount\n2027-05-01,Museum,-3\n");
        await WaitForReviewsAsync(connectionString);
        Assert.Equal(healthy[10..], Assert.Single(await ListAsync(alice)).GetProperty("accountId").GetString());
        Assert.Contains(api.Logs, line => line.Contains("failed with an unexpected error", StringComparison.Ordinal));

        await RunAsync(connectionString, "DROP TRIGGER fail ON alerts");
        api.Clock.Advance(TimeSpan.FromHours(1));
        await WaitForReviewsAsync(connectionString, includeFailed: true);
        Assert.Equal(2, (await ListAsync(alice)).Count);
    }

    [Theory]
    [InlineData("number % 400", "round((random() * 100 + 1)::numeric, 2)")]
    // The worst case: the same charge over and over.
    [InlineData("0", "10")]
    public async Task Fifty_thousand_transactions_are_reviewed_in_a_reasonable_time(string merchant, string amount)
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        await RunAsync(connectionString, $"""
            INSERT INTO transactions (id, account_id, date, amount, currency, description)
            SELECT gen_random_uuid(), '{account[10..]}', date '2020-01-01' + number % 2500, -{amount}, 'EUR',
                'Shop ' || translate(({merchant})::text, '0123456789', 'abcdefghij')
            FROM generate_series(1, 50000) AS number
            """);

        var clock = Stopwatch.StartNew();
        await CreateDuplicateAsync(alice, account, "Bakery", "2027-01-01");
        await WaitForReviewsAsync(connectionString);

        output.WriteLine($"Review of 50,000 transactions: {clock.ElapsedMilliseconds} ms");
        Assert.Contains(await ListAsync(alice), alert => Describe(alert)[0].EndsWith("Bakery", StringComparison.Ordinal));
        // The goal is 10 seconds on the development machine: the margin is for slower ones.
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(25), $"It took {clock.Elapsed}.");
    }

    [Fact]
    public async Task Logs_do_not_include_amounts_or_descriptions()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        // Values unique to this test: the PostgreSQL logs are shared with the others.
        var paths = await CreateDuplicateAsync(alice, await alice.CreateAccountAsync(), "PrivateMerchant", amount: "-5432198.76");
        await WaitForReviewsAsync(connectionString);
        var alert = Assert.Single(await ListAsync(alice));
        Assert.Contains("5432198.76 EUR PrivateMerchant", Describe(alert)[0]);
        await alice.ReadAsync($"/alerts/{Id(alert)}");
        await alice.SendAsync("PUT", $"/alerts/{Id(alert)}/dismissal");
        await alice.SendAsync("DELETE", $"/alerts/{Id(alert)}/dismissal");
        // A review that fails.
        await RunAsync(connectionString, """
            CREATE FUNCTION fail() RETURNS trigger LANGUAGE plpgsql AS 'BEGIN RAISE EXCEPTION ''broken''; END';
            CREATE TRIGGER fail BEFORE DELETE ON alerts FOR EACH ROW EXECUTE FUNCTION fail()
            """);
        await alice.SendAsync("PUT", paths[1], Json("2027-01-01", "-5432198.77", "PrivateMerchant"));
        await WaitForReviewsAsync(connectionString);

        var logs = string.Join('\n', api.Logs) + await postgres.GetLogsAsync();

        Assert.Contains("failed with an unexpected error", logs);
        Assert.DoesNotContain("PrivateMerchant", logs, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("5432198", logs);
    }

    private static string Json(string date, string amount, string description) =>
        $$"""{"date":"{{date}}","amount":{{amount}},"description":"{{description}}"}""";

    private static string Id(JsonElement alert) => alert.GetProperty("id").GetString()!;

    private static string[] Describe(JsonElement alert) =>
        [.. alert.GetProperty("transactions").EnumerateArray().Select(transaction =>
            $"{transaction.GetProperty("date")} {transaction.GetProperty("amount").GetRawText()} {transaction.GetProperty("currency")} {transaction.GetProperty("description")}")];

    private static async Task<List<JsonElement>> ListAsync(HttpClient client, string filter = "") =>
        [.. (await client.ReadAsync($"/alerts{filter}")).GetProperty("alerts").EnumerateArray()];

    private static async Task<string[]> CreateDuplicateAsync(
        HttpClient client, string account, string merchant = "Shop", string date = "2027-01-01", string amount = "-10") =>
        [
            await client.CreateTransactionAsync(account, Json(date, amount, merchant)),
            await client.CreateTransactionAsync(account, Json(date, amount, merchant)),
        ];

    private static async Task ImportAsync(HttpClient client, string account, string csv)
    {
        using var form = new MultipartFormDataContent();
        foreach (var (field, value) in new[]
        {
            ("dateColumn", "Date"), ("descriptionColumn", "Text"), ("amountColumn", "Amount"),
            ("dateFormat", "YYYY-MM-DD"), ("delimiter", "comma"), ("decimalSeparator", "dot"),
        })
        {
            form.Add(new StringContent(value), field);
        }

        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "file", "statement.csv");
        using var response = await client.PostAsync($"{account}/imports", form);
        response.EnsureSuccessStatusCode();
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString();
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(15); await Task.Delay(50))
        {
            var status = (await client.ReadAsync($"{account}/imports/{id}")).GetProperty("status").GetString();
            if (status != "pending")
            {
                Assert.Equal("completed", status);
                return;
            }
        }

        throw new TimeoutException("The import is still pending.");
    }

    /// <summary>A pending review is deleted in the same database transaction that saves its alerts.</summary>
    private static async Task WaitForReviewsAsync(string connectionString, bool includeFailed = false)
    {
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(40); await Task.Delay(50))
        {
            if (await dataSource.CreateCommand($"SELECT count(*) FROM pending_reviews WHERE retry_at IS NULL OR {includeFailed}")
                .ExecuteScalarAsync() is 0L)
            {
                return;
            }
        }

        throw new TimeoutException("There are still pending reviews.");
    }

    private static async Task RunAsync(string connectionString, string sql)
    {
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        await dataSource.CreateCommand(sql).ExecuteNonQueryAsync();
    }
}
