using Microsoft.EntityFrameworkCore;

namespace Finances.IntegrationTests;

[Collection(PostgresCollection.Name)]
public class MigrationsTests(Postgres postgres)
{
    [Fact]
    public async Task Migrating_an_empty_database_twice_leaves_nothing_pending()
    {
        var connectionString = await postgres.CreateEmptyDatabaseAsync();
        await using var db = Postgres.CreateContext(connectionString);
        Assert.NotEmpty(await db.Database.GetPendingMigrationsAsync());

        for (var attempt = 1; attempt <= 2; attempt++)
        {
            var (exitCode, output) = await ApiProcess.RunAsync(connectionString, "migrate");
            Assert.True(exitCode == 0, $"Attempt {attempt} failed: {output}");
        }

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }
}
