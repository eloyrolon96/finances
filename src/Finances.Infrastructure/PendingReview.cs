namespace Finances.Infrastructure;

/// <summary>
/// The transactions of an account changed and their alerts have to be reviewed. Each change adds its own, so that
/// simultaneous changes do not wait for each other.
/// </summary>
public sealed class PendingReview
{
    public long Id { get; private set; }

    public Guid AccountId { get; private set; }

    /// <summary>Only if it failed. A new change reviews the account without waiting.</summary>
    public DateTimeOffset? RetryAt { get; private set; }
}
