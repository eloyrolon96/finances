using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Finances.IntegrationTests;

[Collection(PostgresCollection.Name)]
public class HealthTests(Postgres postgres)
{
    private const string SecretPassword = "password-that-must-not-show";
    private const string UnreachableDatabase = $"Host=127.0.0.1;Port=1;Database=finances;Username=app;Password={SecretPassword}";

    [Fact]
    public async Task Live_returns_200_even_if_the_database_does_not_exist()
    {
        await using var api = CreateApi(UnreachableDatabase);

        using var response = await api.CreateClient().GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Ready_returns_200_with_a_migrated_database()
    {
        await using var api = CreateApi(await postgres.CreateMigratedDatabaseAsync());

        using var response = await api.CreateClient().GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("healthy", body.RootElement.GetProperty("database").GetString());
    }

    [Fact]
    public async Task Ready_returns_503_with_pending_migrations()
    {
        await using var api = CreateApi(await postgres.CreateEmptyDatabaseAsync());

        using var response = await api.CreateClient().GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Ready_shows_no_internal_details_when_it_fails()
    {
        await using var api = CreateApi(UnreachableDatabase);

        using var response = await api.CreateClient().GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("""{"database":"unavailable"}""", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Ready_detects_the_outage_within_5_seconds_and_recovers_on_its_own()
    {
        await using var api = CreateApi(await postgres.CreateMigratedDatabaseAsync());
        using var client = api.CreateClient();
        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(client, "/health/ready"));

        await postgres.Container.PauseAsync();
        try
        {
            var clock = Stopwatch.StartNew();
            Assert.Equal(HttpStatusCode.ServiceUnavailable, await GetStatusAsync(client, "/health/ready"));
            Assert.InRange(clock.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(5));
            Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(client, "/health/live"));
        }
        finally
        {
            await postgres.Container.UnpauseAsync();
        }

        var deadline = Stopwatch.StartNew();
        HttpStatusCode status;
        while ((status = await GetStatusAsync(client, "/health/ready")) != HttpStatusCode.OK && deadline.Elapsed < TimeSpan.FromSeconds(15))
        {
            await Task.Delay(250);
        }

        Assert.Equal(HttpStatusCode.OK, status);
    }

    private static WebApplicationFactory<Program> CreateApi(string connectionString) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(host => host.UseSetting("ConnectionStrings:Finances", connectionString));

    private static async Task<HttpStatusCode> GetStatusAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        return response.StatusCode;
    }
}
