using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Npgsql;

namespace Finances.IntegrationTests;

/// <summary>How transactions get their category: by hand, when importing and by applying the rules.</summary>
[Collection(PostgresCollection.Name)]
public class CategorizationTests(Postgres postgres)
{
    [Fact]
    public async Task A_category_is_assigned_changed_and_removed_without_touching_the_rest()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        var path = await alice.CreateTransactionAsync(account);
        var original = await alice.ReadAsync(path);
        Assert.Equal(JsonValueKind.Null, original.GetProperty("categoryId").ValueKind);

        foreach (var category in new[] { await alice.CategoryIdAsync("Health"), await alice.CategoryIdAsync("Travel"), null })
        {
            var (status, body) = await alice.SendAsync("PUT", $"{path}/category", Assign(category));

            Assert.Equal(HttpStatusCode.OK, status);
            var listed = Assert.Single((await alice.ReadAsync($"{account}/transactions")).GetProperty("transactions").EnumerateArray());
            foreach (var shown in new[] { JsonDocument.Parse(body).RootElement, await alice.ReadAsync(path), listed })
            {
                Assert.Equal(category, shown.GetProperty("categoryId").GetString());
                foreach (var field in new[] { "id", "date", "amount", "currency", "description" })
                {
                    Assert.Equal(original.GetProperty(field).GetRawText(), shown.GetProperty(field).GetRawText());
                }
            }
        }
    }

    [Fact]
    public async Task Correcting_a_transaction_keeps_its_category_and_does_not_apply_the_rules()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        var (health, travel) = (await alice.CategoryIdAsync("Health"), await alice.CategoryIdAsync("Travel"));
        var categorized = await alice.CreateTransactionAsync(account, Transaction("Pharmacy", health));
        var uncategorized = await alice.CreateTransactionAsync(account, Transaction("Other"));
        await alice.CreateRuleAsync("train", travel);

        foreach (var path in new[] { categorized, uncategorized })
        {
            Assert.Equal(HttpStatusCode.OK, (await alice.SendAsync("PUT", path, Transaction("Train"))).Status);
        }

        Assert.Equal(health, await CategoryOfAsync(alice, categorized));
        Assert.Null(await CategoryOfAsync(alice, uncategorized));
    }

    [Fact]
    public async Task A_transaction_entered_by_hand_gets_the_category_of_the_rule_unless_it_gives_one()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        var (health, travel) = (await alice.CategoryIdAsync("Health"), await alice.CategoryIdAsync("Travel"));
        await alice.CreateRuleAsync("train", travel);

        var (status, body) = await alice.SendAsync("POST", $"{account}/transactions", Transaction("TRAIN to work"));
        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(travel, JsonDocument.Parse(body).RootElement.GetProperty("categoryId").GetString());
        Assert.Equal(travel, await CategoryOfAsync(alice, await alice.CreateTransactionAsync(
            account, """{"date":"2027-01-15","amount":-1,"description":"Train","categoryId":null}""")));
        Assert.Equal(health, await CategoryOfAsync(alice, await alice.CreateTransactionAsync(account, Transaction("Train", health))));
        Assert.Null(await CategoryOfAsync(alice, await alice.CreateTransactionAsync(account, Transaction("Rent"))));
    }

    [Fact]
    public async Task An_unknown_category_returns_400_and_changes_nothing()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        using var bob = await api.SignInAsAsync("bob@example.com");
        var account = await alice.CreateAccountAsync();
        var path = await alice.CreateTransactionAsync(account, Transaction("x", await alice.CategoryIdAsync("Health")));
        var before = (await alice.ReadAsync($"{account}/transactions")).GetRawText();
        var bodies = new List<(string, string, string)>();

        foreach (var unknown in new[] { Guid.CreateVersion7().ToString(), await bob.CategoryIdAsync("Health"), "x" })
        {
            var create = await alice.SendAsync("POST", $"{account}/transactions", Transaction("x", unknown));
            var assign = await alice.SendAsync("PUT", $"{path}/category", Assign(unknown));
            var filter = await alice.SendAsync("GET", $"{account}/transactions?category={unknown}");
            Assert.All([create, assign, filter], response => Assert.Equal(HttpStatusCode.BadRequest, response.Status));
            Assert.Equal(["categoryId"], Requests.FailedFields(create.Body));
            Assert.Equal(["categoryId"], Requests.FailedFields(assign.Body));
            Assert.Equal(["category"], Requests.FailedFields(filter.Body));
            bodies.Add((create.Body, assign.Body, filter.Body));
        }

        Assert.Equal(bodies[0], bodies[1]);
        // The last one is incomplete Unicode.
        foreach (var json in new[] { "{}", """{"categoryId":5}""", """{"categoryId":"\ud800"}""" })
        {
            var (status, body) = await alice.SendAsync("PUT", $"{path}/category", json);
            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.Equal(["categoryId"], Requests.FailedFields(body));
        }

        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await alice.SendAsync("POST", $"{account}/transactions", """{"date":"2027-01-15","amount":-1,"description":"x","categoryId":5}""")).Status);
        Assert.Equal(before, (await alice.ReadAsync($"{account}/transactions")).GetRawText());
    }

    [Fact]
    public async Task The_list_can_be_filtered_by_category_with_the_period_and_the_pages()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        var health = await alice.CategoryIdAsync("Health");
        foreach (var (date, description, category) in new[]
        {
            ("2027-01-01", "a", health), ("2027-01-02", "b", null), ("2027-01-03", "c", health),
            ("2027-01-04", "d", await alice.CategoryIdAsync("Travel")), ("2027-01-05", "e", health), ("2027-01-06", "f", null),
        })
        {
            await alice.CreateTransactionAsync(account, Transaction(description, category, date));
        }

        Assert.Equal("eca", await ListAsync($"category={health}"));
        Assert.Equal("fb", await ListAsync("category=none"));
        Assert.Equal("ca", await ListAsync($"category={health}&to=2027-01-04"));
        Assert.Equal("f", await ListAsync("category=none&from=2027-01-03"));
        Assert.Equal("ec", await ListAsync($"category={health}&pageSize=2"));
        Assert.Equal("a", await ListAsync($"category={health}&pageSize=2&page=2"));
        Assert.Equal("", await ListAsync($"category={await alice.CategoryIdAsync("Other")}"));

        async Task<string> ListAsync(string filter) => string.Concat(
            (await alice.ReadAsync($"{account}/transactions?{filter}")).GetProperty("transactions").EnumerateArray()
                .Select(transaction => transaction.GetProperty("description").GetString()));
    }

    [Fact]
    public async Task Renaming_a_category_keeps_its_transactions()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var health = await alice.CategoryIdAsync("Health");
        var path = await alice.CreateTransactionAsync(await alice.CreateAccountAsync(), Transaction("Pharmacy", health));

        Assert.Equal(HttpStatusCode.OK, (await alice.SendAsync("PUT", $"/categories/{health}", """{"name":"Wellbeing"}""")).Status);

        Assert.Equal(await alice.CategoryIdAsync("Wellbeing"), await CategoryOfAsync(alice, path));
    }

    [Fact]
    public async Task Deleting_a_category_leaves_its_transactions_without_one()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        var (health, travel) = (await alice.CategoryIdAsync("Health"), await alice.CategoryIdAsync("Travel"));
        var affected = await alice.CreateTransactionAsync(account, Transaction("Pharmacy", health));
        var other = await alice.CreateTransactionAsync(account, Transaction("Train", travel));

        Assert.Equal(HttpStatusCode.NoContent, (await alice.SendAsync("DELETE", $"/categories/{health}")).Status);

        Assert.Null(await CategoryOfAsync(alice, affected));
        Assert.Equal("Pharmacy", (await alice.ReadAsync(affected)).GetProperty("description").GetString());
        Assert.Equal(travel, await CategoryOfAsync(alice, other));
    }

    [Fact]
    public async Task An_import_applies_the_rules_and_importing_again_keeps_the_categories()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        using var bob = await api.SignInAsAsync("bob@example.com");
        var account = await alice.CreateAccountAsync();
        var (health, travel, other) = (
            await alice.CategoryIdAsync("Health"), await alice.CategoryIdAsync("Travel"), await alice.CategoryIdAsync("Other"));
        await alice.CreateRuleAsync("station", health);
        await alice.CreateRuleAsync("station train", travel);
        await bob.CreateRuleAsync("rent", await bob.CategoryIdAsync("Housing"));
        const string csv = "Date,Text,Amount\n2027-01-03,STATION TRAIN 5,-1\n2027-01-02,Station shop,-2\n2027-01-01,Rent,-3\n";

        await ImportAsync(alice, account, csv);
        await AssertCategoriesAsync([travel, health, null], alice, account);

        // Neither the person's changes nor the current rules matter: the rows are already there.
        var first = (await alice.ReadAsync($"{account}/transactions")).GetProperty("transactions")[0].GetProperty("id").GetString();
        await alice.SendAsync("PUT", $"{account}/transactions/{first}/category", Assign(other));
        await alice.CreateRuleAsync("rent", travel);
        await ImportAsync(alice, account, csv);
        await AssertCategoriesAsync([other, health, null], alice, account);
    }

    [Fact]
    public async Task Rule_changes_do_not_touch_existing_transactions_until_they_are_applied()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        using var bob = await api.SignInAsAsync("bob@example.com");
        var (health, travel) = (await alice.CategoryIdAsync("Health"), await alice.CategoryIdAsync("Travel"));
        var (first, second, notOwned) = (await alice.CreateAccountAsync(), await alice.CreateAccountAsync(), await bob.CreateAccountAsync());
        await alice.CreateTransactionAsync(first, Transaction("Train 1", health, "2027-01-03"));
        await alice.CreateTransactionAsync(first, Transaction("Train 2", null, "2027-01-02"));
        await alice.CreateTransactionAsync(first, Transaction("Rent", null, "2027-01-01"));
        await alice.CreateTransactionAsync(second, Transaction("100% train"));
        await bob.CreateTransactionAsync(notOwned, Transaction("Train"));
        Assert.Equal(0, await ApplyAsync(alice));

        var rule = await alice.CreateRuleAsync("train", health);
        await alice.SendAsync("PUT", rule, Requests.Rule("train", travel));
        await AssertCategoriesAsync([health, null, null], alice, first);

        Assert.Equal(2, await ApplyAsync(alice));
        await AssertCategoriesAsync([health, travel, null], alice, first);
        await AssertCategoriesAsync([travel], alice, second);
        await AssertCategoriesAsync([null], bob, notOwned);
        Assert.Equal(0, await ApplyAsync(alice));

        await alice.SendAsync("DELETE", rule);
        await AssertCategoriesAsync([health, travel, null], alice, first);
    }

    [Fact]
    public async Task Categories_and_rules_of_others_look_nonexistent()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        using var bob = await api.SignInAsAsync("bob@example.com");
        var account = await alice.CreateAccountAsync();
        var transaction = await alice.CreateTransactionAsync(account, Transaction("Train"));
        var category = await alice.CategoryAsync("Travel");
        var rule = await alice.CreateRuleAsync("train", await alice.CategoryIdAsync("Travel"));
        var bobCategory = await bob.CategoryIdAsync("Travel");
        var before = await SnapshotAsync();
        var missing = Guid.CreateVersion7();

        foreach (var (method, notOwned, nonexistent, json) in new[]
        {
            ("GET", category, $"/categories/{missing}", null),
            ("PUT", category, $"/categories/{missing}", """{"name":"Mine"}"""),
            ("DELETE", category, $"/categories/{missing}", null),
            ("GET", rule, $"/rules/{missing}", null),
            ("PUT", rule, $"/rules/{missing}", Requests.Rule("mine", bobCategory)),
            ("DELETE", rule, $"/rules/{missing}", null),
            ("PUT", $"{transaction}/category", $"{account}/transactions/{missing}/category", Assign(bobCategory)),
            ("PUT", $"{transaction}/category", $"{account}/transactions/{missing}/category", Assign(null)),
        })
        {
            var response = await bob.SendAsync(method, notOwned, json);
            Assert.Equal(HttpStatusCode.NotFound, response.Status);
            Assert.Equal(await bob.SendAsync(method, nonexistent, json), response);
        }

        await bob.CreateRuleAsync("train", bobCategory);
        Assert.Equal(0, await ApplyAsync(bob));
        Assert.Equal(before, await SnapshotAsync());

        async Task<string> SnapshotAsync() => string.Join('\n', await Task.WhenAll(
            new[] { "/categories", "/rules", $"{account}/transactions" }.Select(async path => (await alice.ReadAsync(path)).GetRawText())));
    }

    [Fact]
    public async Task Logs_do_not_include_category_names_or_rule_texts()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        // Values unique to this test: the PostgreSQL logs are shared with the others.
        const string name = """{"name":"SecretCategory"}""";
        var account = await alice.CreateAccountAsync();
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => alice.SendAsync("POST", "/categories", name)));
        var id = await alice.CategoryIdAsync("SecretCategory");
        Assert.Equal(HttpStatusCode.Conflict, (await alice.SendAsync("PUT", await alice.CategoryAsync("Other"), name)).Status);
        await alice.SendAsync("POST", "/categories", """{"name":"SecretCategory\u0000"}""");
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => alice.SendAsync("POST", "/rules", Requests.Rule("SecretRule", id))));
        await alice.SendAsync("POST", "/rules", Requests.Rule("SecretRule", "SecretCategory"));
        var transaction = await alice.CreateTransactionAsync(account, Transaction("SecretRule purchase"));
        await alice.SendAsync("PUT", $"{transaction}/category", Assign(null));
        await alice.SendAsync("PUT", $"{transaction}/category", Assign("SecretCategory"));
        await ImportAsync(alice, account, "Date,Text,Amount\n2027-01-02,SecretRule,-1\n");
        Assert.Equal(1, await ApplyAsync(alice));
        // Deletions and uses of the category at once.
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => alice.SendAsync("POST", $"{account}/transactions", Transaction("SecretRule", id)))
            .Append(alice.SendAsync("DELETE", $"/categories/{id}")));

        var logs = string.Join('\n', api.Logs) + await postgres.GetLogsAsync();

        Assert.Contains("/rules/apply", logs);
        Assert.DoesNotContain("SecretCategory", logs, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SecretRule", logs, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_category_deleted_while_the_rules_are_used_leaves_nothing_broken(bool import)
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        var travel = await alice.CategoryIdAsync("Travel");
        await alice.CreateTransactionAsync(account, Transaction("Train", null, "2027-01-02"));
        await alice.CreateRuleAsync("train", travel);
        Task work;
        Task<(HttpStatusCode Status, string Body)> deletion;
        // Stops the work once it has read the rules and is about to save.
        await using (await Postgres.BlockAsync(connectionString, "LOCK TABLE transactions IN SHARE MODE"))
        {
            work = import
                ? ImportAsync(alice, account, "Date,Text,Amount\n2027-01-02,Train,-1\n2027-01-03,Train,-1\n")
                : ApplyAsync(alice);
            await Postgres.WaitForBlockedAsync(connectionString, 1);
            deletion = alice.SendAsync("DELETE", $"/categories/{travel}");
            await Postgres.WaitForBlockedAsync(connectionString, 2);
        }

        await work;
        Assert.Equal(HttpStatusCode.NoContent, (await deletion).Status);
        var categories = await CategoriesAsync(alice, account);
        Assert.Equal(import ? 2 : 1, categories.Length);
        Assert.All(categories, Assert.Null);
    }

    // Otherwise the import and the deletion lock the recognized transactions in different orders, and can deadlock.
    [Fact]
    public async Task An_import_holds_the_categories_without_rules_too()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        var health = await alice.CategoryIdAsync("Health");
        await alice.CreateTransactionAsync(account, Transaction("Pharmacy", health, "2027-01-02"));
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        Task import;
        await using (await Postgres.BlockAsync(connectionString, "LOCK TABLE transactions IN SHARE MODE"))
        {
            import = ImportAsync(alice, account, "Date,Text,Amount\n2027-01-02,Pharmacy,-1\n");
            await Postgres.WaitForBlockedAsync(connectionString, 1);

            var error = await Assert.ThrowsAsync<PostgresException>(() => dataSource
                .CreateCommand($"SELECT id FROM categories WHERE id = '{health}' FOR UPDATE NOWAIT").ExecuteScalarAsync());
            Assert.Equal(PostgresErrorCodes.LockNotAvailable, error.SqlState);
        }

        await import;
        await AssertCategoriesAsync([health], alice, account);
    }

    [Fact]
    public async Task Imports_applications_and_deletions_at_once_do_not_fail()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        var csv = "Date,Text,Amount\n" + string.Concat(Enumerable.Range(0, 300).Select(number => $"2027-01-01,Shop {number % 10} {number},-1\n"));
        for (var number = 0; number < 10; number++)
        {
            await alice.CreateCategoryAsync($"Shop {number}");
            await alice.CreateRuleAsync($"shop {number} ", await alice.CategoryIdAsync($"Shop {number}"));
        }

        var paths = await Task.WhenAll(Enumerable.Range(0, 5).Select(number => alice.CategoryAsync($"Shop {number}")));
        var imports = Enumerable.Range(0, 4).Select(_ => ImportAsync(alice, account, csv));
        var applications = Enumerable.Range(0, 6).Select(_ => (Task)ApplyAsync(alice));
        var deletions = paths.Select(async path => Assert.Equal(HttpStatusCode.NoContent, (await alice.SendAsync("DELETE", path)).Status));
        await Task.WhenAll([.. imports, .. applications, .. deletions]);

        await ApplyAsync(alice);
        Assert.Equal(150, await CountAsync("none"));
        Assert.Equal(30, await CountAsync(await alice.CategoryIdAsync("Shop 7")));

        async Task<int> CountAsync(string category)
        {
            var count = 0;
            for (var (page, more) = (1, true); more; page++)
            {
                var response = await alice.ReadAsync($"{account}/transactions?category={category}&pageSize=100&page={page}");
                count += response.GetProperty("transactions").GetArrayLength();
                more = response.GetProperty("hasMore").GetBoolean();
            }

            return count;
        }
    }

    [Fact]
    public async Task Five_hundred_rules_are_applied_to_ten_thousand_transactions_in_a_reasonable_time()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        await dataSource.CreateCommand($"""
            INSERT INTO category_rules (id, user_id, category_id, text, text_key)
            SELECT gen_random_uuid(), user_id, id, 'shop ' || number || '.', 'SHOP ' || number || '.'
            FROM categories CROSS JOIN generate_series(1, 500) AS number WHERE name = 'Shopping';
            INSERT INTO transactions (id, account_id, date, amount, currency, description)
            SELECT gen_random_uuid(), '{account[(account.LastIndexOf('/') + 1)..]}', '2027-01-01', -1, 'EUR', 'Card payment at Shop ' || number || '. Copenhagen'
            FROM generate_series(1, 10000) AS number
            """).ExecuteNonQueryAsync();

        var clock = Stopwatch.StartNew();
        Assert.Equal(500, await ApplyAsync(alice));

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"It took {clock.Elapsed}.");
    }

    private static string Transaction(string description, string? categoryId = null, string date = "2027-01-15") => categoryId is null
        ? JsonSerializer.Serialize(new { date, amount = -1, description })
        : JsonSerializer.Serialize(new { date, amount = -1, description, categoryId });

    private static string Assign(string? categoryId) => JsonSerializer.Serialize(new { categoryId });

    private static async Task<string?> CategoryOfAsync(HttpClient client, string transaction) =>
        (await client.ReadAsync(transaction)).GetProperty("categoryId").GetString();

    /// <summary>The category of each transaction, from newest to oldest.</summary>
    private static async Task<string?[]> CategoriesAsync(HttpClient client, string account) =>
        [.. (await client.ReadAsync($"{account}/transactions?pageSize=100")).GetProperty("transactions").EnumerateArray()
            .Select(transaction => transaction.GetProperty("categoryId").GetString())];

    private static async Task AssertCategoriesAsync(string?[] expected, HttpClient client, string account) =>
        Assert.Equal(expected.AsEnumerable(), await CategoriesAsync(client, account));

    private static async Task<int> ApplyAsync(HttpClient client)
    {
        var (status, body) = await client.SendAsync("POST", "/rules/apply");
        Assert.True(status == HttpStatusCode.OK, $"{status}: {body}");
        return JsonDocument.Parse(body).RootElement.GetProperty("changed").GetInt32();
    }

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
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(30); await Task.Delay(50))
        {
            var import = await client.ReadAsync($"{account}/imports/{id}");
            if (import.GetProperty("status").GetString() != "pending")
            {
                Assert.True(import.GetProperty("status").GetString() == "completed", import.GetRawText());
                return;
            }
        }

        throw new TimeoutException("The import is still pending.");
    }

    private async Task<TestApi> CreateApiAsync() => new(await postgres.CreateMigratedDatabaseAsync());
}
