using Finances.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Finances.IntegrationTests;

[Collection(PostgresCollection.Name)]
public class AccountTablesTests(Postgres postgres)
{
    [Fact]
    public async Task The_database_keeps_the_largest_amount_and_does_not_allow_deleting_an_account_with_transactions()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        Assert.True(Email.TryCreate("tables@example.com", out var email));
        var user = new User(Guid.CreateVersion7(), email, "hash", DateTimeOffset.UnixEpoch);
        var account = new Account(Guid.CreateVersion7(), user.Id, "Bank", "bank", "EUR", DateTimeOffset.UnixEpoch);
        var transaction = new Transaction(
            Guid.CreateVersion7(), account.Id, new DateOnly(2027, 1, 31), -999_999_999_999.99m, account.Currency, "Purchase");

        await using (var writeContext = Postgres.CreateContext(connectionString))
        {
            writeContext.AddRange(user, account, transaction);
            await writeContext.SaveChangesAsync();
        }

        await using var readContext = Postgres.CreateContext(connectionString);
        var saved = await readContext.Transactions.AsNoTracking().SingleAsync();
        Assert.Equal(new Money(-999_999_999_999.99m, "EUR"), saved.Money);
        Assert.Equal(new DateOnly(2027, 1, 31), saved.Date);

        var error = await Assert.ThrowsAsync<PostgresException>(() => readContext.Accounts.ExecuteDeleteAsync());
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, error.SqlState);
        Assert.Equal(1, await readContext.Transactions.CountAsync());
    }
}
