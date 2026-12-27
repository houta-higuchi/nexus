using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Nexus.File.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Nexus.File.IntegrationTests.Tags;

public sealed class ScopedTagMigrationTests
{
    public ScopedTagMigrationTests()
    {
    }

    [Fact]
    public async Task Upgrade_keeps_legacy_ids_and_enforces_exact_identity_even_for_null_scope()
    {
        await using var database = new PostgreSqlBuilder().WithImage("postgres:16-alpine")
            .WithDatabase("scoped_tags").Build();
        await database.StartAsync();
        await using var db = new FileDbContextFactory().CreateDbContext([]);
        db.Database.SetConnectionString(database.GetConnectionString());
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, m => m.EndsWith("_ScopedTagValues", StringComparison.Ordinal));
        Assert.True(index > 0);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(migrations[index - 1]);
        var category = Guid.NewGuid();
        var legacy = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Tags" ("Id", "Name", "NormalizedName", "Type", "IsEnabled")
                VALUES ({category}, 'Barcode', 'BARCODE', 'Category', true);
            INSERT INTO "TagValues" ("Id", "TagId", "Type", "Value", "IsEnabled")
                VALUES ({legacy}, {category}, 'Category', 'SN001', false);
            """);
        await migrator.MigrateAsync(migrations[index]);
        var old = await db.TagValues.AsNoTracking().SingleAsync(t => t.Id == legacy);
        Assert.Null(old.ScopeId);
        Assert.False(old.IsEnabled);
        Assert.Equal("SN001", old.Value);
        await migrator.MigrateAsync(migrations[index - 1]);
        await migrator.MigrateAsync(migrations[index]);
        Assert.Equal(legacy, (await db.TagValues.SingleAsync()).Id);

        var factory = Guid.NewGuid();
        Task InsertAsync(Guid? scopeId, string value) => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "TagValues" ("Id", "TagId", "Type", "Value", "IsEnabled", "ScopeId")
                VALUES (gen_random_uuid(), {category}, 'Category', {value}, true, {scopeId});
            """);
        await InsertAsync(factory, "SN001");
        await InsertAsync(factory, "sn001");
        await InsertAsync(Guid.NewGuid(), "SN001");
        foreach (var scope in new Guid?[] { null, factory })
            Assert.Equal(PostgresErrorCodes.UniqueViolation,
                (await Assert.ThrowsAsync<PostgresException>(() => InsertAsync(scope, "SN001"))).SqlState);
        Assert.Equal(PostgresErrorCodes.CheckViolation,
            (await Assert.ThrowsAsync<PostgresException>(() => InsertAsync(Guid.Empty, "SN001"))).SqlState);
        var blocked = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(migrations[index - 1]));
        Assert.Equal(PostgresErrorCodes.RaiseException, blocked.SqlState);
        Assert.Equal(4, await db.TagValues.CountAsync());
    }
}
