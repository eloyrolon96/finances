using Finances.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Finances.Infrastructure;

/// <summary>Processes pending imports one at a time, each in a single database transaction.</summary>
public sealed partial class ImportProcessor(FinancesDbContext db, ILogger<ImportProcessor> logs)
{
    /// <param name="postponed">
    /// The ones that had a temporary error. They go after the others, because it could happen every time with the same file.
    /// </param>
    /// <returns><c>false</c> if there were none pending.</returns>
    public async Task<bool> ProcessNextAsync(ISet<Guid> postponed, CancellationToken cancellationToken)
    {
        var skipped = postponed.ToArray();
        db.ChangeTracker.Clear();
        await using var dbTransaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Skips the ones another instance of the API is already processing.
        var import = (await db.Imports
            .FromSql($"""
                SELECT * FROM imports WHERE status = {StatementImport.Pending} AND id <> ALL({skipped})
                ORDER BY uploaded_at, id LIMIT 1 FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken)).SingleOrDefault();
        if (import is null)
        {
            // Now it is the turn of the postponed ones.
            postponed.Clear();
            return skipped.Length > 0;
        }

        try
        {
            await ProcessAsync(import, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await dbTransaction.CommitAsync(cancellationToken);
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested && ConnectionErrors.Includes(error))
        {
            postponed.Add(import.Id);
            throw;
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            // Retrying it would give the same error and block the others.
            await dbTransaction.RollbackAsync(cancellationToken);
            await MarkFailedAsync(import.Id, cancellationToken);
            // Only the type: the message may include data from the file.
            UnexpectedError(logs, import.Id, (error.InnerException ?? error).GetType().Name);
        }

        return true;
    }

    private async Task ProcessAsync(StatementImport import, CancellationToken cancellationToken)
    {
        // Locks the account: another import for the same account waits until this one ends.
        var account = (await db.Accounts
            .FromSql($"SELECT * FROM accounts WHERE id = {import.AccountId} FOR UPDATE")
            .AsNoTracking()
            .ToListAsync(cancellationToken)).Single();

        var parsed = CsvStatementReader.Read(import.Content!, import.Options);
        if (parsed.Reason is not null || parsed.TotalErrors > 0)
        {
            import.Fail(parsed.Reason ?? "The file has invalid rows.", parsed.Errors, parsed.TotalErrors);
            return;
        }

        // Before changing transactions, to avoid deadlocks with the deletion of a category.
        var matcher = await db.LockRulesAsync(account.UserId, cancellationToken);
        var match = StatementMatcher.Match(parsed.Rows, await GetExistingAsync(import.AccountId, parsed.Rows, cancellationToken));
        if (match.Recognized.Count > 0)
        {
            // From now on they are recognized by this row, even if the person corrects them.
            var ids = match.Recognized.Select(recognized => recognized.Id).ToArray();
            var fingerprints = match.Recognized.Select(recognized => recognized.Fingerprint).ToArray();
            await db.Database.ExecuteSqlAsync(
                $"""
                UPDATE transactions SET source_fingerprint = recognized.fingerprint
                FROM unnest({ids}, {fingerprints}) AS recognized (id, fingerprint) WHERE transactions.id = recognized.id
                """,
                cancellationToken);
        }

        db.Transactions.AddRange(match.Missing.Select(row => new Transaction(
            Guid.CreateVersion7(),
            import.AccountId,
            row.Date,
            row.Amount,
            account.Currency,
            row.Description,
            row.Fingerprint,
            matcher.Find(row.Description))));
        if (match.Missing.Count > 0)
        {
            await db.RequestReviewAsync(import.AccountId, cancellationToken);
        }

        import.Complete(parsed.Rows.Count, match.Missing.Count);
    }

    /// <summary>Imported ones from any date, because it may have been corrected, and the others in the period of the statement.</summary>
    private async Task<List<ExistingTransaction>> GetExistingAsync(
        Guid accountId, IReadOnlyList<StatementRow> rows, CancellationToken cancellationToken)
    {
        var (from, to) = (rows.Min(row => row.Date), rows.Max(row => row.Date));
        var transactions = await db.Transactions.AsNoTracking()
            .Where(transaction => transaction.AccountId == accountId
                && (transaction.SourceFingerprint != null || (transaction.Date >= from && transaction.Date <= to)))
            .ToListAsync(cancellationToken);

        return [.. transactions.Select(transaction => new ExistingTransaction(
            transaction.Id,
            transaction.SourceFingerprint,
            new StatementRow(transaction.Date, transaction.Amount, Transaction.NormalizeDescription(transaction.Description)).Fingerprint))];
    }

    private Task MarkFailedAsync(Guid id, CancellationToken cancellationToken) =>
        db.Imports.Where(import => import.Id == id).ExecuteUpdateAsync(
            changes => changes
                .SetProperty(import => import.Status, StatementImport.Failed)
                .SetProperty(import => import.Reason, "An unexpected error occurred while processing the file.")
                .SetProperty(import => import.Content, (byte[]?)null),
            cancellationToken);

    [LoggerMessage(LogLevel.Error, "Import {Id} failed with an unexpected error: {Type}.")]
    private static partial void UnexpectedError(ILogger logs, Guid id, string type);
}
