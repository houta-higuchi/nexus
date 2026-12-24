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

    public static async Task ConfigureAsync(IConfiguration settings)
    {
        if (!UsesS3) return;
        static string Require(string name) =>
            Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name);

        var endpoint = new Uri(Require("S3_URL"));
        Assert.True(endpoint.IsLoopback);
        settings["File:S3:Endpoint"] = endpoint.AbsoluteUri;
        settings["File:S3:Bucket"] = Require("S3_BUCKET");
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
