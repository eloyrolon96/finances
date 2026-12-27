namespace Finances.Domain;

/// <summary>A statement uploaded by a person. Its content is kept only until processing ends.</summary>
public sealed class StatementImport(Guid id, Guid accountId, DateTimeOffset uploadedAt, ReadingOptions options, byte[]? content)
{
    public const string Pending = "pending";
    public const string Completed = "completed";
    public const string Failed = "failed";

    public Guid Id { get; } = id;

    public Guid AccountId { get; } = accountId;

    public DateTimeOffset UploadedAt { get; } = uploadedAt;

    public ReadingOptions Options { get; } = options;

    public byte[]? Content { get; private set; } = content;

    public string Status { get; private set; } = Pending;

    public int? RowsRead { get; private set; }

    public int? Added { get; private set; }

    public string? Reason { get; private set; }

    public IReadOnlyList<RowError> Errors { get; private set; } = [];

    public int TotalErrors { get; private set; }

    public void Complete(int rowsRead, int added)
    {
        (Status, RowsRead, Added, Content) = (Completed, rowsRead, added, null);
    }

    public void Fail(string reason, IReadOnlyList<RowError> errors, int totalErrors)
    {
        (Status, Reason, Errors, TotalErrors, Content) = (Failed, reason, errors, totalErrors, null);
    }
}
