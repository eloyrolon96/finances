namespace Finances.Domain;

/// <summary>A logged-in session. Only the hash of its token is kept.</summary>
public sealed class Session(Guid id, Guid userId, byte[] tokenHash, DateTimeOffset startedAt, DateTimeOffset lastUsedAt)
{
    public static readonly TimeSpan MaxIdleTime = TimeSpan.FromDays(7);
    public static readonly TimeSpan MaxLifetime = TimeSpan.FromDays(30);

    private static readonly TimeSpan UseRecordingInterval = TimeSpan.FromMinutes(1);

    public Guid Id { get; } = id;

    public Guid UserId { get; } = userId;

    public byte[] TokenHash { get; } = tokenHash;

    public DateTimeOffset StartedAt { get; } = startedAt;

    public DateTimeOffset LastUsedAt { get; } = lastUsedAt;

    public bool IsActive(DateTimeOffset now) =>
        now < LastUsedAt + MaxIdleTime && now < StartedAt + MaxLifetime;

    /// <summary>Use is saved once a minute at most, to avoid a write on every request.</summary>
    public bool ShouldRecordUse(DateTimeOffset now) => now >= LastUsedAt + UseRecordingInterval;
}
