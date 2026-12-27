using Finances.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Finances.IntegrationTests;

[Collection(PostgresCollection.Name)]
public class InitialCategoriesTests(Postgres postgres)
{
    [Fact]
    public async Task People_registered_before_and_after_the_migration_get_the_initial_categories()
    {
        var connectionString = await postgres.CreateEmptyDatabaseAsync();
        await using var db = Postgres.CreateContext(connectionString);
        await db.GetService<IMigrator>().MigrateAsync("InitialSchema");
        Assert.True(Email.TryCreate("before@example.com", out var email));
        db.Users.Add(new User(Guid.CreateVersion7(), email, "hash", DateTimeOffset.UnixEpoch));
        await db.SaveChangesAsync();

        await db.GetService<IMigrator>().MigrateAsync("TransactionCategories");
        // Someone who renamed it no longer has a category with that name.
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO users (id, email, password_hash, created_at) VALUES (gen_random_uuid(), 'renamed@example.com', 'hash', now());
            INSERT INTO categories (id, user_id, name, name_key) SELECT gen_random_uuid(), id, 'Moves', 'MOVES' FROM users WHERE email = 'renamed@example.com'
            """);

        await db.Database.MigrateAsync();
        await using var api = new TestApi(connectionString);
        using var after = await api.SignInAsAsync("after@example.com");

        var categories = await db.Categories.AsNoTracking().ToListAsync();
        Assert.Equal(["Transfers", "Transfers"], categories.Where(category => category.ExcludedFromReports).Select(category => category.Name));
        Assert.Single(categories, category => category.Name == "Moves");
        var perPerson = categories.Where(category => category.Name != "Moves").GroupBy(category => category.UserId).ToList();
        Assert.Equal(2, perPerson.Count);
        Assert.All(perPerson, own => Assert.Equal(Category.InitialNames.Order(), own.Select(category => category.Name).Order()));
        Assert.All(categories, category => Assert.Equal(Category.KeyOf(category.Name), category.NameKey));
    }
}
