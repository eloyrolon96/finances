using System.Security.Cryptography;
using System.Text;
using Finances.Domain;
using Microsoft.EntityFrameworkCore;

namespace Finances.Infrastructure;

internal sealed class LoginAttempts
{
    public required byte[] EmailHash { get; init; }

    public int Failures { get; init; }

    public DateTimeOffset? BlockedUntil { get; init; }
}

/// <summary>Blocks an email for a while after several failed logins in a row.</summary>
public sealed class LoginAttemptGuard(FinancesDbContext db, TimeProvider clock)
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan BlockDuration = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Counts the attempt as failed before checking the password. It is a single statement,
    /// so simultaneous attempts cannot exceed the limit.
    /// </summary>
    /// <returns><c>false</c> if the email is blocked.</returns>
    public async Task<bool> RegisterAsync(Email email, CancellationToken cancellationToken)
    {
        var key = Key(email);
        var now = clock.GetUtcNow();
        var blockEnd = now + BlockDuration;

        var rows = await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO login_attempts AS i (email_hash, failures, blocked_until)
            VALUES ({key}, 1, NULL)
            ON CONFLICT (email_hash) DO UPDATE SET
                failures = CASE WHEN i.blocked_until IS NULL THEN i.failures + 1 ELSE 1 END,
                blocked_until = CASE WHEN i.blocked_until IS NULL AND i.failures + 1 >= {MaxFailures} THEN {blockEnd} END
            WHERE i.blocked_until IS NULL OR i.blocked_until <= {now}
            """,
            cancellationToken);

        return rows > 0;
    }

    public Task ForgetAsync(Email email, CancellationToken cancellationToken)
    {
        var key = Key(email);
        return db.Set<LoginAttempts>().Where(attempts => attempts.EmailHash == key).ExecuteDeleteAsync(cancellationToken);
    }

    private static byte[] Key(Email email) => SHA256.HashData(Encoding.UTF8.GetBytes(email.Value));
}
