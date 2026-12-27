using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Finances.IntegrationTests;

[Collection(PostgresCollection.Name)]
public class SessionsTests(Postgres postgres)
{
    [Fact]
    public async Task Each_person_sees_only_their_own_user()
    {
        await using var api = await CreateApiWithAsync("alice@example.com", "bob@example.com");
        using var alice = api.ClientWith(await api.GetTokenAsync("alice@example.com"));
        using var bob = api.ClientWith(await api.GetTokenAsync("bob@example.com"));

        Assert.Equal("alice@example.com", await ReadEmailAsync(alice));
        Assert.Equal("bob@example.com", await ReadEmailAsync(bob));
    }

    [Fact]
    public async Task Without_a_valid_token_it_returns_401()
    {
        await using var api = await CreateApiWithAsync("alice@example.com");
        var token = await api.GetTokenAsync("alice@example.com");
        var altered = (token[0] == 'A' ? 'B' : 'A') + token[1..];
        string?[] headers =
        [
            null, "Bearer", "Bearer ", "Bearer made-up", $"Bearer {altered}", $"Bearer {token}x", $"Basic {token}", token,
        ];

        foreach (var header in headers)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/users/me");
            if (header is not null)
            {
                request.Headers.TryAddWithoutValidation("Authorization", header);
            }

            using var response = await api.CreateClient().SendAsync(request);
            Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, $"\"{header}\" returned {response.StatusCode}");
        }
    }

    [Fact]
    public async Task Logging_out_ends_that_session_without_affecting_the_others()
    {
        await using var api = await CreateApiWithAsync("alice@example.com");
        using var phone = api.ClientWith(await api.GetTokenAsync("alice@example.com"));
        using var laptop = api.ClientWith(await api.GetTokenAsync("alice@example.com"));

        using var logout = await phone.DeleteAsync("/sessions/current");

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(phone));
        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(laptop));
    }

    [Fact]
    public async Task An_idle_session_expires_after_7_days()
    {
        await using var api = await CreateApiWithAsync("alice@example.com");
        using var used = api.ClientWith(await api.GetTokenAsync("alice@example.com"));
        using var forgotten = api.ClientWith(await api.GetTokenAsync("alice@example.com"));

        api.Clock.Advance(TimeSpan.FromDays(6));
        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(used));
        api.Clock.Advance(TimeSpan.FromDays(1));

        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(used));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(forgotten));
    }

    [Fact]
    public async Task A_session_in_use_expires_after_30_days()
    {
        await using var api = await CreateApiWithAsync("alice@example.com");
        using var client = api.ClientWith(await api.GetTokenAsync("alice@example.com"));

        for (var day = 5; day <= 25; day += 5)
        {
            api.Clock.Advance(TimeSpan.FromDays(5));
            Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(client));
        }

        api.Clock.Advance(TimeSpan.FromDays(5));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(client));
    }

    [Fact]
    public async Task The_session_survives_an_api_restart()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        string token;
        await using (var before = new TestApi(connectionString))
        {
            (await before.RegisterAsync("alice@example.com")).EnsureSuccessStatusCode();
            token = await before.GetTokenAsync("alice@example.com");
        }

        await using var after = new TestApi(connectionString);
        using var client = after.ClientWith(token);

        Assert.Equal("alice@example.com", await ReadEmailAsync(client));
    }

    [Fact]
    public async Task The_error_is_the_same_for_an_unknown_email_and_a_wrong_password()
    {
        await using var api = await CreateApiWithAsync("alice@example.com");

        using var unknownEmail = await api.LogInAsync("nobody@example.com");
        using var wrongPassword = await api.LogInAsync("alice@example.com", "another different password");

        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(await unknownEmail.Content.ReadAsStringAsync(), await wrongPassword.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("alice@example.com")]
    [InlineData("nobody@example.com")]
    public async Task Five_failures_block_the_email_for_15_minutes(string email)
    {
        await using var api = await CreateApiWithAsync("alice@example.com");
        await FailAsync(api, email, times: 5);

        api.Clock.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.TooManyRequests, await AttemptAsync(api, email));

        api.Clock.Advance(TimeSpan.FromSeconds(1));
        var expected = email == "alice@example.com" ? HttpStatusCode.OK : HttpStatusCode.Unauthorized;
        Assert.Equal(expected, await AttemptAsync(api, email));
    }

    [Fact]
    public async Task A_successful_login_resets_the_failure_count()
    {
        await using var api = await CreateApiWithAsync("alice@example.com");

        await FailAsync(api, "alice@example.com", times: 4);
        Assert.Equal(HttpStatusCode.OK, await AttemptAsync(api, "alice@example.com"));
        await FailAsync(api, "alice@example.com", times: 4);

        Assert.Equal(HttpStatusCode.OK, await AttemptAsync(api, "alice@example.com"));
    }

    [Fact]
    public async Task Simultaneous_attempts_do_not_exceed_the_limit()
    {
        await using var api = await CreateApiWithAsync("alice@example.com");

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 12).Select(_ => api.LogInAsync("alice@example.com", "another different password")));

        Assert.Equal(5, responses.Count(response => response.StatusCode == HttpStatusCode.Unauthorized));
        Assert.Equal(7, responses.Count(response => response.StatusCode == HttpStatusCode.TooManyRequests));
    }

    private async Task<TestApi> CreateApiWithAsync(params string[] emails)
    {
        var api = new TestApi(await postgres.CreateMigratedDatabaseAsync());
        foreach (var email in emails)
        {
            (await api.RegisterAsync(email)).EnsureSuccessStatusCode();
        }

        return api;
    }

    private static async Task FailAsync(TestApi api, string email, int times)
    {
        for (var attempt = 0; attempt < times; attempt++)
        {
            using var response = await api.LogInAsync(email, "another different password");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    private static async Task<HttpStatusCode> AttemptAsync(TestApi api, string email)
    {
        using var response = await api.LogInAsync(email);
        return response.StatusCode;
    }

    private static async Task<HttpStatusCode> GetStatusAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/users/me");
        return response.StatusCode;
    }

    private static async Task<string?> ReadEmailAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/users/me")).GetProperty("email").GetString();
}
