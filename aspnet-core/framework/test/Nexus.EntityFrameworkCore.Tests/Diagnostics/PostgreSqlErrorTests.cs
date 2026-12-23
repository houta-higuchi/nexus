using Microsoft.EntityFrameworkCore;
using Nexus.EntityFrameworkCore.PostgreSql.Diagnostics;
using Npgsql;
using Xunit;

namespace Nexus.EntityFrameworkCore.Tests.Diagnostics;

public class PostgreSqlErrorTests
{
    public PostgreSqlErrorTests()
    {
    }

    [Fact]
    public void A_wrapped_unique_violation_is_recognized_without_replacing_the_exception()
    {
        var cause = new PostgresException("conflict", "ERROR", "ERROR", "23505");
        var failure = new DbUpdateException("save", new InvalidOperationException("command", cause));

        Assert.Equal(DatabaseError.UniqueViolation, PostgreSqlErrors.Classify(failure));
        Assert.Same(cause, failure.GetBaseException());
    }

    [Theory]
    [InlineData("23503", DatabaseError.ForeignKeyViolation)]
    [InlineData("23502", DatabaseError.NotNullViolation)]
    [InlineData("40P01", DatabaseError.Deadlock)]
    [InlineData("08006", DatabaseError.Unavailable)]
    [InlineData("57P03", DatabaseError.Unavailable)]
    [InlineData("23514", DatabaseError.Unknown)]
    public void Classification_uses_sqlstate_instead_of_error_message(string sqlState, DatabaseError expected)
    {
        var cause = new PostgresException("duplicate key", "ERROR", "ERROR", sqlState);
        Assert.Equal(expected, PostgreSqlErrors.Classify(new DbUpdateException("save", cause)));
    }

    [Fact]
    public void Driver_connection_failures_and_optimistic_writes_remain_distinct_from_unknown_errors()
    {
        Assert.Equal(DatabaseError.Unavailable, PostgreSqlErrors.Classify(
            new NpgsqlException("network", new IOException())));
        Assert.Equal(DatabaseError.ConcurrencyConflict, PostgreSqlErrors.Classify(
            new DbUpdateConcurrencyException()));
        Assert.Equal(DatabaseError.ConcurrencyConflict, PostgreSqlErrors.Classify(
            new Volo.Abp.Data.AbpDbConcurrencyException("stale")));
        Assert.Equal(DatabaseError.Unknown, PostgreSqlErrors.Classify(new NpgsqlException("23505")));
        Assert.Equal(DatabaseError.Unknown, PostgreSqlErrors.Classify(new InvalidOperationException("23505")));
    }
}
