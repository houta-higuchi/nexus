using System.Net;
using System.Security.Cryptography;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Nexus.File.HttpApi.Host;
using Nexus.Integration.TestBase.Fixtures;
using Npgsql;
using Xunit;

namespace Nexus.File.IntegrationTests.Uploads;

public sealed class ResumableTests : IAsyncLifetime
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("nexus-resume-");
    private readonly TestEnvironment _environment = new TestEnvironment();
    private WebApplication? _api;

    public ResumableTests()
    {
    }

    [Fact]
    public async Task Ordinary_file_above_default_server_and_form_limits_reaches_storage()
    {
        using var client = await StartAsync();
        using var form = new MultipartFormDataContent();
        await using var large = new FileStream(Path.Combine(_root.FullName, "source"), FileMode.CreateNew,
            FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.DeleteOnClose);
        large.SetLength(129 * 1024 * 1024);
        form.Add(new StreamContent(large), "file", "large.bin");
        using var response = await client.PostAsync("/api/file/files", form);
        Assert.Equal(135_266_304, (await JsonAsync(response)).GetProperty("size").GetInt64());
    }

    [Fact]
    public async Task Parallel_parts_survive_restart_and_only_missing_parts_are_sent_again()
    {
        using var before = await StartAsync();
        const int partSize = 8_388_608;
        const long size = 1_073_741_824;
        var buffer = new byte[partSize];
        using var expected = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (var i = 1; i <= 128; i++)
        {
            Array.Fill(buffer, (byte)i);
            expected.AppendData(buffer);
        }
        var hash = Convert.ToHexString(expected.GetHashAndReset());
        var path = await CreateAsync(before, size, hash);
        var first = await before.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal("Uploading", first.GetProperty("status").GetString());
        Assert.Equal(partSize, first.GetProperty("partSize").GetInt64());
        Assert.Empty(first.GetProperty("receivedParts").EnumerateArray());

        async Task SendAsync(HttpClient client, IEnumerable<int> numbers)
        {
            await Parallel.ForEachAsync(numbers, new ParallelOptions { MaxDegreeOfParallelism = 4 },
                async (number, ct) =>
                {
                    var bytes = new byte[partSize];
                    Array.Fill(bytes, (byte)number);
                    await PutAsync(client, path, number, bytes, HttpStatusCode.NoContent, ct);
                });
        }

        await SendAsync(before, [128, 2, 4, 3]);
        using var after = await StartAsync();
        var resumed = await after.GetFromJsonAsync<JsonElement>(path);
        var ranges = resumed.GetProperty("receivedParts").EnumerateArray().Select(range =>
            (range.GetProperty("start").GetInt32(), range.GetProperty("end").GetInt32())).ToArray();
        Assert.Equal([(2, 4), (128, 128)], ranges);
        await SendAsync(after, Enumerable.Range(1, 128).Where(i => !ranges.Any(r => i >= r.Item1 && i <= r.Item2)));
        var ready = await after.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal("Uploaded", ready.GetProperty("status").GetString());
        using var response = await after.PostAsync(path + "/complete", null);
        var result = await JsonAsync(response);
        Assert.Equal("Completed", result.GetProperty("status").GetString());
        Assert.Equal("report", result.GetProperty("fileName").GetString());
        Assert.Equal(size, result.GetProperty("size").GetInt64());
        Assert.Equal(1, result.GetProperty("version").GetInt32());
        var blob = Assert.Single(_root.GetDirectories("blobs").Single().GetFiles("*", SearchOption.AllDirectories));
        Assert.Equal(size, blob.Length);
        await using var stored = blob.OpenRead();
        Assert.Equal(hash, Convert.ToHexString(await SHA256.HashDataAsync(stored)));
        var lookup = await after.GetFromJsonAsync<JsonElement>(path);
        Assert.True(JsonElement.DeepEquals(result, lookup));
        using var repeat = await after.PostAsync(path + "/complete", null);
        Assert.True(JsonElement.DeepEquals(result, await JsonAsync(repeat)));
    }

    private static async Task<string> CreateAsync(HttpClient client, long fileSize, string? sha256 = null)
    {
        using var response = await client.PostAsJsonAsync("/api/file/uploads",
            new { originalFileName = "report.bin", fileSize, sha256, metadata = new { fileName = "report" } });
        var session = await JsonAsync(response);
        return "/api/file/uploads/" + session.GetProperty("uploadId").GetGuid();
    }

    private static async Task PutAsync(HttpClient client, string path, int number, byte[] bytes,
        HttpStatusCode expected, CancellationToken ct = default)
    {
        using var part = new ByteArrayContent(bytes);
        part.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        using var response = await client.PutAsync($"{path}/parts/{number}", part, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        Assert.True(expected == response.StatusCode, $"Part {number}: {response.StatusCode} {body}");
        if (expected == HttpStatusCode.NoContent) Assert.Empty(body);
    }

    [Fact]
    public async Task Part_replay_is_immutable_and_does_not_extend_idle_deadline()
    {
        using var client = await StartAsync();
        var path = await CreateAsync(client, 8_388_611);
        var initial = await client.GetFromJsonAsync<JsonElement>(path);
        await PutAsync(client, path, 0, [1], HttpStatusCode.BadRequest);
        await PutAsync(client, path, 3, [1], HttpStatusCode.BadRequest);
        await PutAsync(client, path, 1, [1, 2, 3], HttpStatusCode.BadRequest);
        await PutAsync(client, path, 2, [1, 2], HttpStatusCode.BadRequest);
        await PutAsync(client, path, 2, [1, 2, 3, 4], HttpStatusCode.BadRequest);
        Assert.True(JsonElement.DeepEquals(initial, await client.GetFromJsonAsync<JsonElement>(path)));

        await Task.WhenAll(Enumerable.Range(1, 4).Select(_ =>
            PutAsync(client, path, 2, [1, 2, 3], HttpStatusCode.NoContent)));
        var accepted = await client.GetFromJsonAsync<JsonElement>(path);
        Assert.True(accepted.GetProperty("expiresAt").GetDateTime() > initial.GetProperty("expiresAt").GetDateTime());
        await PutAsync(client, path, 2, [1, 2, 3], HttpStatusCode.NoContent);
        await PutAsync(client, path, 2, [3, 2, 1], HttpStatusCode.Conflict);
        Assert.True(JsonElement.DeepEquals(accepted, await client.GetFromJsonAsync<JsonElement>(path)));
        var persisted = Assert.Single(_root.GetFiles("*", SearchOption.AllDirectories));
        Assert.Equal(new byte[] { 1, 2, 3 }, await System.IO.File.ReadAllBytesAsync(persisted.FullName));
    }

    [Fact]
    public async Task Missing_or_corrupt_content_cannot_be_published()
    {
        using var client = await StartAsync();
        var path = await CreateAsync(client, 3, new string('0', 64));
        using var missing = await client.PostAsync(path + "/complete", null);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        await PutAsync(client, path, 1, [1, 2, 3], HttpStatusCode.NoContent);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var mismatch = await client.PostAsync(path + "/complete", null);
            Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);
            var state = await client.GetFromJsonAsync<JsonElement>(path);
            Assert.Equal("Uploaded", state.GetProperty("status").GetString());
        }
        Assert.Empty(_root.GetDirectories("blobs").SelectMany(d => d.GetFiles("*", SearchOption.AllDirectories)));
        await AssertUnpublishedAsync();
    }

    private async Task AssertUnpublishedAsync()
    {
        await using var db = new NpgsqlConnection(_environment.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        await using var count = new NpgsqlCommand("""
            SELECT (SELECT count(*) FROM "Files") + (SELECT count(*) FROM "FileVersions")
                + (SELECT count(*) FROM "Blobs") + (SELECT count(*) FROM "FileTasks")
            """, db);
        Assert.Equal(0L, await count.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Cancellation_seals_the_session_and_keeps_staging_identifiable()
    {
        using var client = await StartAsync();
        var path = await CreateAsync(client, 3);
        await PutAsync(client, path, 1, [1, 2, 3], HttpStatusCode.NoContent);
        using var cancelled = await client.DeleteAsync(path);
        Assert.Equal(HttpStatusCode.NoContent, cancelled.StatusCode);
        Assert.Empty(await cancelled.Content.ReadAsByteArrayAsync());
        await PutAsync(client, path, 1, [1, 2, 3], HttpStatusCode.Conflict);
        using var rejected = await client.PostAsync(path + "/complete", null);
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        var state = await client.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal("Cancelled", state.GetProperty("status").GetString());
        await AssertUnpublishedAsync();

        await using var db = new NpgsqlConnection(_environment.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        await using var query = new NpgsqlCommand("""
            SELECT p."ObjectKey" FROM "UploadSessions" s JOIN "UploadParts" p ON p."UploadId" = s."Id"
            WHERE s."Id" = $1 AND s."Status" = 'Cancelled' AND s."VersionId" IS NULL
            """, db);
        query.Parameters.AddWithValue(state.GetProperty("uploadId").GetGuid());
        var key = Assert.IsType<string>(await query.ExecuteScalarAsync());
        Assert.True(System.IO.File.Exists(Path.Combine(_root.FullName, key)));
    }

    private async Task<HttpClient> StartAsync()
    {
        var settings = _environment.Settings;
        if (_api == null)
        {
            await _environment.StartPostgreSqlAsync();
            settings["ConnectionStrings:File"] = settings["ConnectionStrings:Default"];
            settings["Nacos:Enabled"] = "false";
            settings["File:AllowAnonymousUpload"] = "true";
            settings["File:DiskRoot"] = _root.FullName;
            await DbMigrator.Bootstrap.RunAsync(settings, "file");
        }
        else
        {
            await _api.StopAsync();
            await _api.DisposeAsync();
        }

        _api = await FileHost.CreateAsync(["--environment", "Testing", "--urls", "http://127.0.0.1:0"], settings);
        await _api.StartAsync();
        return new HttpClient { BaseAddress = new Uri(_api.Urls.Single()) };
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{response.StatusCode}: {text}");
        using var json = JsonDocument.Parse(text);
        return json.RootElement.Clone();
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (_api != null)
        {
            await _api.StopAsync();
            await _api.DisposeAsync();
        }
        await _environment.DisposeAsync();
        _root.Delete(true);
    }
}
