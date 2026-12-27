using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Nexus.File.IntegrationTests.Fixtures;
using Nexus.File.Worker;
using Npgsql;
using Xunit;

namespace Nexus.File.IntegrationTests.Tasks;

public sealed class RecoveryTests : FileApiTestBase
{
    public RecoveryTests()
    {
    }

    protected override Task ConfigureStorageAsync()
    {
        _environment.Settings["File:AsyncUploadCompletion"] = "true";
        return TransferStorage.ConfigureAsync(_environment.Settings);
    }

    private async Task<JsonElement[]> ItemsAsync(string path) =>
        (await ReadAsync(await _client.GetAsync("/api/file/" + path))).GetProperty("items").EnumerateArray().ToArray();

    private static async Task UntilAsync(Func<Task<bool>> ready)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        while (!await ready()) await Task.Delay(100, limit.Token);
    }

    [Fact]
    public async Task Two_apis_resume_a_checkpointed_merge_once_after_worker_loss_and_takeover()
    {
        Login("alice");
        var settings = _environment.Settings;
        var tag = await ReadAsync(await _client.PostAsJsonAsync("/api/file/tags", new { name = "旧", type = "Normal" }));
        var folder = await ReadAsync(await _client.PostAsJsonAsync("/api/file/directories", new { name = "根" }));
        var directoryId = folder.GetProperty("id").GetGuid();
        var rule = await ReadAsync(await _client.PostAsJsonAsync("/api/file/archive-rules",
            new { name = "规则", rootDirectoryId = directoryId, tagIds = new[] { tag.GetProperty("id") }, isEnabled = true }));
        var tags = new[] { new { name = "旧" } };
        var initial = await UploadAsync("v1", new { directoryId, tags });
        var id = initial.GetProperty("fileId").GetGuid();
        var path = PathOf(await CreateAsync(new { fileId = id, baseVersion = 1, requestId = "append" }, fileSize: 2));
        using var content = new ByteArrayContent("v2"u8.ToArray());
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PutAsync(path + "/parts/1", content)).StatusCode);
        await ReadAsync(await _client.PostAsync(path + "/complete", null), HttpStatusCode.Accepted);

        // 在合并进度提交后、版本事务提交前阻塞真实子进程。
        await using var db = new NpgsqlConnection(settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        async Task<object?> QueryAsync(string sql)
        {
            await using var command = new NpgsqlCommand(sql, db);
            return await command.ExecuteScalarAsync();
        }
        await QueryAsync("""
            CREATE FUNCTION hold_version() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN PERFORM pg_advisory_xact_lock(7119, 1); RETURN NEW; END $$;
            CREATE TRIGGER block_version BEFORE INSERT ON "FileVersions" FOR EACH ROW EXECUTE FUNCTION hold_version();
            SELECT pg_advisory_lock(7119, 1);
            """);
        settings["File:Worker:LeaseSeconds"] = "3";
        settings["File:Worker:PollMilliseconds"] = "100";
        settings["File:Worker:Groups:UploadMerge"] = "1";
        using var process = StartMergeWorker("File:Worker:LeaseSeconds", "File:DiskRoot", "File:S3:Endpoint",
            "File:S3:Bucket", "File:S3:AccessKey", "File:S3:SecretKey", "File:S3:Region", "File:S3:AddressingStyle");
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        try
        {
            await UntilAsync(async () =>
            {
                Assert.False(process.HasExited);
                return await QueryAsync("SELECT EXISTS (SELECT FROM pg_locks WHERE classid=7119 AND NOT granted)") is true;
            });
        }
        finally
        {
            if (!process.HasExited) process.Kill();
            await process.WaitForExitAsync();
            await Task.WhenAll(output, errors);
            await QueryAsync("SELECT pg_advisory_unlock(7119, 1)");
        }

        var replica = await StartApiAsync();
        using var retry = replica.GetTestClient();
        retry.DefaultRequestHeaders.Authorization = _client.DefaultRequestHeaders.Authorization;
        Assert.Equal("Merged", (await ReadAsync(await retry.GetAsync(path))).GetProperty("status").GetString());
        await ReadAsync(await retry.PostAsync(path + "/complete", null), HttpStatusCode.Accepted);
        await ReadAsync(await _client.PatchAsJsonAsync("/api/file/tags/" + tag.GetProperty("id"), new { name = "新" }));
        var task = await ReadAsync(await retry.PostAsJsonAsync("/api/file/tasks/batch",
            new { operation = "Delete", fileIds = new[] { id } }), HttpStatusCode.Accepted);
        var job = "/api/file/tasks/" + task.GetProperty("taskId");
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync(job + "/cancel", null)).StatusCode);
        await QueryAsync("""UPDATE "UploadSessions" SET "ExpiresAt"=now() WHERE "Status"='Completed'""");
        foreach (var group in new[] { "Archive", "Recalculate", "BatchFiles", "Cleanup" })
            settings["File:Worker:Groups:" + group] = "1";
        settings["File:Worker:Cleanup:IntervalSeconds"] = "1";
        using var successor = await FileWorker.CreateAsync([], settings);
        await successor.StartAsync();
        try
        {
            await UntilAsync(async () =>
            {
                var tasks = await ItemsAsync("tasks");
                var merge = Assert.Single(tasks, t => t.GetProperty("type").GetString() == "UploadMerge");
                Assert.NotEqual("Completed", merge.GetProperty("status").GetString());
                return merge.GetProperty("status").GetString() == "Failed" && tasks.Any(t => t.GetProperty("type").GetString() == "Cleanup" &&
                    t.GetProperty("status").GetString() == "Completed") &&
                    tasks.All(t => t.GetProperty("type").GetString() is "UploadMerge" or "Cleanup" ||
                        t.GetProperty("status").GetString() is "Completed" or "Cancelled");
            });
            Assert.Equal("Cancelled", (await ReadAsync(await retry.GetAsync(job))).GetProperty("status").GetString());
            // Merged 后接管不自动发布。客户端确认后两台 API 并发重试，复用同一个结果。
            var pending = await ReadAsync(await retry.GetAsync(path));
            Assert.Equal("Merged", pending.GetProperty("status").GetString());
            Assert.False(string.IsNullOrEmpty(pending.GetProperty("completionError").GetString()));
            Assert.Single(await ItemsAsync($"files/{id}/versions"));
            var attempts = await Task.WhenAll(retry.PostAsync(path + "/complete", null),
                _client.PostAsync(path + "/complete", null));
            var published = await ReadAsync(attempts[0]);
            Assert.True(JsonElement.DeepEquals(published, await ReadAsync(attempts[1])));
            Assert.Equal(2, published.GetProperty("version").GetInt32());
            Assert.True(JsonElement.DeepEquals(published, await ReadAsync(await _client.GetAsync("/api/file/uploads/by-request/append"))));
            var file = $"files/{id}";
            Assert.Equal(2, (await ItemsAsync(file + "/versions")).Length);
            Assert.Equal("v1", await retry.GetStringAsync($"/api/file/{file}/versions/{initial.GetProperty("versionId")}/download"));
            Assert.Equal("v2", await _client.GetStringAsync($"/api/file/{file}/download"));
            var sources = await ItemsAsync(file + "/sources");
            Assert.Equal(2, sources.Length);
            Assert.Contains(sources, s => s.GetProperty("directoryId").GetGuid() == directoryId);
            var source = Assert.Single(sources, s => s.GetProperty("directoryName").GetString() == "新");
            Assert.Equal(rule.GetProperty("id").GetGuid(), source.GetProperty("ruleId").GetGuid());
        }
        finally
        {
            await successor.StopAsync();
        }
    }
}
