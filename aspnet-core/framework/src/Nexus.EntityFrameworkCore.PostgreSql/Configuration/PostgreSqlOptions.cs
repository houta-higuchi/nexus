using Microsoft.EntityFrameworkCore;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace Nexus.EntityFrameworkCore.PostgreSql.Configuration;

public static class PostgreSqlOptions
{
    public static DbContextOptions<TContext> ForDesignTime<TContext>() where TContext : DbContext =>
        new DbContextOptionsBuilder<TContext>().UseNpgsql(Configure).Options;

    // Match ABP's runtime default even when EF tools run without a host.
    internal static void Configure(NpgsqlDbContextOptionsBuilder options) =>
        options.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
}
