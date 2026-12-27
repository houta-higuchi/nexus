using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace Nexus.File.IntegrationTests.Fixtures;

internal static class TransferStorage
{
    public static bool UsesS3
    {
        get { return Environment.GetEnvironmentVariable("NEXUS_FILE_TEST_S3") == "1"; }
    }

    public static bool UsesVirtualHost
    {
        get { return UsesS3 && Environment.GetEnvironmentVariable("NEXUS_FILE_TEST_VIRTUAL_HOST") == "1"; }
    }

    private static string Require(string name) =>
        Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name);

    public static string[] WorkerLocation(string section) =>
        [$"{section}:Endpoint", $"{section}:Bucket", $"{section}:Region", $"{section}:AddressingStyle"];

    public static void ConfigureLocation(IConfiguration location)
    {
        var endpoint = new Uri(Require("S3_URL"));
        Assert.True(endpoint.IsLoopback);
        location["Endpoint"] = endpoint.AbsoluteUri;
        location["Bucket"] = Require("S3_BUCKET");
        if (UsesVirtualHost)
        {
            Assert.Equal("localhost", endpoint.Host);
            location["AddressingStyle"] = "VirtualHost";
            location["Region"] = "ap-shanghai";
        }
    }

    public static async Task ConfigureAsync(IConfiguration settings)
    {
        if (!UsesS3) return;
        ConfigureLocation(settings.GetSection("File:S3"));
        settings["File:S3:AccessKey"] = Require("AWS_ACCESS_KEY_ID");
        settings["File:S3:SecretKey"] = Require("AWS_SECRET_ACCESS_KEY");
        settings["File:DiskRoot"] = null;
        await using var db = new NpgsqlConnection(settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        await using var command = new NpgsqlCommand("""
            UPDATE "StorageInstances" SET "Provider"='S3', "RootSetting"='File:S3' WHERE "IsDefault"
            """, db);
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
    }
}
