using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Finances.Domain;

/// <summary>A valid row of a statement.</summary>
public sealed record StatementRow(DateOnly Date, decimal Amount, string Description)
{
    /// <summary>Identifies the data of the row: two equal rows have the same fingerprint.</summary>
    public byte[] Fingerprint => SHA256.HashData(Encoding.UTF8.GetBytes(
        string.Create(CultureInfo.InvariantCulture, $"{Date:yyyy-MM-dd}|{Amount:0.00}|{Description}")));
}
