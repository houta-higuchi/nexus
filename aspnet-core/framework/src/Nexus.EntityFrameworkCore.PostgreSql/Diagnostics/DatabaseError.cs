namespace Nexus.EntityFrameworkCore.PostgreSql.Diagnostics;

public enum DatabaseError
{
    Unknown,
    UniqueViolation,
    ForeignKeyViolation,
    NotNullViolation,
    ConcurrencyConflict,
    Deadlock,
    Unavailable
}
