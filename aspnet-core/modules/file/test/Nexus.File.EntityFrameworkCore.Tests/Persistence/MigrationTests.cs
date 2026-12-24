using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Nexus.File.EntityFrameworkCore.Tests.Persistence;

public sealed class MigrationTests
{
    public MigrationTests()
    {
    }

    [Fact]
    public void Offline_postgresql_model_matches_the_migration_snapshot()
    {
        using var db = new FileDbContextFactory().CreateDbContext([]);
        Assert.True(db.Database.IsNpgsql());
        Assert.NotEmpty(db.Database.GetMigrations());
        Assert.False(db.Database.HasPendingModelChanges());
    }
}
