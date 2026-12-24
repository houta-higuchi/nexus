using Microsoft.Extensions.Configuration;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;
using DbBootstrap = Nexus.DbMigrator.Bootstrap;

namespace Nexus.File.IntegrationTests.Bootstrap;

public sealed class MigrationTests
{
    public MigrationTests()
    {
    }

    [Fact]
    public async Task File_migrates_an_empty_database_once_without_Iam_configuration()
    {
        await using var database = new PostgreSqlBuilder().WithImage("postgres:16-alpine")
            .WithDatabase("nexus_file").Build();
        await database.StartAsync();
        using var settings = new ConfigurationManager();
        settings["ConnectionStrings:File"] = database.GetConnectionString();

        await DbBootstrap.RunAsync(settings, "file");
        await using var connection = new NpgsqlConnection(database.GetConnectionString());
        await connection.OpenAsync();
        await using var query = new NpgsqlCommand(
            """SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY "MigrationId" """, connection);
        var migrations = await ReadMigrationsAsync(query);
        Assert.Contains(migrations, name => name.EndsWith("_InitialFile", StringComparison.Ordinal));

        await DbBootstrap.RunAsync(settings, "file");
        Assert.Equal(migrations, await ReadMigrationsAsync(query));
    }

    private static async Task<List<string>> ReadMigrationsAsync(NpgsqlCommand query)
    {
        var names = new List<string>();
        await using var rows = await query.ExecuteReaderAsync();
        while (await rows.ReadAsync()) names.Add(rows.GetString(0));
        return names;
    }
}
