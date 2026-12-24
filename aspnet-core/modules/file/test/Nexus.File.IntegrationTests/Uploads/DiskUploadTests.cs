using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Nexus.File.HttpApi.Host;
using Nexus.Integration.TestBase.Fixtures;
using Npgsql;
using Xunit;

namespace Nexus.File.IntegrationTests.Uploads;

public sealed class DiskUploadTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("nexus-disk-");

    public DiskUploadTests()
    {
    }

    [Theory]
    [InlineData("Testing", null)]
    [InlineData("Production", "true")]
    public async Task Anonymous_upload_requires_explicit_opt_in_and_a_test_environment(string stage, string? enabled)
    {
        using var settings = new ConfigurationManager();
        settings["ConnectionStrings:File"] = "Host=127.0.0.1;Port=1;Database=unavailable";
        settings["File:AllowAnonymousUpload"] = enabled;
        settings["Nacos:Enabled"] = "false";
        await using var api = await FileHost.CreateAsync(["--environment", stage], settings, web => web.UseTestServer());
        MapIdentityProbe(api);
        await api.StartAsync();
        using var client = api.GetTestClient();
        using var form = Upload();
        using var response = await client.PostAsync("/api/file/files", form);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        using var create = await client.PostAsJsonAsync("/api/file/uploads", new { originalFileName = "a", fileSize = 1 });
        Assert.Equal(HttpStatusCode.Unauthorized, create.StatusCode);
        Assert.Equal("Healthy", await client.GetStringAsync("/health"));
        using var other = await client.GetAsync("/test/authenticated");
        Assert.Equal(HttpStatusCode.Unauthorized, other.StatusCode);
    }

    [Fact]
    public async Task Ordinary_upload_publishes_one_complete_version_and_pending_archive()
    {
        await using var environment = new TestEnvironment();
        using var client = await StartAsync(environment);
        using var form = Upload();
        using var response = await client.PostAsync("/api/file/files", form);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{response.StatusCode} {body}");
        using var result = JsonDocument.Parse(body);
        var json = result.RootElement;
        Assert.Equal("Completed", json.GetProperty("status").GetString());
        Assert.Equal("report.pdf", json.GetProperty("fileName").GetString());
        Assert.Equal(1, json.GetProperty("version").GetInt32());
        Assert.Equal(3, json.GetProperty("size").GetInt64());
        Assert.Equal("Pending", json.GetProperty("archiveStatus").GetString());
        Assert.Equal(DateTimeKind.Utc, json.GetProperty("createdAt").GetDateTime().Kind);

        await using var db = new NpgsqlConnection(environment.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        await using var query = new NpgsqlCommand("""
            SELECT b."ObjectKey", b."Sha256", b."FileSize", v."OriginalFileName", u."Status", t."Status"
            FROM "Files" f JOIN "FileVersions" v ON v."FileId"=f."Id" AND v."Id"=f."CurrentVersionId"
                AND v."VersionNumber"=f."CurrentVersionNumber"
            JOIN "Blobs" b ON v."BlobId"=b."Id"
            JOIN "UploadSessions" u ON u."VersionId"=v."Id" AND u."StorageId"=b."StorageId"
            JOIN "UploadParts" p ON p."UploadId"=u."Id" AND p."PartNumber"=1
                AND p."Size"=b."FileSize" AND p."Sha256"=b."Sha256"
            JOIN "FileTasks" t ON t."FileId"=f."Id" AND t."Type"='Archive'
            WHERE f."Id"=$1 AND v."Id"=$2 AND v."VersionNumber"=1
            """, db);
        query.Parameters.AddWithValue(json.GetProperty("fileId").GetGuid());
        query.Parameters.AddWithValue(json.GetProperty("versionId").GetGuid());
        await using var rows = await query.ExecuteReaderAsync();
        Assert.True(await rows.ReadAsync());
        var key = rows.GetString(0);
        Assert.DoesNotContain("report", key);
        Assert.Equal("abc", await System.IO.File.ReadAllTextAsync(Path.Combine(_root.FullName, key)));
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", rows.GetString(1));
        Assert.Equal(3, rows.GetInt64(2));
        Assert.Equal("report.pdf", rows.GetString(3));
        Assert.Equal("Completed", rows.GetString(4));
        Assert.Equal("Pending", rows.GetString(5));
        Assert.False(await rows.ReadAsync());
        Assert.Equal("Healthy", await client.GetStringAsync("/health"));
        using var other = await client.GetAsync("/test/authenticated");
        Assert.Equal(HttpStatusCode.Unauthorized, other.StatusCode);
    }

    [Fact]
    public async Task Independent_same_name_uploads_publish_two_files_even_for_identical_bytes()
    {
        await using var environment = new TestEnvironment();
        using var client = await StartAsync(environment);
        using var first = Upload();
        using var second = Upload();
        var responses = await Task.WhenAll(client.PostAsync("/api/file/files", first),
            client.PostAsync("/api/file/files", second));
        using var one = responses[0];
        using var two = responses[1];
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        using var a = JsonDocument.Parse(await one.Content.ReadAsStringAsync());
        using var b = JsonDocument.Parse(await two.Content.ReadAsStringAsync());
        Assert.NotEqual(a.RootElement.GetProperty("fileId").GetGuid(), b.RootElement.GetProperty("fileId").GetGuid());

        await using var db = new NpgsqlConnection(environment.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        await using var query = new NpgsqlCommand("""
            SELECT count(DISTINCT f."Id")
            FROM "Files" f JOIN "FileVersions" v ON f."CurrentVersionId"=v."Id" AND v."FileId"=f."Id"
            WHERE f."Name"='report.pdf' AND v."VersionNumber"=1
            """, db);
        Assert.Equal(2L, await query.ExecuteScalarAsync());
        Assert.Single(_root.GetFiles("*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Archive_failure_at_commit_preserves_only_the_merged_session()
    {
        await using var environment = new TestEnvironment();
        using var client = await StartAsync(environment);
        await using var db = new NpgsqlConnection(environment.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        await using var fail = new NpgsqlCommand("""
            CREATE FUNCTION reject_archive() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'archive registration unavailable' USING ERRCODE = '08006';
            END $$;
            CREATE CONSTRAINT TRIGGER archive_unavailable AFTER INSERT ON "FileTasks"
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION reject_archive();
            """, db);
        await fail.ExecuteNonQueryAsync();

        using var form = Upload();
        using var response = await client.PostAsync("/api/file/files", form);
        await using var query = new NpgsqlCommand("""
            SELECT "Status" FROM "UploadSessions" WHERE "VersionId" IS NULL
                AND NOT EXISTS (SELECT FROM "Files") AND NOT EXISTS (SELECT FROM "FileVersions")
                AND NOT EXISTS (SELECT FROM "Blobs") AND NOT EXISTS (SELECT FROM "FileTasks")
            """, db);
        Assert.Equal("Merged", await query.ExecuteScalarAsync());
        Assert.Equal("abc", await System.IO.File.ReadAllTextAsync(
            Assert.Single(_root.GetFiles("*", SearchOption.AllDirectories)).FullName));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Default_storage_must_be_writable()
    {
        await using var environment = new TestEnvironment();
        using var client = await StartAsync(environment);
        await using var db = new NpgsqlConnection(environment.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();

        async Task AssertUnavailableAsync()
        {
            using var form = Upload();
            using var response = await client.PostAsync("/api/file/files", form);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            using var create = await client.PostAsJsonAsync("/api/file/uploads", new { originalFileName = "a", fileSize = 1 });
            Assert.Equal(HttpStatusCode.ServiceUnavailable, create.StatusCode);
            using var createError = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
            Assert.Equal("Nexus.File:DefaultStorageUnavailable",
                createError.RootElement.GetProperty("error").GetProperty("code").GetString());
            using var error = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("Nexus.File:DefaultStorageUnavailable",
                error.RootElement.GetProperty("error").GetProperty("code").GetString());
        }

        var obstruction = Path.Combine(_root.FullName, "blobs");
        await System.IO.File.WriteAllTextAsync(obstruction, "not a directory");
        await AssertUnavailableAsync();
        System.IO.File.Delete(obstruction);
        await using var disable = new NpgsqlCommand("""UPDATE "StorageInstances" SET "Status"='ReadOnly'""", db);
        await disable.ExecuteNonQueryAsync();
        await AssertUnavailableAsync();
        await using var unset = new NpgsqlCommand("""UPDATE "StorageInstances" SET "IsDefault"=false""", db);
        await unset.ExecuteNonQueryAsync();
        await AssertUnavailableAsync();
        Assert.Empty(_root.GetFiles("*", SearchOption.AllDirectories));
        await using var count = new NpgsqlCommand("""SELECT count(*) FROM "Files" """, db);
        Assert.Equal(0L, await count.ExecuteScalarAsync());
    }

    [Fact]
    public async Task New_file_metadata_must_describe_a_valid_new_file_and_preserve_the_original_name()
    {
        await using var environment = new TestEnvironment();
        using var client = await StartAsync(environment);
        using var form = Upload();
        form.Add(new StringContent("""
            {"fileName":"检测报告","description":"出厂","properties":{"device":"CNC1"}}
            """, System.Text.Encoding.UTF8, "application/json"), "metadata");
        using var response = await client.PostAsync("/api/file/files", form);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("检测报告", json.RootElement.GetProperty("fileName").GetString());

        foreach (var invalid in new[] { "{", """{"fileName":""}""", """{"baseVersion":1}""" })
        {
            using var bad = Upload();
            bad.Add(new StringContent(invalid, System.Text.Encoding.UTF8, "application/json"), "metadata");
            using var rejected = await client.PostAsync("/api/file/files", bad);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }
        await using var db = new NpgsqlConnection(environment.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        await using var query = new NpgsqlCommand("""
            SELECT f."Description", f."Properties"->>'device', v."OriginalFileName"
            FROM "Files" f JOIN "FileVersions" v ON v."FileId"=f."Id"
            """, db);
        await using var rows = await query.ExecuteReaderAsync();
        Assert.True(await rows.ReadAsync());
        Assert.Equal("出厂", rows.GetString(0));
        Assert.Equal("CNC1", rows.GetString(1));
        Assert.Equal("report.pdf", rows.GetString(2));
        Assert.False(await rows.ReadAsync());
    }

    [Fact]
    public async Task Multipart_requires_one_file_field_and_no_duplicate_metadata()
    {
        await using var environment = new TestEnvironment();
        using var client = await StartAsync(environment);
        using var missing = new MultipartFormDataContent();
        missing.Add(new StringContent("{}"), "metadata");
        using var repeated = Upload();
        repeated.Add(new ByteArrayContent([1]), "file", "other.pdf");
        using var duplicatedMetadata = Upload();
        duplicatedMetadata.Add(new StringContent("{}"), "metadata");
        duplicatedMetadata.Add(new StringContent("{}"), "metadata");
        foreach (var invalid in new[] { missing, repeated, duplicatedMetadata })
        {
            using var rejected = await client.PostAsync("/api/file/files", invalid);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }
        Assert.Empty(_root.GetFiles("*", SearchOption.AllDirectories));
    }

    public void Dispose() => _root.Delete(true);

    private async Task<HttpClient> StartAsync(TestEnvironment environment)
    {
        await environment.StartPostgreSqlAsync();
        var settings = environment.Settings;
        settings["ConnectionStrings:File"] = settings["ConnectionStrings:Default"];
        settings["Nacos:Enabled"] = "false";
        settings["File:AllowAnonymousUpload"] = "true";
        settings["File:DiskRoot"] = _root.FullName;
        await DbMigrator.Bootstrap.RunAsync(settings, "file");
        var api = await FileHost.CreateAsync(["--environment", "Testing"], settings, web => web.UseTestServer());
        MapIdentityProbe(api);
        await environment.StartHostAsync(api);
        return api.GetTestClient();
    }

    private static void MapIdentityProbe(WebApplication api)
    {
        api.MapGet("/test/authenticated", (HttpContext context) =>
            context.User.Identity?.IsAuthenticated == true ? Results.Ok() : Results.Unauthorized());
    }

    private static MultipartFormDataContent Upload()
    {
        var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent("abc"u8.ToArray()), "file", "report.pdf");
        return form;
    }
}
