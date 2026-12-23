using Microsoft.Extensions.Configuration;
using Testcontainers.PostgreSql;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal static class IamDatabase
{
    internal static PostgreSqlContainer Create() =>
        new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();

    internal static async Task StartAsync(PostgreSqlContainer database, IConfiguration settings)
    {
        await database.StartAsync();
        settings["ConnectionStrings:Default"] = database.GetConnectionString();
        settings["AdminPassword"] = "Z!" + Guid.NewGuid();
        settings["Issuer"] = "https://sso.example.org/";
        foreach (var code in new[] { "IAM", "File" })
        {
            settings[code + ":Home"] = $"https://{code}.example.org/";
            settings[code + ":Secret"] = Guid.NewGuid().ToString("N");
        }
        await DbMigrator.Bootstrap.RunAsync(settings);
    }
}
