using Finances.Domain;

namespace Finances.UnitTests;

public class UsersTests
{
    private static readonly DateTimeOffset Start = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("alice@example.com")]
    [InlineData("Alice@Example.com")]
    [InlineData("  alice@example.com\t")]
    public void The_email_is_normalized(string text)
    {
        Assert.True(Email.TryCreate(text, out var email));
        Assert.Equal("alice@example.com", email.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("alice")]
    [InlineData("alice@")]
    [InlineData("@example.com")]
    [InlineData("alice@example")]
    [InlineData("alice@example..com")]
    [InlineData("alice@b@example.com")]
    [InlineData("alice mary@example.com")]
    [InlineData("alice\0@example.com")]
    public void An_email_with_an_invalid_format_is_rejected(string? text) => Assert.False(Email.TryCreate(text, out _));

    [Fact]
    public void An_email_over_254_characters_is_rejected()
    {
        const string domain = "@example.com";

        Assert.True(Email.TryCreate(new string('a', 254 - domain.Length) + domain, out _));
        Assert.False(Email.TryCreate(new string('a', 255 - domain.Length) + domain, out _));
    }

    [Theory]
    [InlineData(11, false)]
    [InlineData(12, true)]
    [InlineData(128, true)]
    [InlineData(129, false)]
    public void A_password_has_between_12_and_128_characters(int length, bool valid) =>
        Assert.Equal(valid, User.IsValidPassword(new string('x', length)));

    [Fact]
    public void A_session_expires_after_7_idle_days()
    {
        var session = CreateSession(lastUsed: Start.AddDays(2));

        Assert.True(session.IsActive(Start.AddDays(9).AddSeconds(-1)));
        Assert.False(session.IsActive(Start.AddDays(9)));
    }

    [Fact]
    public void A_session_in_use_expires_after_30_days()
    {
        var session = CreateSession(lastUsed: Start.AddDays(29));

        Assert.True(session.IsActive(Start.AddDays(30).AddSeconds(-1)));
        Assert.False(session.IsActive(Start.AddDays(30)));
    }

    private static Session CreateSession(DateTimeOffset lastUsed) => new(Guid.NewGuid(), Guid.NewGuid(), [1], Start, lastUsed);
}
