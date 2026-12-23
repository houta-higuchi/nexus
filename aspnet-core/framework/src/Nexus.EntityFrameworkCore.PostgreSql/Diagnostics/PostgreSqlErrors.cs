using Microsoft.EntityFrameworkCore;
using Npgsql;
using Volo.Abp.Data;

namespace Nexus.EntityFrameworkCore.PostgreSql.Diagnostics;

public static class PostgreSqlErrors
{
    public static DatabaseError Classify(Exception exception)
    {
        for (Exception? current = exception; current != null; current = current.InnerException)
        {
            switch (current)
            {
                case DbUpdateConcurrencyException or AbpDbConcurrencyException:
                    return DatabaseError.ConcurrencyConflict;
                case PostgresException server:
                    return server.SqlState switch
                    {
                        PostgresErrorCodes.UniqueViolation => DatabaseError.UniqueViolation,
                        PostgresErrorCodes.ForeignKeyViolation => DatabaseError.ForeignKeyViolation,
                        PostgresErrorCodes.NotNullViolation => DatabaseError.NotNullViolation,
                        PostgresErrorCodes.DeadlockDetected => DatabaseError.Deadlock,
                        PostgresErrorCodes.AdminShutdown or PostgresErrorCodes.CrashShutdown
                            or PostgresErrorCodes.CannotConnectNow or PostgresErrorCodes.TooManyConnections
                            => DatabaseError.Unavailable,
                        var state when state.StartsWith("08", StringComparison.Ordinal) => DatabaseError.Unavailable,
                        _ => DatabaseError.Unknown
                    };
                case NpgsqlException { IsTransient: true }:
                    return DatabaseError.Unavailable;
            }
        }
        return DatabaseError.Unknown;
    }
}
