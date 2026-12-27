using Finances.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Finances.Infrastructure;

/// <summary>Makes the alerts of an account match its transactions, in a single database transaction.</summary>
public sealed partial class AccountReviewer(FinancesDbContext db, TimeProvider clock, ILogger<AccountReviewer> logs)
{
    private const int Candidates = 50;

    private static readonly TimeSpan RetryDelay = TimeSpan.FromHours(1);

    /// <returns><c>false</c> if there were none pending.</returns>
    public async Task<bool> ReviewNextAsync(CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        await using var dbTransaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await LockNextAccountAsync(cancellationToken) is not { } accountId)
        {
            return false;
        }

        // Before reading the transactions: a change that is saved later leaves another pending review.
        var reviews = await db.Database
            .SqlQuery<long>($"""DELETE FROM pending_reviews WHERE account_id = {accountId} RETURNING id AS "Value" """)
            .ToListAsync(cancellationToken);
        try
        {
            // There are none if another instance has just reviewed it.
            if (reviews.Count > 0)
            {
                await ReviewAsync(accountId, cancellationToken);
            }

            await dbTransaction.CommitAsync(cancellationToken);
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested && ConnectionErrors.Includes(error))
        {
            // It is retried in a few seconds, but after the others: it could happen every time with this account.
            // If the database does not respond, this fails too and the review is still pending as it was.
            await dbTransaction.DisposeAsync();
            var ids = reviews.ToArray();
            // Without waiting for the ones that a connection cut halfway may still have locked.
            await db.Database.ExecuteSqlAsync(
                $"""
                UPDATE pending_reviews SET id = DEFAULT
                WHERE id IN (SELECT id FROM pending_reviews WHERE id = ANY({ids}) FOR UPDATE SKIP LOCKED)
                """,
                cancellationToken);
            throw;
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            // Retrying it right away would give the same error and block the others.
            await dbTransaction.RollbackAsync(cancellationToken);
            DateTimeOffset? retryAt = clock.GetUtcNow() + RetryDelay;
            await db.PendingReviews.Where(review => reviews.Contains(review.Id))
                .ExecuteUpdateAsync(changes => changes.SetProperty(review => review.RetryAt, retryAt), cancellationToken);
            // Only the type: the message may include data.
            UnexpectedError(logs, accountId, (error.InnerException ?? error).GetType().Name);
        }

        return true;
    }

    /// <summary>Skips the accounts that another instance of the API is reviewing.</summary>
    private async Task<Guid?> LockNextAccountAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var candidates = await db.PendingReviews
            .Where(review => review.RetryAt == null || review.RetryAt <= now)
            .GroupBy(review => review.AccountId)
            .OrderBy(reviews => reviews.Min(review => review.Id))
            .Select(reviews => reviews.Key)
            .Take(Candidates)
            .ToListAsync(cancellationToken);
        foreach (var accountId in candidates)
        {
            // Its own lock, and not one on the account: imports would wait for the review.
            if ((await db.Database
                .SqlQuery<bool>($"""SELECT pg_try_advisory_xact_lock(hashtextextended({accountId}::text, 0)) AS "Value" """)
                .ToListAsync(cancellationToken)).Single())
            {
                return accountId;
            }
        }

        return null;
    }

    private async Task ReviewAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var charges = await db.Transactions
            .Where(transaction => transaction.AccountId == accountId && transaction.Amount < 0)
            .Select(transaction => new Charge(transaction.Id, transaction.Date, transaction.Amount, transaction.Description))
            .ToListAsync(cancellationToken);
        var anomalies = AnomalyDetector.Detect(charges).ToDictionary(KeyOf);
        var alerts = await db.Alerts.AsNoTracking().Where(alert => alert.AccountId == accountId).ToListAsync(cancellationToken);
        var obsolete = new List<Alert>();
        var reordered = new List<(Guid AlertId, Anomaly Anomaly)>();
        foreach (var alert in alerts)
        {
            if (!anomalies.Remove(KeyOf(alert.Anomaly), out var anomaly))
            {
                obsolete.Add(alert);
            }
            else if (anomaly != alert.Anomaly)
            {
                reordered.Add((alert.Id, anomaly));
            }
        }

        if (obsolete.Count == 0 && reordered.Count == 0 && anomalies.Count == 0)
        {
            return;
        }

        // Deleting a transaction locks it and then its alerts. In the same order here, to avoid deadlocks.
        var involved = anomalies.Values
            .Concat(obsolete.Select(alert => alert.Anomaly))
            .Concat(reordered.Select(item => item.Anomaly))
            .SelectMany(TransactionsOf)
            .Distinct()
            .ToArray();
        var existing = (await db.Database
            .SqlQuery<Guid>($"""SELECT id AS "Value" FROM transactions WHERE id = ANY({involved}) ORDER BY id FOR KEY SHARE""")
            .ToListAsync(cancellationToken)).ToHashSet();

        var obsoleteIds = obsolete.Select(alert => alert.Id).ToArray();
        await db.Alerts.Where(alert => obsoleteIds.Contains(alert.Id)).ExecuteDeleteAsync(cancellationToken);
        foreach (var (alertId, anomaly) in reordered)
        {
            // If it has just lost a transaction, it no longer exists and nothing changes.
            await db.Alerts.Where(alert => alert.Id == alertId).ExecuteUpdateAsync(
                changes => changes
                    .SetProperty(alert => alert.ChargeId, anomaly.ChargeId)
                    .SetProperty(alert => alert.PreviousId, anomaly.PreviousId)
                    .SetProperty(alert => alert.EarlierId, anomaly.EarlierId),
                cancellationToken);
        }

        // Without the ones that have just lost a transaction.
        db.Alerts.AddRange(anomalies.Values
            .Where(anomaly => TransactionsOf(anomaly).All(existing.Contains))
            .Select(anomaly => new Alert(
                Guid.CreateVersion7(), accountId, anomaly.Type, anomaly.ChargeId, anomaly.PreviousId, anomaly.EarlierId)));
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The same for the same transactions in any order: correcting a date can change which one goes first.</summary>
    private static (string Type, string Transactions) KeyOf(Anomaly anomaly) =>
        (anomaly.Type, string.Join(' ', TransactionsOf(anomaly).Order()));

    private static IEnumerable<Guid> TransactionsOf(Anomaly anomaly) =>
        anomaly.EarlierId is { } earlierId
            ? [anomaly.ChargeId, anomaly.PreviousId, earlierId]
            : [anomaly.ChargeId, anomaly.PreviousId];

    [LoggerMessage(LogLevel.Error, "The review of account {Id} failed with an unexpected error: {Type}.")]
    private static partial void UnexpectedError(ILogger logs, Guid id, string type);
}

public static class ReviewRequests
{
    /// <summary>In the same database transaction as the change, so that neither is saved without the other.</summary>
    public static Task RequestReviewAsync(this FinancesDbContext db, Guid accountId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"INSERT INTO pending_reviews (account_id) VALUES ({accountId})", cancellationToken);
}
