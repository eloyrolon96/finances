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

        await db.Database.MigrateAsync();
        await using var api = new TestApi(connectionString);
        using var after = await api.SignInAsAsync("after@example.com");

        var categories = await db.Categories.AsNoTracking().ToListAsync();
        var perPerson = categories.GroupBy(category => category.UserId).ToList();
        Assert.Equal(2, perPerson.Count);
        Assert.All(perPerson, own => Assert.Equal(Category.InitialNames.Order(), own.Select(category => category.Name).Order()));
        Assert.All(categories, category => Assert.Equal(Category.KeyOf(category.Name), category.NameKey));
    }
}
