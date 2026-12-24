using Microsoft.Extensions.Configuration;
using Testcontainers.PostgreSql;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal static class IamDatabase
{
    internal static async Task StartAsync(PostgreSqlContainer database, IConfiguration settings)
    {
        await database.StartAsync();
        settings["ConnectionStrings:Default"] = database.GetConnectionString();
        await InitializeAsync(settings);
    }

    internal static Task InitializeAsync(IConfiguration settings)
    {
        settings["AdminPassword"] = "Z!" + Guid.NewGuid();
        settings["Issuer"] = "https://sso.example.org/";
        foreach (var code in new[] { "IAM", "File" })
        {
            settings[code + ":Home"] = $"https://{code}.example.org/";
            settings[code + ":Secret"] = Guid.NewGuid().ToString("N");
        }
        return DbMigrator.Bootstrap.RunAsync(settings);
    }
}
