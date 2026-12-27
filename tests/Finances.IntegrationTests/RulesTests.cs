using System.Net;
using System.Text.Json;

namespace Finances.IntegrationTests;

[Collection(PostgresCollection.Name)]
public class RulesTests(Postgres postgres)
{
    [Fact]
    public async Task Rules_are_created_changed_and_deleted()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var (health, travel) = (await alice.CategoryIdAsync("Health"), await alice.CategoryIdAsync("Travel"));

        var path = await alice.CreateRuleAsync("  Pharmacy ", health);
        AssertRule("Pharmacy", health, Assert.Single((await alice.ReadAsync("/rules")).EnumerateArray()));

        Assert.Equal(HttpStatusCode.OK, (await alice.SendAsync("PUT", path, Requests.Rule("PHARMACY", travel))).Status);
        AssertRule("PHARMACY", travel, await alice.ReadAsync(path));

        Assert.Equal(HttpStatusCode.NoContent, (await alice.SendAsync("DELETE", path)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await alice.SendAsync("GET", path)).Status);
        Assert.Empty((await alice.ReadAsync("/rules")).EnumerateArray());
    }

    [Fact]
    public async Task Renaming_a_category_keeps_its_rules_and_deleting_it_deletes_them()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var health = await alice.CategoryAsync("Health");
        var rule = await alice.CreateRuleAsync("pharmacy", await alice.CategoryIdAsync("Health"));
        var other = await alice.CreateRuleAsync("train", await alice.CategoryIdAsync("Travel"));

        await alice.SendAsync("PUT", health, """{"name":"Wellbeing"}""");
        AssertRule("pharmacy", await alice.CategoryIdAsync("Wellbeing"), await alice.ReadAsync(rule));

        Assert.Equal(HttpStatusCode.NoContent, (await alice.SendAsync("DELETE", health)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await alice.SendAsync("GET", rule)).Status);
        Assert.Equal(HttpStatusCode.OK, (await alice.SendAsync("GET", other)).Status);
    }

    [Fact]
    public async Task Invalid_data_returns_400_with_the_field_and_saves_nothing()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        using var bob = await api.SignInAsAsync("bob@example.com");
        var own = await alice.CategoryIdAsync("Health");
        var path = await alice.CreateRuleAsync("pharmacy", own);
        var before = (await alice.ReadAsync("/rules")).GetRawText();
        var responses = new List<string>();

        foreach (var (json, field) in new[]
        {
            (Requests.Rule("  ", own), "text"),
            (Requests.Rule(new string('x', 201), own), "text"),
            ($$"""{"categoryId":"{{own}}"}""", "text"),
            ("""{"text":"x"}""", "categoryId"),
            (Requests.Rule("x", "not an id"), "categoryId"),
            (Requests.Rule("x", Guid.CreateVersion7().ToString()), "categoryId"),
            (Requests.Rule("x", await bob.CategoryIdAsync("Health")), "categoryId"),
        })
        {
            foreach (var (status, body) in new[] { await alice.SendAsync("POST", "/rules", json), await alice.SendAsync("PUT", path, json) })
            {
                Assert.Equal(HttpStatusCode.BadRequest, status);
                Assert.Equal([field], Requests.FailedFields(body));
                responses.Add(body);
            }
        }

        // The category of another person looks the same as one that does not exist.
        Assert.Equal(responses[^4..^2], responses[^2..]);
        Assert.Equal(before, (await alice.ReadAsync("/rules")).GetRawText());
    }

    [Fact]
    public async Task A_repeated_text_returns_409_even_with_simultaneous_requests()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        using var bob = await api.SignInAsAsync("bob@example.com");
        var health = await alice.CategoryIdAsync("Health");

        // All of them are stopped halfway before any can save.
        Task<HttpStatusCode[]> requests;
        await using (await Postgres.BlockAsync(connectionString, "SELECT id FROM users FOR UPDATE"))
        {
            requests = Task.WhenAll(Enumerable.Range(0, 8)
                .Select(async number => (await alice.SendAsync("POST", "/rules", Requests.Rule(number % 2 == 0 ? "café" : "CAFÉ", health))).Status));
            await Postgres.WaitForBlockedAsync(connectionString, 8);
        }

        var statuses = await requests;
        Assert.Single(statuses, HttpStatusCode.Created);
        Assert.Equal(7, statuses.Count(status => status == HttpStatusCode.Conflict));

        var other = await alice.CreateRuleAsync("cafe", health);
        Assert.Equal(HttpStatusCode.Conflict, (await alice.SendAsync("PUT", other, Requests.Rule("Café", health))).Status);
        Assert.Equal("cafe", (await alice.ReadAsync(other)).GetProperty("text").GetString());
        await bob.CreateRuleAsync("café", await bob.CategoryIdAsync("Health"));
    }

    [Fact]
    public async Task There_are_at_most_500_rules_even_with_simultaneous_requests()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var health = await alice.CategoryIdAsync("Health");

        var statuses = await Task.WhenAll(Enumerable.Range(0, 503)
            .Select(async number => (await alice.SendAsync("POST", "/rules", Requests.Rule($"text {number}", health))).Status));

        Assert.Equal(500, statuses.Count(status => status == HttpStatusCode.Created));
        Assert.Equal(3, statuses.Count(status => status == HttpStatusCode.Conflict));
    }

    private static void AssertRule(string text, string categoryId, JsonElement rule) =>
        Assert.Equal((text, categoryId), (rule.GetProperty("text").GetString(), rule.GetProperty("categoryId").GetString()));

    private async Task<TestApi> CreateApiAsync() => new(await postgres.CreateMigratedDatabaseAsync());
}
