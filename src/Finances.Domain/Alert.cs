namespace Finances.Domain;

/// <summary>
/// An anomaly found in an account. It only keeps the identifiers of the transactions, so it always shows their current
/// data. They also tell it apart: the same anomaly is always the same alert.
/// </summary>
public sealed class Alert(Guid id, Guid accountId, string type, Guid chargeId, Guid previousId, Guid? earlierId)
{
    public Guid Id { get; } = id;

    public Guid AccountId { get; } = accountId;

    public string Type { get; } = type;

    public Guid ChargeId { get; } = chargeId;

    public Guid PreviousId { get; } = previousId;

    public Guid? EarlierId { get; } = earlierId;

    /// <summary>The person has already reviewed it.</summary>
    public bool Dismissed { get; private set; }

    public Anomaly Anomaly => new(Type, ChargeId, PreviousId, EarlierId);
}
