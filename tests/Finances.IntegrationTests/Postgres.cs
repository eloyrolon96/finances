using System.Diagnostics;
using Finances.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Finances.IntegrationTests;

/// <summary>A real PostgreSQL server shared by the tests. Each test asks for its own database.</summary>
public sealed class Postgres : IAsyncLifetime
{
    public PostgreSqlContainer Container { get; } = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public Task InitializeAsync() => Container.StartAsync();

    public Task DisposeAsync() => Container.DisposeAsync().AsTask();

    public async Task<string> CreateEmptyDatabaseAsync()
    {
        var name = $"test_{Guid.NewGuid():N}";
        await using var connection = new NpgsqlConnection(Container.GetConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"CREATE DATABASE {name}", connection);
        await command.ExecuteNonQueryAsync();

        // The server allows 100 connections for all tests: each database uses few and releases them quickly.
        return new NpgsqlConnectionStringBuilder(Container.GetConnectionString())
        {
            Database = name,
            MaxPoolSize = 15,
            ConnectionIdleLifetime = 2,
            ConnectionPruningInterval = 1,
        }.ConnectionString;
    }

    public async Task<string> CreateMigratedDatabaseAsync()
    {
        var connectionString = await CreateEmptyDatabaseAsync();
        await using var db = CreateContext(connectionString);
        await db.Database.MigrateAsync();
        return connectionString;
    }

    /// <summary>
    /// The server logs, complete up to this moment. They can take a while to arrive, so it writes a marker and waits for it:
    /// otherwise, a test could miss a leak that had not arrived yet.
    /// </summary>
    public async Task<string> GetLogsAsync()
    {
        var marker = $"log_marker_{Guid.NewGuid():N}";
        await using var dataSource = NpgsqlDataSource.Create(Container.GetConnectionString());
        await Assert.ThrowsAsync<PostgresException>(() => dataSource.CreateCommand($"SELECT '{marker}'::int").ExecuteScalarAsync());

        for (var clock = Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(30); await Task.Delay(100))
        {
            var (output, errors) = await Container.GetLogsAsync();
            if ((output + errors).Contains(marker, StringComparison.Ordinal))
            {
                return output + errors;
            }
        }

        throw new TimeoutException("The database logs did not arrive within 30 seconds.");
    }

    public static FinancesDbContext CreateContext(string connectionString) =>
        new(new DbContextOptionsBuilder<FinancesDbContext>().UseNpgsql(connectionString).Options);
}

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<Postgres>
{
    public const string Name = "postgres";
}
