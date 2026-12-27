using Microsoft.EntityFrameworkCore;
using Nexus.File.EntityFrameworkCore;
using Nexus.Integration.TestBase.Fixtures;
using Xunit;

namespace Nexus.File.IntegrationTests.Recognition;

public sealed class TagProfileMigrationTests
{
    public TagProfileMigrationTests()
    {
    }

    [Fact]
    public async Task Upgrade_preserves_existing_tags_without_opting_them_into_recognition()
    {
        await using var environment = new TestEnvironment();
        await environment.StartPostgreSqlAsync();
        await using var context = new FileDbContextFactory().CreateDbContext([]);
        context.Database.SetConnectionString(environment.Settings["ConnectionStrings:Default"]);
        await context.Database.MigrateAsync("20261227060000_AssistantFiles");
        var id = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Tags" ("Id", "Name", "NormalizedName", "Type", "IsEnabled", "MergeSource")
            VALUES ({id}, '条码', '条码', 'Category', TRUE, FALSE)
            """);
        await context.Database.MigrateAsync("20261227102447_ScopedTagValues");
        var scopeId = Guid.NewGuid();
        var valueId = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "TagValues" ("Id", "TagId", "Type", "Value", "IsEnabled", "ScopeId")
            VALUES ({valueId}, {id}, 'Category', 'SN001', TRUE, {scopeId})
            """);
        await context.Database.MigrateAsync();
        var tag = await context.Tags.AsNoTracking().SingleAsync(t => t.Id == id);
        Assert.Equal("条码", tag.Name);
        Assert.True(tag.IsEnabled);
        var value = await context.TagValues.AsNoTracking().SingleAsync(v => v.Id == valueId);
        Assert.Equal(scopeId, value.ScopeId);
        Assert.Equal("SN001", value.Value);
        Assert.False(await context.TagRecognitionProfiles.AnyAsync());
    }
}
