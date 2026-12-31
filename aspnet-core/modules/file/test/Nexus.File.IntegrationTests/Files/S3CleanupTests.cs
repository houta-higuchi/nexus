using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Nexus.File.IntegrationTests.Fixtures;
using Npgsql;
using Xunit;

namespace Nexus.File.IntegrationTests.Files;

public sealed class S3CleanupTests : FileApiTestBase
{
    public S3CleanupTests()
    {
    }

    protected override async Task ConfigureStorageAsync()
    {
        var settings = _environment.Settings;
        await TransferStorage.ConfigureAsync(settings);
        settings["File:AllowAnonymousUpload"] = "false";
        settings["File:StorageKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        settings["File:Locations:local:DiskRoot"] = _root.FullName;
    }

    private async Task<T> SqlAsync<T>(string sql, CancellationToken ct = default)
    {
        await using var db = new NpgsqlConnection(_environment.Settings["ConnectionStrings:File"]);
        await db.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, db);
        return (T)(await command.ExecuteScalarAsync(ct))!;
    }

    private sealed class CleanupBucketFactAttribute : FactAttribute
    {
        public CleanupBucketFactAttribute()
        {
            if (!TransferStorage.UsesS3 || Environment.GetEnvironmentVariable("NEXUS_FILE_TEST_CLEANUP") != "1")
                Skip = "需要 Fixtures/run-s3.sh cleanup 的独占回环桶";
        }
    }

    private async Task WaitForAsync(string sql, CancellationToken ct)
    {
        while (!await SqlAsync<bool>(sql, ct)) await Task.Delay(250, ct);
    }

    private async Task RunCleanupAsync(Func<CancellationToken, Task> verify, string interval = "1")
    {
        var settings = _environment.Settings;
        settings["File:Worker:Groups:Cleanup"] = "1";
        settings["File:Worker:PollMilliseconds"] = "250";
        settings["File:Worker:Cleanup:IntervalSeconds"] = interval;
        using var worker = StartMergeWorker(["File:Worker:Groups:Cleanup", "File:Worker:PollMilliseconds",
            "File:Worker:Cleanup:IntervalSeconds", "File:Locations:local:DiskRoot", "File:StorageKey",
            .. TransferStorage.WorkerLocation("File:S3"), "File:S3:AccessKey", "File:S3:SecretKey"]);
        var output = worker.StandardOutput.ReadToEndAsync();
        var errors = worker.StandardError.ReadToEndAsync();
        try
        {
            var wait = int.TryParse(Environment.GetEnvironmentVariable("NEXUS_FILE_TEST_WORKER_SECONDS"), out var seconds)
                ? Math.Clamp(seconds, 60, 900) : 180;
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(wait));
            await verify(limit.Token);
            Assert.False(worker.HasExited, "清理进程提前退出");
        }
        finally
        {
            if (!worker.HasExited) worker.Kill();
            await worker.WaitForExitAsync();
        }
        var records = await output + await errors + await _client.GetStringAsync("/api/file/tasks?type=Cleanup")
            + await SqlAsync<string>("""SELECT json_agg(t)::text FROM "FileTasks" t WHERE "Type"='Cleanup' """);
        foreach (var key in new[] { "File:S3:AccessKey", "File:S3:SecretKey", "File:StorageKey" })
            if (settings[key] is { } value)
                Assert.False(records.Contains(value, StringComparison.Ordinal), "清理记录包含未脱敏凭据");
    }

    [CleanupBucketFact]
    [Trait("NexusSuite", "IsolatedS3")]
    public async Task Worker_cleans_cancelled_and_expired_sessions_across_pages_but_preserves_active_upload_and_orphanAsync()
    {
        Login("alice");
        var cancelled = await CreateAsync(new { }, fileSize: 3);
        var id = cancelled.GetProperty("uploadId").GetGuid();
        var prefix = $"parts/{id:N}/";
        await CleanupBucket.SeedAsync(id);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync(PathOf(cancelled))).StatusCode);
        var orphan = await CleanupBucket.SeedOrphanAsync();

        async Task<Guid> PartAsync()
        {
            var upload = await CreateAsync(new { }, fileSize: 3);
            using var part = new ByteArrayContent("abc"u8.ToArray());
            part.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
            Assert.Equal(HttpStatusCode.NoContent, (await _client.PutAsync(PathOf(upload) + "/parts/1", part)).StatusCode);
            return upload.GetProperty("uploadId").GetGuid();
        }

        var expired = await PartAsync();
        var active = await PartAsync();
        var key = await SqlAsync<string>($"""
            UPDATE "UploadSessions" SET "ExpiresAt"=now() - interval '1 minute' WHERE "Id"='{expired}'
            RETURNING "ObjectKey"
            """);
        await CleanupBucket.CheckAsync(key, true, 1);
        await RunCleanupAsync(ct => WaitForAsync("""
            SELECT count(*) >= 2 FROM "FileTasks" WHERE "Type"='Cleanup' AND "Status"='Completed'
            """, ct));
        var report = await SqlAsync<string>("""
            SELECT "Progress" FROM "FileTasks" WHERE "Type"='Cleanup' AND "Status"='Completed'
            ORDER BY "CreationTime" OFFSET 1 LIMIT 1
            """);
        Assert.Contains(JsonSerializer.Deserialize<JsonElement>(report).GetProperty("Orphans").EnumerateArray(),
            entry => entry.GetProperty("ObjectKey").GetString() == orphan);
        await CleanupBucket.CheckAsync(orphan, false, 1);
        await CleanupBucket.CheckAsync(prefix, false, 0);
        await CleanupBucket.CheckAsync(prefix, true, 0);
        await CleanupBucket.CheckAsync($"parts/{expired:N}/", false, 0);
        await CleanupBucket.CheckAsync(key, true, 0);
        await CleanupBucket.CheckAsync($"parts/{active:N}/", false, 1);
        foreach (var (upload, expected) in new[] { (id, "Cancelled"), (expired, "Expired") })
        {
            var result = await ReadAsync(await _client.GetAsync($"/api/file/uploads/{upload}"));
            Assert.Equal(expected, result.GetProperty("status").GetString());
        }
        var receipt = await ReadAsync(await _client.PostAsync($"/api/file/uploads/{active}/complete", null));
        Assert.Equal("abc", await _client.GetStringAsync($"/api/file/files/{receipt.GetProperty("fileId")}/download"));
    }

    [CleanupBucketFact]
    [Trait("NexusSuite", "IsolatedS3")]
    public async Task Denied_deletion_preserves_shared_blob_for_retry_and_does_not_block_another_instanceAsync()
    {
        Login("alice");
        const string storages = "/api/file/storages";
        const string files = "/api/file/files";
        const string bin = "/api/file/recycle-bin";
        var first = (await UploadAsync("shared", new { })).GetProperty("fileId").GetGuid();
        var second = (await UploadAsync("shared", new { })).GetProperty("fileId").GetGuid();
        var key = await SqlAsync<string>("""SELECT "ObjectKey" FROM "Blobs" """);
        var remote = await SqlAsync<Guid>("""SELECT "StorageId" FROM "Blobs" """);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{files}/{first}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{files}/{second}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{bin}/{first}")).StatusCode);
        Assert.True(await SqlAsync<bool>("""SELECT "UnreferencedAt" IS NULL FROM "Blobs" """));
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync($"{bin}/{second}/restore", null)).StatusCode);
        Assert.Equal("shared", await _client.GetStringAsync($"{files}/{second}/download"));
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{files}/{second}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{bin}/{second}")).StatusCode);
        Assert.True(await SqlAsync<bool>("""SELECT "UnreferencedAt" IS NOT NULL FROM "Blobs" """));

        var disk = await ReadAsync(await _client.PostAsJsonAsync(storages, new { provider = "Disk", name = "local", location = "local" }));
        var local = disk.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync($"{storages}/{local}/default", null)).StatusCode);
        var copy = (await UploadAsync("local", new { })).GetProperty("fileId").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{files}/{copy}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{bin}/{copy}")).StatusCode);
        var localKey = await SqlAsync<string>($"""SELECT "ObjectKey" FROM "Blobs" WHERE "StorageId"='{local}' """);
        var path = Path.Combine(_root.FullName, localKey);
        Assert.True(System.IO.File.Exists(path));
        var live = (await UploadAsync("live", new { })).GetProperty("fileId").GetGuid();

        async Task RotateAsync(string secretKey)
        {
            var accessKey = _environment.Settings["File:S3:AccessKey"];
            Assert.Equal(HttpStatusCode.NoContent, (await _client.PutAsJsonAsync($"{storages}/{remote}", new { accessKey, secretKey })).StatusCode);
        }

        await SqlAsync<int>("""UPDATE "Blobs" SET "UnreferencedAt"=now() - interval '23 hours' WHERE "UnreferencedAt" IS NOT NULL; SELECT 1""");
        await RunCleanupAsync(async ct =>
        {
            await WaitForAsync("""SELECT EXISTS(SELECT FROM "FileTasks" WHERE "Type"='Cleanup' AND "Status"='Completed')""", ct);
            Assert.Equal("shared", await CleanupBucket.ReadAsync(key));
            Assert.True(System.IO.File.Exists(path));
            await RotateAsync(Guid.NewGuid().ToString("N"));
            // 两项截止时间同时推进，避免轮询在换密钥和修改 Blob 时间之间开始新一轮检查。
            await SqlAsync<int>("""
                UPDATE "Blobs" SET "UnreferencedAt"=now() - interval '24 hours' WHERE "UnreferencedAt" IS NOT NULL;
                UPDATE "FileTasks" SET "CreationTime"=now() - interval '2 hours' WHERE "Type"='Cleanup';
                SELECT 1
                """);
            await WaitForAsync("""SELECT EXISTS(SELECT FROM "FileTasks" WHERE "Type"='Cleanup' AND "RetryCount">0)""", ct);
            Assert.False(System.IO.File.Exists(path));
            Assert.True(await SqlAsync<bool>($"""SELECT "Deleting" FROM "Blobs" WHERE "StorageId"='{remote}' """));
            Assert.Equal("shared", await CleanupBucket.ReadAsync(key));
            Assert.Equal("live", await _client.GetStringAsync($"{files}/{live}/download"));
            await RotateAsync(_environment.Settings["File:S3:SecretKey"]!);
            var retry = await SqlAsync<Guid>("""
                UPDATE "FileTasks" SET "AvailableAt"=now() WHERE "Type"='Cleanup' AND "RetryCount">0
                    AND "LastError"='IOException' AND "Status"='Pending' RETURNING "Id"
                """);
            await WaitForAsync($"""SELECT "Status"='Completed' FROM "FileTasks" WHERE "Id"='{retry}' """, ct);
        }, interval: "3600");
        await CleanupBucket.CheckAsync(key, false, 0);
        Assert.Single((await ReadAsync(await _client.GetAsync(files))).GetProperty("items").EnumerateArray());
        Assert.Equal(1L, await SqlAsync<long>("""SELECT count(*) FROM "Blobs" """));
        Assert.Equal("live", await _client.GetStringAsync($"{files}/{live}/download"));
    }
}
