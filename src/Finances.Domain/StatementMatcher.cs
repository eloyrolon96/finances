namespace Finances.Domain;

/// <summary>A transaction in the account: the fingerprint of the row it was imported from, if any, and the one of its current data.</summary>
public sealed record ExistingTransaction(Guid Id, byte[]? SourceFingerprint, byte[] CurrentFingerprint);

/// <summary>
/// Which rows of a statement are missing from the account, and which manual transactions turned out to be one of its rows.
/// </summary>
public sealed record StatementMatcher(IReadOnlyList<StatementRow> Missing, IReadOnlyList<(Guid Id, byte[] Fingerprint)> Recognized)
{
    /// <summary>
    /// Each transaction matches one row at most: if the statement has three equal rows and there are two, one is missing.
    /// It compares first with the original data of each imported one and then with the current data, in case it was corrected.
    /// </summary>
    public static StatementMatcher Match(IReadOnlyList<StatementRow> rows, IReadOnlyList<ExistingTransaction> existing)
    {
        var used = new HashSet<Guid>();
        // Among several with the same source, corrected ones go last, and those that another row may need go after them.
        var inStatement = rows.Select(row => Convert.ToHexString(row.Fingerprint)).ToHashSet();
        var bySource = GroupBy(
            existing.Where(candidate => candidate.SourceFingerprint is not null)
                .OrderBy(candidate => candidate.CurrentFingerprint.AsSpan().SequenceEqual(candidate.SourceFingerprint) ? 0
                    : inStatement.Contains(Convert.ToHexString(candidate.CurrentFingerprint)) ? 2 : 1),
            candidate => candidate.SourceFingerprint!);
        var byCurrentData = GroupBy(existing, candidate => candidate.CurrentFingerprint);

        var withoutSource = rows.Where(row => Take(bySource, row) is null).ToList();
        var missing = new List<StatementRow>();
        var recognized = new List<(Guid, byte[])>();
        foreach (var row in withoutSource)
        {
            var candidate = Take(byCurrentData, row);
            if (candidate is null)
            {
                missing.Add(row);
            }
            else if (candidate.SourceFingerprint is null)
            {
                recognized.Add((candidate.Id, row.Fingerprint));
            }
        }

        return new(missing, recognized);

        ExistingTransaction? Take(Dictionary<string, Queue<ExistingTransaction>> groups, StatementRow row)
        {
            if (groups.TryGetValue(Convert.ToHexString(row.Fingerprint), out var group))
            {
                while (group.TryDequeue(out var candidate))
                {
                    if (used.Add(candidate.Id))
                    {
                        return candidate;
                    }
                }
            }

            return null;
        }
    }

    private static Dictionary<string, Queue<ExistingTransaction>> GroupBy(
        IEnumerable<ExistingTransaction> existing, Func<ExistingTransaction, byte[]> fingerprint) =>
        existing.GroupBy(candidate => Convert.ToHexString(fingerprint(candidate)))
            .ToDictionary(group => group.Key, group => new Queue<ExistingTransaction>(group));
}
