namespace Finances.Domain;

public sealed class User(Guid id, Email email, string passwordHash, DateTimeOffset createdAt)
{
    public const int MinPasswordLength = 12;
    public const int MaxPasswordLength = 128;

    public Guid Id { get; } = id;

    public Email Email { get; } = email;

    public string PasswordHash { get; } = passwordHash;

    public DateTimeOffset CreatedAt { get; } = createdAt;

    public static bool IsValidPassword(string? password) =>
        password?.Length is >= MinPasswordLength and <= MaxPasswordLength;
}
