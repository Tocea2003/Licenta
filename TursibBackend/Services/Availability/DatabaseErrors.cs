using System.Net.Sockets;
using Npgsql;

namespace TursibBackend.Services.Availability;

public static class DatabaseErrors
{
    /// <summary>
    /// True when the exception means the database could not be used (unreachable, refusing the
    /// login, shutting down), not that a particular query or row was wrong.
    /// </summary>
    public static bool IsUnavailable(Exception exception)
    {
        for (var e = exception; e is not null; e = e.InnerException)
        {
            // Npgsql does not wrap a failed host name lookup. HTTP calls (Google sign-in) wrap theirs.
            if (e is HttpRequestException)
                return false;
            if (e is SocketException)
                return true;
            if (e is PostgresException postgres)
                // 08 connection, 28 login refused, 57P shutting down or starting. XX000 is what a
                // connection pooler answers for a paused project ("Tenant or user not found").
                return postgres.IsTransient
                    || postgres.SqlState.StartsWith("08", StringComparison.Ordinal)
                    || postgres.SqlState.StartsWith("28", StringComparison.Ordinal)
                    || postgres.SqlState.StartsWith("57P", StringComparison.Ordinal)
                    || postgres.SqlState == "XX000";
            if (e is NpgsqlException npgsql)
                return npgsql.IsTransient || npgsql.InnerException is SocketException or IOException or TimeoutException;
        }
        return false;
    }
}
