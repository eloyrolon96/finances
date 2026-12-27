using System.Net;
using System.Text.Json;

namespace Finances.IntegrationTests;

[Collection(PostgresCollection.Name)]
public class AccountsTests(Postgres postgres)
{
    [Theory]
    [InlineData("bank", "EUR")]
    [InlineData("card", "USD")]
    [InlineData("cash", "DKK")]
    public async Task A_created_account_appears_in_the_list(string type, string currency)
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");

        var path = await alice.CreateAccountAsync("My account ñ €", type, currency);

        var listed = Assert.Single((await alice.ReadAsync("/accounts")).EnumerateArray());
        foreach (var account in new[] { listed, await alice.ReadAsync(path) })
        {
            Assert.EndsWith(account.GetProperty("id").GetString()!, path);
            Assert.Equal("My account ñ €", account.GetProperty("name").GetString());
            Assert.Equal(type, account.GetProperty("type").GetString());
            Assert.Equal(currency, account.GetProperty("currency").GetString());
        }
    }

    [Fact]
    public async Task Renaming_changes_only_the_name()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var path = await alice.CreateAccountAsync("Old");
        var other = await alice.CreateAccountAsync("Other");

        var (status, _) = await alice.SendAsync("PUT", path, """{"name":"New","type":"card","currency":"USD"}""");

        Assert.Equal(HttpStatusCode.OK, status);
        var account = await alice.ReadAsync(path);
        Assert.Equal("New", account.GetProperty("name").GetString());
        Assert.Equal("bank", account.GetProperty("type").GetString());
        Assert.Equal("EUR", account.GetProperty("currency").GetString());
        Assert.Equal("Other", (await alice.ReadAsync(other)).GetProperty("name").GetString());
    }

    [Fact]
    public async Task Deleting_an_empty_account_removes_it_and_leaves_the_others()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var path = await alice.CreateAccountAsync("Extra");
        await alice.CreateAccountAsync("Kept");

        Assert.Equal(HttpStatusCode.NoContent, (await alice.SendAsync("DELETE", path)).Status);

        Assert.Equal(HttpStatusCode.NotFound, (await alice.SendAsync("GET", path)).Status);
        var kept = Assert.Single((await alice.ReadAsync("/accounts")).EnumerateArray());
        Assert.Equal("Kept", kept.GetProperty("name").GetString());
    }

    [Theory]
    [InlineData("""{"name":" ","type":"bank","currency":"EUR"}""", "name")]
    [InlineData("""{"name":"a\u0000b","type":"bank","currency":"EUR"}""", "name")]
    [InlineData("""{"name":"Bank","type":"other","currency":"EUR"}""", "type")]
    [InlineData("""{"name":"Bank","type":"bank","currency":"ARS"}""", "currency")]
    [InlineData("""{"name":"\ud800","type":"bank","currency":"EUR"}""", "name")]
    [InlineData("""{"name":1,"type":{"a":[1]},"currency":[2]}""", "name", "type", "currency")]
    [InlineData("{}", "name", "type", "currency")]
    public async Task An_invalid_account_returns_400_and_is_not_created(string json, params string[] fields)
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");

        var (status, body) = await alice.SendAsync("POST", "/accounts", json);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal(fields, Requests.FailedFields(body));
        Assert.Empty((await alice.ReadAsync("/accounts")).EnumerateArray());
    }

    [Fact]
    public async Task A_name_over_100_characters_is_rejected_on_create_and_rename()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var path = await alice.CreateAccountAsync(new string('x', 100));
        var json = JsonSerializer.Serialize(new { name = new string('y', 101), type = "bank", currency = "EUR" });

        foreach (var (status, body) in new[] { await alice.SendAsync("POST", "/accounts", json), await alice.SendAsync("PUT", path, json) })
        {
            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.Equal(["name"], Requests.FailedFields(body));
        }

        var single = Assert.Single((await alice.ReadAsync("/accounts")).EnumerateArray());
        Assert.Equal(new string('x', 100), single.GetProperty("name").GetString());
    }

    [Fact]
    public async Task An_account_with_transactions_is_not_deleted()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var account = await alice.CreateAccountAsync();
        var transaction = await alice.CreateTransactionAsync(account);

        Assert.Equal(HttpStatusCode.Conflict, (await alice.SendAsync("DELETE", account)).Status);
        Assert.Equal(HttpStatusCode.OK, (await alice.SendAsync("GET", transaction)).Status);

        Assert.Equal(HttpStatusCode.NoContent, (await alice.SendAsync("DELETE", transaction)).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await alice.SendAsync("DELETE", account)).Status);
    }

    [Fact]
    public async Task Deleting_an_account_while_a_transaction_is_added_never_loses_it()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");

        for (var attempt = 0; attempt < 20; attempt++)
        {
            var account = await alice.CreateAccountAsync();
            var creations = Enumerable.Range(0, 3).Select(_ => alice.SendAsync("POST", $"{account}/transactions", Requests.ValidTransaction)).ToList();
            var deletion = await alice.SendAsync("DELETE", account);
            var saved = (await Task.WhenAll(creations)).Count(creation => creation.Status == HttpStatusCode.Created);

            if (deletion.Status == HttpStatusCode.NoContent)
            {
                Assert.Equal(0, saved);
                Assert.All(creations, creation => Assert.Equal(HttpStatusCode.NotFound, creation.Result.Status));
            }
            else
            {
                Assert.Equal(HttpStatusCode.Conflict, deletion.Status);
                Assert.Equal(3, saved);
                Assert.Equal(3, (await alice.ReadAsync($"{account}/transactions")).GetProperty("transactions").GetArrayLength());
            }
        }
    }

    [Fact]
    public async Task Data_of_others_looks_nonexistent_and_does_not_change()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        using var bob = await api.SignInAsAsync("bob@example.com");
        var aliceAccount = await alice.CreateAccountAsync("Of Alice");
        var aliceEmptyAccount = await alice.CreateAccountAsync("Empty, of Alice");
        var aliceTransaction = await alice.CreateTransactionAsync(aliceAccount);
        var bobAccount = await bob.CreateAccountAsync("Of Bob");
        var transactionId = aliceTransaction[(aliceTransaction.LastIndexOf('/') + 1)..];
        var missing = $"/accounts/{Guid.CreateVersion7()}";
        var before = await SnapshotAsync();

        (string Method, string NotOwned, string Missing, string? Json)[] operations =
        [
            ("GET", aliceAccount, missing, null),
            ("PUT", aliceAccount, missing, """{"name":"Taken"}"""),
            ("DELETE", aliceAccount, missing, null),
            ("DELETE", aliceEmptyAccount, missing, null),
            ("GET", $"{aliceAccount}/transactions", $"{missing}/transactions", null),
            ("POST", $"{aliceAccount}/transactions", $"{missing}/transactions", Requests.ValidTransaction),
            .. new[] { ("GET", (string?)null), ("PUT", Requests.ValidTransaction.Replace("Purchase", "Taken")), ("DELETE", null) }
                .SelectMany(operation => new[] { aliceTransaction, $"{bobAccount}/transactions/{transactionId}" }
                    .Select(notOwned => (operation.Item1, notOwned, $"{bobAccount}/transactions/{Guid.CreateVersion7()}", operation.Item2))),
        ];

        foreach (var (method, notOwned, nonexistent, json) in operations)
        {
            var response = await bob.SendAsync(method, notOwned, json);
            Assert.True(response.Status == HttpStatusCode.NotFound, $"{method} {notOwned} returned {response.Status}");
            Assert.Equal(await bob.SendAsync(method, nonexistent, json), response);
        }

        Assert.Equal(before, await SnapshotAsync());
        Assert.Equal("Of Bob", Assert.Single((await bob.ReadAsync("/accounts")).EnumerateArray()).GetProperty("name").GetString());
        Assert.Empty((await bob.ReadAsync($"{bobAccount}/transactions")).GetProperty("transactions").EnumerateArray());

        async Task<string> SnapshotAsync() =>
            (await alice.ReadAsync("/accounts")).GetRawText() + (await alice.ReadAsync($"{aliceAccount}/transactions")).GetRawText();
    }

    private async Task<TestApi> CreateApiAsync() => new(await postgres.CreateMigratedDatabaseAsync());
}
