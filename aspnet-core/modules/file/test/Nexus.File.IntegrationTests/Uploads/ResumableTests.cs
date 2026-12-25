using Nexus.File.IntegrationTests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Nexus.File.Worker;
using Nexus.File.Storage;
using Nexus.File.Storage.Providers;
using Volo.Abp.Domain.Repositories;
using Nexus.File.Uploads;
using Nexus.File.Tasks;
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
    public async Task Cancelled_delete_preserves_the_object_for_a_later_idempotent_retry()
    {
        using var client = await StartAsync();
        var path = await CreateAsync(client, 3);
        await PutAsync(client, path, 1, [1, 2, 3], HttpStatusCode.NoContent);
        await WithUploadAsync(async (provider, storage, _, parts) =>
        {
            var key = Assert.Single(parts).ObjectKey!;
            using var stop = new CancellationTokenSource();
            stop.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.DeleteAsync(storage, key, stop.Token));
            await using (var stream = await provider.OpenReadAsync(storage, key, 0, 3, default))
                Assert.Equal(1, stream.ReadByte());
            await provider.DeleteAsync(storage, key, default);
            await provider.DeleteAsync(storage, key, default);
        });
    }

    [Fact]
    public async Task Synchronous_takeover_verifies_then_rebuilds_an_interrupted_merge()
    {
        using var client = await StartAsync();
        var path = await CreateAsync(client, 3);
        await PutAsync(client, path, 1, [1, 2, 3], HttpStatusCode.NoContent);
        // 模拟旧 API 在提交合并状态后、写入对象前退出。
        await ExecuteAsync("""UPDATE "UploadSessions" SET "Status" = 'Merging' """);
        using var restarted = await StartAsync();
        var interrupted = await restarted.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal("Nexus.File:UploadUnavailable", interrupted.GetProperty("completionError").GetString());
        var completed = await JsonAsync(await restarted.PostAsync(path + "/complete", null));
        Assert.Equal("Completed", completed.GetProperty("status").GetString());
        await AssertObjectAsync([1, 2, 3]);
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
        if (!TransferStorage.UsesS3)
        {
            var blob = Assert.Single(_root.GetDirectories("blobs").Single().GetFiles("*", SearchOption.AllDirectories));
            Assert.Equal(size, blob.Length);
        }
        await WithUploadAsync(async (provider, storage, session, _) =>
        {
            await using var stored = await provider.OpenReadAsync(storage, session.ObjectKey, 0, size, default);
            Assert.Equal(hash, Convert.ToHexString(await SHA256.HashDataAsync(stored)));
        });
        var lookup = await after.GetFromJsonAsync<JsonElement>(path);
        Assert.True(JsonElement.DeepEquals(result, lookup));
        using var repeat = await after.PostAsync(path + "/complete", null);
        Assert.True(JsonElement.DeepEquals(result, await JsonAsync(repeat)));
    }

    [Fact]
    public async Task Provider_exposes_only_the_requested_tail_even_if_consumer_reads_to_eof()
    {
        using var client = await StartAsync();
        var path = await CreateAsync(client, 10);
        await PutAsync(client, path, 1, "1234567890"u8.ToArray(), HttpStatusCode.NoContent);
        using var completed = await client.PostAsync(path + "/complete", null);
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
        await WithUploadAsync(async (provider, storage, session, _) =>
        {
            using var reads = new S3Requests();
            await using var tail = await provider.OpenReadAsync(storage, session.ObjectKey, 7, 3, default);
            using var result = new MemoryStream();
            await tail.CopyToAsync(result);
            Assert.Equal("890"u8.ToArray(), result.ToArray());
            reads.AssertRange("bytes=7-9", 3);
        });
    }

    [Fact]
    public async Task Restart_after_publication_preserves_archive_but_does_not_publish_uploaded_parts()
    {
        using var before = await StartAsync();
        var path = await CreateAsync(before, 3);
        await PutAsync(before, path, 1, [1, 2, 3], HttpStatusCode.NoContent);
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent([1, 2, 3]), "file", "report.bin");
        var published = await JsonAsync(await before.PostAsync("/api/file/files", form));
        using var after = await StartAsync();
        Assert.Equal(1, published.GetProperty("version").GetInt32());
        Assert.Equal("Pending", published.GetProperty("archiveStatus").GetString());
        using var worker = await FileWorker.CreateAsync([], _environment.Settings);
        await using var scope = worker.Services.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<FileTaskQueue>();
        var task = Assert.Single(await queue.ClaimAsync(FileTaskGroup.Archive, 2, TimeSpan.FromMinutes(1), default));
        Assert.Equal(published.GetProperty("fileId").GetGuid(), task.TargetId);
        Assert.Equal("Uploaded", (await after.GetFromJsonAsync<JsonElement>(path)).GetProperty("status").GetString());
        var second = await JsonAsync(await after.PostAsync(path + "/complete", null));
        Assert.Equal(1, second.GetProperty("version").GetInt32());
        Assert.NotEqual(task.TargetId, second.GetProperty("fileId").GetGuid());
    }

    [Fact]
    public async Task Request_replay_finds_the_same_session_and_its_independent_completed_result()
    {
        using var client = await StartAsync();
        const string byRequest = "/api/file/uploads/by-request/report-1";
        var creation = new { originalFileName = "report", fileSize = 0, metadata = new { requestId = "report-1" } };
        async Task<JsonElement> CreateReportAsync()
        {
            using var response = await client.PostAsJsonAsync("/api/file/uploads", creation);
            return await JsonAsync(response);
        }

        var created = await Task.WhenAll(CreateReportAsync(), CreateReportAsync());
        var session = await client.GetFromJsonAsync<JsonElement>(byRequest);
        Assert.All(created, result => Assert.True(JsonElement.DeepEquals(session, result)));
        var path = "/api/file/uploads/" + session.GetProperty("uploadId").GetGuid();
        using var complete = await client.PostAsync(path + "/complete", null);
        var result = await JsonAsync(complete);
        Assert.Equal("Completed", result.GetProperty("status").GetString());
        Assert.True(JsonElement.DeepEquals(result, await client.GetFromJsonAsync<JsonElement>(byRequest)));

        // 模拟完成会话已由清理任务移除。
        await ExecuteAsync("""DELETE FROM "UploadSessions" WHERE "Status"='Completed'""");
        using var restarted = await StartAsync();
        using var missing = await restarted.GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.True(JsonElement.DeepEquals(result, await restarted.GetFromJsonAsync<JsonElement>(byRequest)));
        using var replay = await restarted.PostAsJsonAsync("/api/file/uploads", creation);
        Assert.True(JsonElement.DeepEquals(result, await JsonAsync(replay)));
    }

    private async Task WithUploadAsync(Func<IFileStorageProvider, StorageInstance, UploadSession, UploadPart[], Task> action)
    {
        await using var scope = _api!.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var session = Assert.Single(await services.GetRequiredService<IRepository<UploadSession, Guid>>().GetListAsync());
        var storage = await services.GetRequiredService<IRepository<StorageInstance, Guid>>().GetAsync(session.StorageId);
        var parts = await services.GetRequiredService<IRepository<UploadPart>>().GetListAsync(p => p.UploadId == session.Id);
        await action(services.GetRequiredService<IFileStorageProvider>(), storage, session, parts.ToArray());
    }

    private Task RemovePartsAsync() => WithUploadAsync(async (provider, storage, _, parts) =>
    {
        foreach (var part in parts) await provider.DeleteAsync(storage, part.ObjectKey!, default);
    });

    private Task ReplaceObjectAsync(byte[] bytes) => WithUploadAsync(async (provider, storage, session, _) =>
    {
        await provider.DeleteAsync(storage, session.ObjectKey, default);
        using var stream = new MemoryStream(bytes);
        await provider.WriteAsync(storage, session.ObjectKey, stream, bytes.Length, default);
    });

    private Task AssertObjectAsync(byte[] bytes) => WithUploadAsync(async (provider, storage, session, _) =>
    {
        await using var stream = await provider.OpenReadAsync(storage, session.ObjectKey, 0, session.FileSize, default);
        using var body = new MemoryStream();
        await stream.CopyToAsync(body);
        Assert.Equal(bytes, body.ToArray());
    });

    private async Task ExecuteAsync(string sql)
    {
        await using var db = new NpgsqlConnection(_environment.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        await using var command = new NpgsqlCommand(sql, db);
        await command.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task Metadata_correction_survives_replay_of_the_original_creation_only()
    {
        using var client = await StartAsync();
        const string uploads = "/api/file/uploads";
        static object Body(string fileName) => new
        {
            originalFileName = "a.pdf", fileSize = 3,
            metadata = new { requestId = "correct", fileName, description = "original" }
        };
        using var first = await client.PostAsJsonAsync(uploads, Body("old"));
        var session = await JsonAsync(first);
        var path = uploads + "/" + session.GetProperty("uploadId").GetGuid();
        await PutAsync(client, path, 1, [1, 2, 3], HttpStatusCode.NoContent);
        var patch = new { fileName = "new", properties = new { device = "CNC1" } };
        using var corrected = await client.PatchAsJsonAsync(path + "/metadata", patch);
        var current = await JsonAsync(corrected);
        Assert.Equal("Uploaded", current.GetProperty("status").GetString());
        Assert.Equal(session.GetProperty("uploadId").GetGuid(), current.GetProperty("uploadId").GetGuid());
        using var original = await client.PostAsJsonAsync(uploads, Body("old"));
        Assert.True(JsonElement.DeepEquals(current, await JsonAsync(original)));
        using var changed = await client.PostAsJsonAsync(uploads, Body("new"));
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        foreach (var invalid in new object[] { new { }, new { fileName = "" }, new { requestId = "replaced" },
                     new { fileSize = 1 }, new { fileId = Guid.NewGuid() }, new { sha256 = new string('1', 64) } })
        {
            using var bad = await client.PatchAsJsonAsync(path + "/metadata", invalid);
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        }
        using var complete = await client.PostAsync(path + "/complete", null);
        var result = await JsonAsync(complete);
        Assert.Equal("new", result.GetProperty("fileName").GetString());
        using var late = await client.PatchAsJsonAsync(path + "/metadata", patch);
        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        using var replay = await client.PostAsJsonAsync(uploads, Body("old"));
        Assert.True(JsonElement.DeepEquals(result, await JsonAsync(replay)));
    }

    [Fact]
    public async Task Ordinary_replay_recovers_the_original_result_and_detects_changed_bytes()
    {
        using var client = await StartAsync();
        async Task<HttpResponseMessage> SendAsync(byte last)
        {
            using var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent([1, 2, last]), "file", "sample.bin");
            form.Add(new StringContent("""{"requestId":"ordinary-1"}"""), "metadata");
            return await client.PostAsync("/api/file/files", form);
        }

        using var lost = await SendAsync(3);
        var original = await JsonAsync(lost);
        using var replay = await SendAsync(3);
        Assert.True(JsonElement.DeepEquals(original, await JsonAsync(replay)));
        var found = await client.GetFromJsonAsync<JsonElement>("/api/file/uploads/by-request/ordinary-1");
        Assert.True(JsonElement.DeepEquals(original, found));
        using var changed = await SendAsync(4);
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        using var other = await client.PostAsJsonAsync("/api/file/uploads",
            new { originalFileName = "sample.bin", fileSize = 3, metadata = new { requestId = "ordinary-1" } });
        Assert.Equal(HttpStatusCode.Conflict, other.StatusCode);
        if (!TransferStorage.UsesS3) Assert.Single(_root.GetFiles("*", SearchOption.AllDirectories));
        else await AssertObjectAsync([1, 2, 3]);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task Completion_retry_reuses_the_full_object_after_database_failure(bool ordinary, bool registering)
    {
        using var client = await StartAsync();
        var hook = registering
            ? """AFTER UPDATE ON "UploadSessions" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW."Status" = 'Merged')"""
            : """AFTER INSERT ON "FileTasks" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW""";
        await ExecuteAsync($"""
            CREATE FUNCTION reject_upload() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'temporary fault' USING ERRCODE = '08006'; END $$;
            CREATE CONSTRAINT TRIGGER upload_unavailable {hook} EXECUTE FUNCTION reject_upload();
            """);
        const string find = "/api/file/uploads/by-request/interrupted";
        if (ordinary)
        {
            using var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent([1, 2, 3]), "file", "sample.bin");
            form.Add(new StringContent("""{"requestId":"interrupted"}"""), "metadata");
            using var failed = await client.PostAsync("/api/file/files", form);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        }
        else
        {
            using var created = await client.PostAsJsonAsync("/api/file/uploads",
                new { originalFileName = "sample.bin", fileSize = 3, metadata = new { requestId = "interrupted" } });
            var path = "/api/file/uploads/" + (await JsonAsync(created)).GetProperty("uploadId").GetGuid();
            await PutAsync(client, path, 1, [1, 2, 3], HttpStatusCode.NoContent);
            using var failed = await client.PostAsync(path + "/complete", null);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
            await RemovePartsAsync();
        }
        await AssertUnpublishedAsync();
        await AssertObjectAsync([1, 2, 3]);
        if (!TransferStorage.UsesS3) Assert.Single(_root.GetFiles("*", SearchOption.AllDirectories));
        if (!registering)
        {
            await ExecuteAsync("""UPDATE "UploadSessions" SET "ExpiresAt" = "ExpiresAt" - interval '2 hours' """);
            var before = await client.GetFromJsonAsync<JsonElement>(find);
            var url = "/api/file/uploads/" + before.GetProperty("uploadId").GetGuid() + "/complete";
            using var unavailable = await client.PostAsync(url, null);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
            var after = await client.GetFromJsonAsync<JsonElement>(find);
            Assert.True(after.GetProperty("expiresAt").GetDateTime() > before.GetProperty("expiresAt").GetDateTime());
        }
        await ExecuteAsync("DROP FUNCTION reject_upload() CASCADE");
        using var restarted = await StartAsync();
        var interrupted = await restarted.GetFromJsonAsync<JsonElement>(find);
        Assert.Equal(registering ? (ordinary ? "Uploading" : "Merging") : "Merged",
            interrupted.GetProperty("status").GetString());
        var complete = "/api/file/uploads/" + interrupted.GetProperty("uploadId").GetGuid() + "/complete";
        if (registering)
        {
            // 完整对象登记前被等长内容替换。客户端未提供整文件摘要时也必须核实所有已确认分片。
            await ReplaceObjectAsync([3, 2, 1]);
            using var corrupt = await restarted.PostAsync(complete, null);
            Assert.Equal(HttpStatusCode.BadRequest, corrupt.StatusCode);
            await AssertUnpublishedAsync();
            await ReplaceObjectAsync([1, 2, 3]);
        }
        using var retry = await restarted.PostAsync(complete, null);
        var result = await JsonAsync(retry);
        Assert.Equal("Completed", result.GetProperty("status").GetString());
        Assert.True(JsonElement.DeepEquals(result, await restarted.GetFromJsonAsync<JsonElement>(find)));
        using var replay = await restarted.PostAsync(complete, null);
        Assert.True(JsonElement.DeepEquals(result, await JsonAsync(replay)));
        await AssertObjectAsync([1, 2, 3]);
        if (!TransferStorage.UsesS3) Assert.Single(_root.GetFiles("*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Simultaneous_ordinary_retries_converge_on_one_result()
    {
        using var client = await StartAsync();
        var bytes = new byte[1_048_576];
        async Task<JsonElement> SendAsync()
        {
            using var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent(bytes), "file", "sample.bin");
            form.Add(new StringContent("""{"requestId":"ordinary-concurrent"}"""), "metadata");
            using var response = await client.PostAsync("/api/file/files", form);
            return await JsonAsync(response);
        }

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => SendAsync()));
        Assert.All(results, result => Assert.True(JsonElement.DeepEquals(results[0], result)));
        if (!TransferStorage.UsesS3) Assert.Single(_root.GetFiles("*", SearchOption.AllDirectories));
        else await AssertObjectAsync(bytes);
    }

    [Fact]
    public async Task Ordinary_form_retry_reuses_an_object_whose_registration_failed()
    {
        using var client = await StartAsync();
        await ExecuteAsync("""
            CREATE FUNCTION reject_upload() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'temporary fault' USING ERRCODE = '08006'; END $$;
            CREATE CONSTRAINT TRIGGER upload_unavailable AFTER UPDATE ON "UploadSessions"
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW."Status" = 'Merged')
            EXECUTE FUNCTION reject_upload();
            """);
        async Task<HttpResponseMessage> SendAsync()
        {
            using var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent([1, 2, 3]), "file", "sample.bin");
            form.Add(new StringContent("""{"requestId":"ordinary-form"}"""), "metadata");
            return await client.PostAsync("/api/file/files", form);
        }
        using var lost = await SendAsync();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, lost.StatusCode);
        await ExecuteAsync("DROP FUNCTION reject_upload() CASCADE");
        using var again = await SendAsync();
        Assert.Equal("Completed", (await JsonAsync(again)).GetProperty("status").GetString());
        if (!TransferStorage.UsesS3) Assert.Single(_root.GetFiles("*", SearchOption.AllDirectories));
        else await AssertObjectAsync([1, 2, 3]);
    }

    [Theory]
    [InlineData("Expired")]
    [InlineData("Cancelled")]
    public async Task Terminal_request_keeps_its_identity_after_part_cleanup(string status)
    {
        _environment.Settings["File:UploadRetention:TerminalDays"] = "2";
        using var client = await StartAsync();
        async Task<JsonElement> CreateRequestAsync(string requestId)
        {
            using var create = await client.PostAsJsonAsync("/api/file/uploads",
                new { originalFileName = "sample", fileSize = 3, metadata = new { requestId } });
            return await JsonAsync(create);
        }
        var initial = await CreateRequestAsync("old");
        var id = initial.GetProperty("uploadId").GetGuid();
        var path = "/api/file/uploads/" + id;
        await PutAsync(client, path, 1, [1, 2, 3], HttpStatusCode.NoContent);
        if (status == "Cancelled")
        {
            using var cancel = await client.DeleteAsync(path);
            Assert.Equal(HttpStatusCode.NoContent, cancel.StatusCode);
        }
        else
        {
            await ExecuteAsync("""UPDATE "UploadSessions" SET "ExpiresAt"=now() - interval '1 day'""");
        }

        await RemovePartsAsync();
        await ExecuteAsync("""DELETE FROM "UploadParts" """);
        const string lookup = "/api/file/uploads/by-request/old";
        var terminal = await client.GetFromJsonAsync<JsonElement>(lookup);
        Assert.Equal(status, terminal.GetProperty("status").GetString());
        Assert.Equal(id, terminal.GetProperty("uploadId").GetGuid());
        Assert.True(JsonElement.DeepEquals(terminal, await CreateRequestAsync("old")));
        using var commit = await client.PostAsync(path + "/complete", null);
        Assert.Equal(HttpStatusCode.Conflict, commit.StatusCode);
        using var patch = await client.PatchAsJsonAsync(path + "/metadata", new { fileName = "late" });
        Assert.Equal(HttpStatusCode.Conflict, patch.StatusCode);
        await PutAsync(client, path, 1, [1, 2, 3], HttpStatusCode.Conflict);
        Assert.NotEqual(id, (await CreateRequestAsync("new")).GetProperty("uploadId").GetGuid());
        await ExecuteAsync("""UPDATE "UploadSessions" SET "ExpiresAt"="ExpiresAt" - interval '3 days'""");
        using var missing = await client.GetAsync(lookup);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.NotEqual(id, (await CreateRequestAsync("old")).GetProperty("uploadId").GetGuid());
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
        if (!TransferStorage.UsesS3) Assert.Single(_root.GetFiles("*", SearchOption.AllDirectories));
        await WithUploadAsync(async (provider, storage, _, parts) =>
        {
            var persisted = Assert.Single(parts);
            await using var stored = await provider.OpenReadAsync(storage, persisted.ObjectKey!, 0, 3, default);
            byte[] buffer = new byte[3];
            await stored.ReadExactlyAsync(buffer);
            Assert.Equal(new byte[] { 1, 2, 3 }, buffer);
        });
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
        using var requests = new S3Requests();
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
        if (TransferStorage.UsesS3)
            requests.AssertAborted(state.GetProperty("uploadId").GetGuid());
        else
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
            await TransferStorage.ConfigureAsync(settings);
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
    [Fact]
    public async Task Concurrent_completion_survives_restart_and_only_one_worker_merges()
    {
        _environment.Settings["File:AsyncUploadCompletion"] = "true";
        using var client = await StartAsync();
        var path = await CreateAsync(client, 3);
        await PutAsync(client, path, 1, [1, 2, 3], HttpStatusCode.NoContent);
        async Task CompleteAsync()
        {
            using var response = await client.PostAsync(path + "/complete", null);
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
            Assert.Equal("Merging", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
        }
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => CompleteAsync()));
        using var restarted = await StartAsync();
        _environment.Settings["File:Worker:Groups:UploadMerge"] = "2";
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        Task<IHost> WorkerAsync() => FileWorker.CreateAsync([], _environment.Settings, configure: services =>
        {
            services.RemoveAll<IMultipartStorageProvider>();
            services.AddScoped<StorageRouter>();
            services.AddScoped<IMultipartStorageProvider>(provider =>
                new MergeProbe(provider.GetRequiredService<StorageRouter>(), () =>
                {
                    Interlocked.Increment(ref calls);
                    return gate.Task;
                }));
        });
        using var one = await WorkerAsync();
        using var two = await WorkerAsync();
        await Task.WhenAll(one.StartAsync(), two.StartAsync());
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            while (Volatile.Read(ref calls) == 0) await Task.Delay(50, timeout.Token);
            using var repeat = await restarted.PostAsync(path + "/complete", null);
            Assert.Equal(HttpStatusCode.Accepted, repeat.StatusCode);
            gate.SetResult();
            var result = await WaitForStatusAsync(restarted, path, "Completed");
            using var replay = await restarted.PostAsync(path + "/complete", null);
            Assert.True(JsonElement.DeepEquals(result, await JsonAsync(replay)));
            Assert.Equal(1, Volatile.Read(ref calls));
        }
        finally
        {
            await Task.WhenAll(one.StopAsync(), two.StopAsync());
        }
        using var next = await FileWorker.CreateAsync([], _environment.Settings);
        await using var scope = next.Services.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<FileTaskQueue>();
        Assert.Single(await queue.ClaimAsync(FileTaskGroup.Archive, 2, TimeSpan.FromSeconds(5), default));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Async_failure_is_visible_and_needs_a_new_completion_request(bool corrupt)
    {
        _environment.Settings["File:AsyncUploadCompletion"] = "true";
        using var client = await StartAsync();
        var path = await CreateAsync(client, 3, corrupt ? new string('0', 64) : null);
        await PutAsync(client, path, 1, [1, 2, 3], HttpStatusCode.NoContent);
        if (!corrupt)
        {
            await ExecuteAsync("""
                CREATE FUNCTION reject_archive() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'temporary fault' USING ERRCODE = '08006'; END $$;
                CREATE CONSTRAINT TRIGGER archive_down AFTER INSERT ON "FileTasks"
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW WHEN (NEW."Type" = 'Archive')
                EXECUTE FUNCTION reject_archive();
                """);
        }
        using var start = await client.PostAsync(path + "/complete", null);
        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
        using var worker = await FileWorker.CreateAsync([], _environment.Settings);
        await worker.StartAsync();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            JsonElement session;
            do
            {
                await Task.Delay(100, timeout.Token);
                session = await client.GetFromJsonAsync<JsonElement>(path, timeout.Token);
            } while (!session.TryGetProperty("completionError", out _));
            Assert.Equal(corrupt ? "Uploaded" : "Merged", session.GetProperty("status").GetString());
            Assert.Equal(corrupt ? "Nexus.File:InvalidUpload" : "Nexus.File:UploadUnavailable",
                session.GetProperty("completionError").GetString());
        }
        finally
        {
            await worker.StopAsync();
        }
        if (corrupt) return;
        await ExecuteAsync("DROP FUNCTION reject_archive() CASCADE");
        await RemovePartsAsync();
        using var restarted = await FileWorker.CreateAsync([], _environment.Settings);
        await restarted.StartAsync();
        try
        {
            await Task.Delay(1300);
            Assert.Equal("Merged", (await client.GetFromJsonAsync<JsonElement>(path)).GetProperty("status").GetString());
            using var retry = await client.PostAsync(path + "/complete", null);
            Assert.Equal("Completed", (await JsonAsync(retry)).GetProperty("status").GetString());
        }
        finally
        {
            await restarted.StopAsync();
        }
    }

    private static async Task<JsonElement> WaitForStatusAsync(HttpClient client, string path, string status)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (true)
        {
            var result = await client.GetFromJsonAsync<JsonElement>(path, timeout.Token);
            if (result.GetProperty("status").GetString() == status) return result;
            await Task.Delay(100, timeout.Token);
        }
    }

    private sealed class MergeProbe : IMultipartStorageProvider
    {
        private readonly StorageRouter _router;
        private readonly Func<Task> _started;

        public MergeProbe(StorageRouter router, Func<Task> started)
        {
            _router = router;
            _started = started;
        }

        public async Task<string> CompleteAsync(StorageInstance storage, UploadSession session,
            IReadOnlyList<UploadPart> parts, CancellationToken ct)
        {
            await _started().WaitAsync(ct);
            return await _router.CompleteAsync(storage, session, parts, ct);
        }

        public Task InitiateAsync(StorageInstance storage, UploadSession session, CancellationToken ct) =>
            _router.InitiateAsync(storage, session, ct);

        public Task AbortAsync(StorageInstance storage, UploadSession session, CancellationToken ct) =>
            _router.AbortAsync(storage, session, ct);

        public Task<UploadPart> UploadPartAsync(StorageInstance storage, UploadSession session, int number,
            Stream input, CancellationToken ct) => _router.UploadPartAsync(storage, session, number, input, ct);
    }
}
