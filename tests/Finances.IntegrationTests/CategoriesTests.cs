using System.Net;
using System.Text.Json;

namespace Finances.IntegrationTests;

[Collection(PostgresCollection.Name)]
public class CategoriesTests(Postgres postgres)
{
    [Fact]
    public async Task Categories_are_created_renamed_and_deleted()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");

        var path = await alice.CreateCategoryAsync("  Pets  ");
        Assert.Equal("Pets", (await alice.ReadAsync(path)).GetProperty("name").GetString());
        Assert.Equal(14, (await NamesAsync(alice)).Length);

        // Only the case changes: it does not clash with itself.
        Assert.Equal(HttpStatusCode.OK, (await alice.SendAsync("PUT", path, Json("PETS"))).Status);
        Assert.Equal(HttpStatusCode.OK, (await alice.SendAsync("PUT", path, Json("Animals"))).Status);
        Assert.Contains("Animals", await NamesAsync(alice));
        Assert.DoesNotContain("PETS", await NamesAsync(alice));
        await alice.CreateCategoryAsync("Pets");

        Assert.Equal(HttpStatusCode.NoContent, (await alice.SendAsync("DELETE", path)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await alice.SendAsync("GET", path)).Status);
        Assert.DoesNotContain("Animals", await NamesAsync(alice));
    }

    [Fact]
    public async Task A_deleted_initial_category_does_not_come_back()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");

        Assert.Equal(HttpStatusCode.NoContent, (await alice.SendAsync("DELETE", await alice.CategoryAsync("Travel"))).Status);

        using var again = api.ClientWith(await api.GetTokenAsync("alice@example.com"));
        Assert.Equal(12, (await NamesAsync(again)).Length);
        Assert.DoesNotContain("Travel", await NamesAsync(again));
    }

    [Fact]
    public async Task The_exclusion_mark_is_kept_until_it_is_mentioned()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        Assert.Equal(["Transfers"], await ExcludedAsync());

        var path = await alice.CreateCategoryAsync("Pets");
        Assert.Equal(["Transfers"], await ExcludedAsync());
        var (status, body) = await alice.SendAsync("PUT", path, """{"name":"Pets","excludedFromReports":true}""");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.True(JsonDocument.Parse(body).RootElement.GetProperty("excludedFromReports").GetBoolean());
        (_, body) = await alice.SendAsync("PUT", path, Json("Animals"));
        Assert.True(JsonDocument.Parse(body).RootElement.GetProperty("excludedFromReports").GetBoolean());
        await alice.SendAsync("PUT", await alice.CategoryAsync("Transfers"), """{"name":"Transfers","excludedFromReports":false}""");
        (status, _) = await alice.SendAsync("POST", "/categories", """{"name":"Between accounts","excludedFromReports":true}""");
        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(["Animals", "Between accounts"], await ExcludedAsync());

        foreach (var invalid in new[] { "null", "1", "\"true\"" })
        {
            var json = $$"""{"name":"Other name","excludedFromReports":{{invalid}}}""";
            foreach (var response in new[] { await alice.SendAsync("POST", "/categories", json), await alice.SendAsync("PUT", path, json) })
            {
                Assert.Equal(HttpStatusCode.BadRequest, response.Status);
                Assert.Equal(["excludedFromReports"], Requests.FailedFields(response.Body));
            }
        }

        Assert.DoesNotContain("Other name", await NamesAsync(alice));

        async Task<string[]> ExcludedAsync() =>
            [.. (await alice.ReadAsync("/categories")).EnumerateArray()
                .Where(category => category.GetProperty("excludedFromReports").GetBoolean())
                .Select(category => category.GetProperty("name").GetString()!)];
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"name":5}""")]
    [InlineData("""{"name":"   "}""")]
    [InlineData("""{"name":"a\u0000b"}""")]
    [InlineData("""{"name":"123456789012345678901234567890123456789012345678901"}""")]
    public async Task An_invalid_name_returns_400_and_saves_nothing(string json)
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");
        var before = await NamesAsync(alice);

        foreach (var (status, body) in new[]
        {
            await alice.SendAsync("POST", "/categories", json),
            await alice.SendAsync("PUT", await alice.CategoryAsync("Other"), json),
        })
        {
            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.Equal(["name"], Requests.FailedFields(body));
        }

        Assert.Equal(before, await NamesAsync(alice));
    }

    [Fact]
    public async Task A_repeated_name_returns_409_even_with_simultaneous_requests()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var alice = await api.SignInAsAsync("alice@example.com");
        using var bob = await api.SignInAsAsync("bob@example.com");

        Assert.Equal(HttpStatusCode.Conflict, (await alice.SendAsync("POST", "/categories", Json(" gROCERIES "))).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await alice.SendAsync("PUT", await alice.CategoryAsync("Other"), Json("groceries"))).Status);
        Assert.Contains("Other", await NamesAsync(alice));

        // All of them are stopped halfway before any can save.
        Task<HttpStatusCode[]> requests;
        await using (await Postgres.BlockAsync(connectionString, "SELECT id FROM users FOR UPDATE"))
        {
            requests = Task.WhenAll(Enumerable.Range(0, 8)
                .Select(async number => (await alice.SendAsync("POST", "/categories", Json(number % 2 == 0 ? "Café" : "CAFÉ"))).Status));
            await Postgres.WaitForBlockedAsync(connectionString, 8);
        }

        var statuses = await requests;
        Assert.Single(statuses, HttpStatusCode.Created);
        Assert.Equal(7, statuses.Count(status => status == HttpStatusCode.Conflict));

        // Another person can use the same one.
        await bob.CreateCategoryAsync("Café");
    }

    [Fact]
    public async Task There_are_at_most_100_categories_even_with_simultaneous_requests()
    {
        await using var api = await CreateApiAsync();
        using var alice = await api.SignInAsAsync("alice@example.com");

        var statuses = await Task.WhenAll(Enumerable.Range(0, 90)
            .Select(async number => (await alice.SendAsync("POST", "/categories", Json($"Category {number}"))).Status));

        Assert.Equal(87, statuses.Count(status => status == HttpStatusCode.Created));
        Assert.Equal(3, statuses.Count(status => status == HttpStatusCode.Conflict));
        Assert.Equal(100, (await NamesAsync(alice)).Length);
    }

    private static string Json(string name) => JsonSerializer.Serialize(new { name });

    private static async Task<string[]> NamesAsync(HttpClient client) =>
        [.. (await client.ReadAsync("/categories")).EnumerateArray().Select(category => category.GetProperty("name").GetString()!)];

    private async Task<TestApi> CreateApiAsync() => new(await postgres.CreateMigratedDatabaseAsync());
}
