using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Finances.Domain;
using Microsoft.EntityFrameworkCore;

namespace Finances.IntegrationTests;

[Collection(PostgresCollection.Name)]
public class RegistrationTests(Postgres postgres)
{
    [Fact]
    public async Task The_database_rejects_two_users_with_the_same_email()
    {
        await using var db = Postgres.CreateContext(await postgres.CreateMigratedDatabaseAsync());
        Assert.True(Email.TryCreate("alice@example.com", out var email));
        db.Users.Add(new User(Guid.NewGuid(), email, "hash", DateTimeOffset.UtcNow));
        db.Users.Add(new User(Guid.NewGuid(), email, "hash", DateTimeOffset.UtcNow));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Whoever_registers_can_log_in()
    {
        await using var api = new TestApi(await postgres.CreateMigratedDatabaseAsync());

        using var registration = await api.RegisterAsync("alice@example.com");
        using var session = await api.LogInAsync("alice@example.com");

        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        Assert.Equal(HttpStatusCode.OK, session.StatusCode);
    }

    [Theory]
    [InlineData("Alice@Example.com")]
    [InlineData("  alice@example.com ")]
    public async Task A_registered_email_returns_409_even_if_written_differently(string variant)
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);
        using var first = await api.RegisterAsync("alice@example.com");

        using var second = await api.RegisterAsync(variant);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(1, await CountUsersAsync(connectionString));
    }

    [Fact]
    public async Task Simultaneous_registrations_create_a_single_user()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => api.RegisterAsync("alice@example.com")));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        Assert.Equal(7, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(1, await CountUsersAsync(connectionString));
    }

    [Theory]
    [InlineData("not-an-email", TestApi.Password, "email")]
    [InlineData(null, TestApi.Password, "email")]
    [InlineData("alice@example.com", "11character", "password")]
    [InlineData("alice@example.com", null, "password")]
    public async Task Invalid_data_returns_400_and_names_the_field(string? email, string? password, string field)
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await using var api = new TestApi(connectionString);

        using var response = await api.RegisterAsync(email, password);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        Assert.Equal([field], errors.EnumerateObject().Select(error => error.Name));
        Assert.Equal(0, await CountUsersAsync(connectionString));
    }

    private static async Task<int> CountUsersAsync(string connectionString)
    {
        await using var db = Postgres.CreateContext(connectionString);
        return await db.Users.CountAsync();
    }
}
