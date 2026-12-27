using Finances.Domain;

namespace Finances.UnitTests;

public class CategoriesTests
{
    private static readonly Guid User = Guid.CreateVersion7();

    [Theory]
    [InlineData(1, true)]
    [InlineData(50, true)]
    [InlineData(51, false)]
    public void A_category_name_has_up_to_50_characters(int length, bool valid) =>
        Assert.Equal(valid, Category.IsValidName(new string('x', length)));

    [Theory]
    [InlineData(1, true)]
    [InlineData(200, true)]
    [InlineData(201, false)]
    public void A_rule_text_has_up_to_200_characters(int length, bool valid) =>
        Assert.Equal(valid, CategoryRule.IsValidText(new string('x', length)));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a\0b")]
    public void Names_and_texts_without_content_are_rejected(string? text)
    {
        Assert.False(Category.IsValidName(text));
        Assert.False(CategoryRule.IsValidText(text));
    }

    [Fact]
    public void The_initial_categories_are_valid_and_different()
    {
        Assert.Equal(13, Category.InitialNames.Count);
        Assert.All(Category.InitialNames, name => Assert.True(Category.IsValidName(name)));
        Assert.Equal(13, Category.InitialNames.Select(Category.KeyOf).Distinct().Count());
    }

    [Theory]
    [InlineData("netflix", "PAYMENT NETFLIX.COM", true)]
    [InlineData("KØB", "køb 123", true)]
    [InlineData("cafe", "Café", false)]
    [InlineData("50%", "Sale 50% off", true)]
    [InlineData("50%", "Sale 500 off", false)]
    [InlineData("a_b", "axb", false)]
    [InlineData("a.b", "axb", false)]
    [InlineData("a*", "aaa", false)]
    [InlineData(@"a\b", @"A\B", true)]
    [InlineData(@"a\b", "ab", false)]
    public void The_text_is_matched_literally_ignoring_case(string text, string description, bool matches)
    {
        var rule = Rule(text);

        Assert.Equal(matches ? rule.CategoryId : null, new CategoryMatcher([rule]).Find(description));
    }

    [Fact]
    public void The_longest_matching_text_wins_in_any_order()
    {
        var (store, storeFuel, longer) = (Rule("store"), Rule("store fuel"), Rule("something much longer"));

        foreach (var rules in new[] { new[] { store, storeFuel, longer }, [longer, storeFuel, store] })
        {
            var matcher = new CategoryMatcher(rules);
            Assert.Equal(storeFuel.CategoryId, matcher.Find("The Store Fuel 24"));
            Assert.Equal(store.CategoryId, matcher.Find("The Store 24"));
            Assert.Null(matcher.Find("Rent"));
        }
    }

    [Fact]
    public void Between_texts_of_the_same_length_the_result_does_not_depend_on_the_order()
    {
        var (first, second) = (Rule("abc"), Rule("xyz"));

        Assert.Equal(first.CategoryId, new CategoryMatcher([first, second]).Find("xyz abc"));
        Assert.Equal(first.CategoryId, new CategoryMatcher([second, first]).Find("xyz abc"));
    }

    private static CategoryRule Rule(string text) => new(Guid.CreateVersion7(), User, Guid.CreateVersion7(), text);
}
