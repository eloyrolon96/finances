using Npgsql;

namespace Finances.Infrastructure;

internal static class ConnectionErrors
{
    /// <summary>The database did not respond or closed the connection: worth retrying.</summary>
    public static bool Includes(Exception error)
    {
        for (var current = error; current is not null; current = current.InnerException)
        {
            if (current is NpgsqlException { IsTransient: true }
                || current is NpgsqlException and not PostgresException
                || (current is PostgresException databaseError && databaseError.SqlState.StartsWith("57P", StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }
}
