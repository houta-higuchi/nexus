using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using System.Security.Cryptography;
using Nexus.File.Storage;
using Volo.Abp.Domain.Repositories;
using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Contracts.Pagination;
using Nexus.File.Files;
using Volo.Abp.Authorization;
using Volo.Abp.Security.Claims;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.File.IntegrationTests.Fixtures;
using Nexus.File.Worker;
using Xunit;

namespace Nexus.File.IntegrationTests.Files;

public sealed class RecycleTests : FileApiTestBase
{
    private const string Files = "/api/file/files";
    private const string Bin = "/api/file/recycle-bin";

    public RecycleTests()
    {
    }

    protected override Task ConfigureStorageAsync() => TransferStorage.ConfigureAsync(_environment.Settings);

    private async Task<JsonElement[]> ItemsAsync(string path) =>
        (await ReadAsync(await _client.GetAsync(path))).GetProperty("items").EnumerateArray().ToArray();

    private static async Task WaitAsync(Func<Task<bool>> done)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        while (!await done()) await Task.Delay(100, timeout.Token);
    }

    private async Task<Microsoft.Extensions.Hosting.IHost> StartAsync(params string[] groups)
    {
        var settings = _environment.Settings;
        settings["File:Worker:PollMilliseconds"] = "100";
        settings["File:Worker:Cleanup:IntervalSeconds"] = "1";
        foreach (var group in groups) settings["File:Worker:Groups:" + group] = "1";
        var worker = await FileWorker.CreateAsync([], settings);
        await worker.StartAsync();
        return worker;
    }

    [Fact]
    public async Task Restore_writes_many_manual_sources_in_a_bounded_number_of_commands()
    {
        Login("alice");
        var id = (await UploadAsync("restore", new { })).GetProperty("fileId").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{Files}/{id}")).StatusCode);
        await SqlAsync<int>($"""
            WITH folders AS (
                INSERT INTO "Directories" ("Id","Name","CreationSource","CreationTime")
                SELECT gen_random_uuid(), n::text, 'Manual', now() FROM generate_series(1,16) n RETURNING "Id"
            ) UPDATE "Files" SET "ManualDirectories" = array_append(ARRAY(SELECT "Id" FROM folders), gen_random_uuid())
            WHERE "Id" = '{id}';
            SELECT 1
            """);
        using (var commands = new SqlCommandCount(_environment.Settings["ConnectionStrings:File"]!))
        {
            Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync($"{Bin}/{id}/restore", null)).StatusCode);
            Assert.InRange(commands.Count, 1, 10);
        }
        Assert.Equal(16, (await ItemsAsync($"{Files}/{id}/sources")).Length);
    }

    [Fact]
    public async Task Cleanup_prunes_only_empty_unconfigured_rule_directories()
    {
        Login("alice");
        const string path = "/api/file/directories";
        var root = (await ReadAsync(await _client.PostAsJsonAsync(path, new { name = "keep" }))).GetProperty("id").GetGuid();
        await SqlAsync<int>($"""
            INSERT INTO "Directories" ("Id","ParentId","Name","CreationSource","CreationTime")
            SELECT gen_random_uuid(), '{root}', n, 'ArchiveRule', now()
            FROM unnest(ARRAY['unused','parent','renamed','linked','rule']) n;
            SELECT 1
            """);
        var items = (await ItemsAsync($"{path}?parentId={root}")).ToDictionary(
            i => i.GetProperty("name").GetString()!, i => i.GetProperty("id").GetGuid());
        await ReadAsync(await _client.PutAsJsonAsync($"{path}/{items["renamed"]}", new { parentId = root, name = "manual" }));
        await ReadAsync(await _client.PostAsJsonAsync(path, new { name = "child", parentId = items["parent"] }));
        await UploadAsync("live", new { directoryId = items["linked"] });
        var tag = (await ReadAsync(await _client.PostAsJsonAsync("/api/file/tags", new { name = "report", type = "Normal" })))
            .GetProperty("id").GetGuid();
        await ReadAsync(await _client.PostAsJsonAsync("/api/file/archive-rules",
            new { rootDirectoryId = items["rule"], tagIds = new[] { tag }, isEnabled = false, name = "rule" }));
        using var worker = await StartAsync("Cleanup");
        await WaitAsync(async () => (await ItemsAsync("/api/file/tasks?type=Cleanup&status=Completed")).Length > 0);
        Assert.Equal(["linked","manual","parent","rule"], (await ItemsAsync($"{path}?parentId={root}"))
            .Select(i => i.GetProperty("name").GetString()).Order());
        await worker.StopAsync(default);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Truncated_S3_page_without_a_cursor_preserves_session_for_retryAsync(bool multipart)
    {
        Login("alice");
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        var server = builder.Build();
        server.Urls.Add("http://127.0.0.1:0");
        server.Run(async context =>
        {
            var request = context.Request;
            if (HttpMethods.IsDelete(request.Method))
            {
                context.Response.StatusCode = 204;
                return;
            }
            context.Response.ContentType = "application/xml";
            if (HttpMethods.IsPost(request.Method))
            {
                await context.Response.WriteAsync("<InitiateMultipartUploadResult><UploadId>session</UploadId></InitiateMultipartUploadResult>");
                return;
            }
            var uploads = request.Query.ContainsKey("uploads");
            var root = uploads ? "ListMultipartUploadsResult" : "ListBucketResult";
            var truncated = uploads == multipart && request.Query["prefix"].ToString().StartsWith("parts/", StringComparison.Ordinal);
            await context.Response.WriteAsync($"<{root}><IsTruncated>{(truncated ? "true" : "false")}</IsTruncated></{root}>");
        });
        await _environment.StartHostAsync(server);
        var settings = _environment.Settings;
        settings["File:StorageKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        settings["File:Locations:partial:Endpoint"] = server.Urls.Single();
        settings["File:Locations:partial:Bucket"] = "partial";
        var instance = await ReadAsync(await _client.PostAsJsonAsync("/api/file/storages", new
        {
            provider = "S3", name = "partial", location = "partial",
            accessKey = Guid.NewGuid().ToString("N"), secretKey = Guid.NewGuid().ToString("N")
        }));
        var storageId = instance.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync($"/api/file/storages/{storageId}/default", null)).StatusCode);
        var session = await CreateAsync(new { }, fileSize: 3);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync(PathOf(session))).StatusCode);
        using var worker = await StartAsync("Cleanup");
        await WaitAsync(async () => await SqlAsync<bool>("""
            SELECT EXISTS (SELECT FROM "FileTasks" WHERE "Type"='Cleanup' AND ("RetryCount">0 OR "Status"='Completed'))
            """));
        await worker.StopAsync(default);
        Assert.False(await SqlAsync<bool>("""SELECT "Cleaned" FROM "UploadSessions" """));
        Assert.True(await SqlAsync<bool>("""SELECT "RetryCount">0 FROM "FileTasks" WHERE "Type"='Cleanup' """));
    }

    [Fact]
    public async Task Inventory_reports_only_unowned_objects_and_never_deletes_them()
    {
        Login("alice");
        var orphan = await UploadAsync("lost", new { });
        await PurgeAsync(orphan.GetProperty("fileId").GetGuid());
        var key = await SqlAsync<string>("""SELECT "ObjectKey" FROM "Blobs" """);
        await SqlAsync<int>("""DELETE FROM "UploadSessions"; DELETE FROM "Blobs"; SELECT 1""");
        var live = (await UploadAsync("live", new { })).GetProperty("fileId").GetGuid();
        using var worker = await StartAsync("Cleanup");
        await WaitAsync(async () => (await ItemsAsync("/api/file/tasks?type=Cleanup&status=Completed")).Length > 0);
        var report = await SqlAsync<string>("""
            SELECT "Progress" FROM "FileTasks" WHERE "Type" = 'Cleanup' AND "Status" = 'Completed'
            ORDER BY "CreationTime" LIMIT 1
            """);
        // S3 的整组测试共用隔离桶，不同用例使用独立的空库。
        var keys = JsonDocument.Parse(report).RootElement.GetProperty("Orphans").EnumerateArray()
            .Select(o => o.GetProperty("ObjectKey").GetString()).ToArray();
        Assert.Contains(key, keys);
        Assert.DoesNotContain(await SqlAsync<string>("""SELECT "ObjectKey" FROM "Blobs" """), keys);
        if (!TransferStorage.UsesS3) Assert.Single(keys);
        Assert.Equal("live", await _client.GetStringAsync($"{Files}/{live}/download"));
        using var scope = _services.CreateScope();
        var services = scope.ServiceProvider;
        var instance = Assert.Single(await services.GetRequiredService<IRepository<StorageInstance, Guid>>().GetListAsync());
        await using var content = await services.GetRequiredService<IFileStorageProvider>()
            .OpenReadAsync(instance, key, 0, 4, default);
        using var reader = new StreamReader(content);
        Assert.Equal("lost", await reader.ReadToEndAsync());
        await worker.StopAsync(default);
    }

    [Fact]
    public async Task Cleanup_isolates_five_hundred_failing_blobs_and_sessions_on_another_instance()
    {
        Login("alice");
        var uploaded = await UploadAsync("healthy", new { });
        await PurgeAsync(uploaded.GetProperty("fileId").GetGuid());
        var failed = Guid.NewGuid();
        await SqlAsync<int>($"""
            UPDATE "Blobs" SET "UnreferencedAt" = now() - interval '2 days';
            INSERT INTO "StorageInstances" ("Id","IsDefault","Provider","RootSetting","Status")
            VALUES ('{failed}', false, 'Disk', 'File:MissingTestRoot', 'Enabled');
            INSERT INTO "Blobs" ("Id","FileSize","ObjectKey","Sha256","StorageId","UnreferencedAt")
            SELECT gen_random_uuid(), 0, 'blobs/' || n, n::text, '{failed}', now() - interval '3 days'
            FROM generate_series(1,500) n;
            INSERT INTO "UploadSessions" ("Id","ConcurrencyStamp","ContentType","CreationTime","ExpiresAt","ExtraProperties",
                "FileSize","Metadata","ObjectKey","OriginalFileName","Status","StorageId")
            SELECT gen_random_uuid(), gen_random_uuid()::text, 'text/plain', now(), now(), jsonb_build_object()::text, 0, jsonb_build_object(),
                'blobs/' || n, 'test', 'Cancelled', '{failed}' FROM generate_series(1,500) n;
            SELECT 1
            """);
        using var worker = await StartAsync("Cleanup");
        await WaitAsync(async () => (await ItemsAsync("/api/file/tasks?type=Cleanup"))
            .Any(t => t.GetProperty("retryCount").GetInt32() > 0));
        Assert.Equal(500L, await SqlAsync<long>("""SELECT count(*) FROM "Blobs" """));
        Assert.Equal(500L, await SqlAsync<long>("""SELECT count(*) FROM "UploadSessions" WHERE NOT "Cleaned" """));
        await worker.StopAsync(default);
    }

    [Fact]
    public async Task Direct_access_requires_the_verified_file_grant_for_the_same_subject()
    {
        using var scope = _services.CreateScope();
        var principal = scope.ServiceProvider.GetRequiredService<ICurrentPrincipalAccessor>();
        var recycle = scope.ServiceProvider.GetRequiredService<IRecycleAppService>();
        var id = Guid.NewGuid().ToString();
        var identity = new ClaimsIdentity([new Claim(AbpClaimTypes.UserId, id)], "InProcess");
        using var current = principal.Change(new ClaimsPrincipal(identity));
        Task Read() => recycle.GetListAsync(new PageInput(), default);
        await Assert.ThrowsAsync<AbpAuthorizationException>(Read);
        identity.AddClaim(new Claim("File.Access", id));
        identity.AddClaim(new Claim("File.Access", Guid.NewGuid().ToString(), ClaimValueTypes.String, "Nexus.File.Session"));
        await Assert.ThrowsAsync<AbpAuthorizationException>(Read);
        identity.AddClaim(new Claim("File.Access", id, ClaimValueTypes.String, "Nexus.File.Session"));
        await Read();
    }

    [Fact]
    public async Task Independent_uploads_keep_all_versions_in_bin_and_restore_manual_and_current_rule_sources()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync(Bin)).StatusCode);
        Login("alice");
        var directoryId = (await ReadAsync(await _client.PostAsJsonAsync("/api/file/directories", new { name = "root" })))
            .GetProperty("id").GetGuid();
        await ReadAsync(await _client.PostAsJsonAsync("/api/file/tags", new { name = "report", type = "Normal" }));
        var uploads = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            UploadAsync("shared", new { directoryId, tags = new[] { new { name = "report" } } })));
        var id = uploads[0].GetProperty("fileId").GetGuid();
        var other = uploads[1].GetProperty("fileId").GetGuid();
        Assert.NotEqual(id, other);
        var version = uploads[0].GetProperty("versionId").GetGuid();
        await UploadAsync("new", new { fileId = id, baseVersion = 1 });
        foreach (var file in new[] { id, other })
            Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{Files}/{file}")).StatusCode);
        Assert.Empty(await ItemsAsync(Files));
        Assert.Equal(2, (await ItemsAsync(Bin)).Length);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"{Files}/{id}/download")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{Bin}/{other}")).StatusCode);
        var tag = Assert.Single(await ItemsAsync("/api/file/tags")).GetProperty("id").GetGuid();
        await ReadAsync(await _client.PostAsJsonAsync("/api/file/archive-rules",
            new { rootDirectoryId = directoryId, tagIds = new[] { tag }, isEnabled = true, name = "rule" }));
        using var worker = await StartAsync("Archive", "Recalculate");
        await WaitAsync(async () => (await ItemsAsync("/api/file/tasks")).All(t => t.GetProperty("status").GetString() == "Completed"));
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync($"{Bin}/{id}/restore", null)).StatusCode);
        Assert.Empty(await ItemsAsync(Bin));
        await WaitAsync(async () => (await ItemsAsync($"{Files}/{id}/sources")).Length == 2);
        Assert.Equal("shared", await _client.GetStringAsync($"{Files}/{id}/versions/{version}/download"));
        Assert.Equal("new", await _client.GetStringAsync($"{Files}/{id}/download"));
        await worker.StopAsync(default);
    }

    [Fact]
    public async Task Operation_list_pages_across_files_and_limits_by_file_and_action()
    {
        const string path = Files + "/operations";
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync(path)).StatusCode);
        Login("alice");
        var first = (await UploadAsync("old", new { })).GetProperty("fileId").GetGuid();
        var second = (await UploadAsync("new", new { })).GetProperty("fileId").GetGuid();
        var page = await ReadAsync(await _client.GetAsync(path + "?pageSize=1"));
        Assert.Equal(2, page.GetProperty("total").GetInt64());
        Assert.Equal(second, Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("fileId").GetGuid());
        Assert.Equal(first, Assert.Single(await ItemsAsync(path + "?pageSize=1&page=2")).GetProperty("fileId").GetGuid());
        await ReadAsync(await _client.PatchAsJsonAsync($"{Files}/{first}", new { name = "renamed.txt" }));
        var entry = Assert.Single(await ItemsAsync($"{path}?fileId={first}&operation=Renamed"));
        Assert.Equal("renamed.txt", entry.GetProperty("name").GetString());
        Assert.Empty(await ItemsAsync($"{path}?fileId={second}&operation=Renamed"));
    }

    [Fact]
    public async Task History_covers_real_changes_and_survives_permanent_deletion()
    {
        Login("alice");
        var directoryId = (await ReadAsync(await _client.PostAsJsonAsync("/api/file/directories", new { name = "root" })))
            .GetProperty("id").GetGuid();
        var tag = (await ReadAsync(await _client.PostAsJsonAsync("/api/file/tags", new { name = "T", type = "Normal" })))
            .GetProperty("id").GetGuid();
        var upload = await UploadAsync("old", new { tags = new[] { new { name = "T" } }, directoryId });
        var id = upload.GetProperty("fileId").GetGuid();
        var version = upload.GetProperty("versionId").GetGuid();
        var file = $"{Files}/{id}";
        var history = file + "/history";
        Assert.All(await ItemsAsync(history), e =>
            Assert.Equal("fb891192-04ca-4529-95bb-917c5ffc2094", e.GetProperty("actorId").GetString()));
        await UploadAsync("new", new { fileId = id, baseVersion = 1 });
        await ReadAsync(await _client.PostAsJsonAsync($"{file}/versions/{version}/restore", new { baseVersion = 2 }));
        var copy = await ReadAsync(await _client.PostAsJsonAsync(file + "/copy", new { directoryId }));
        var copied = await ItemsAsync(Files + "/" + copy.GetProperty("fileId").GetGuid() + "/history");
        Assert.Contains(copied, e => e.GetProperty("operation").GetString() == "Copied");
        Assert.DoesNotContain(copied, e => e.GetProperty("operation").GetString() == "VersionRestored");
        await ReadAsync(await _client.PatchAsJsonAsync(file, new { name = "renamed.txt" }));
        var rule = new { rootDirectoryId = directoryId, tagIds = new[] { tag }, isEnabled = true, name = "rule", revision = 1 };
        const string rules = "/api/file/archive-rules";
        var ruleId = (await ReadAsync(await _client.PostAsJsonAsync(rules,
            new { rule.rootDirectoryId, rule.tagIds, rule.isEnabled, rule.name }))).GetProperty("id").GetGuid();
        using var worker = await StartAsync("Archive", "Recalculate");
        Task DoneAsync() => WaitAsync(async () => (await ItemsAsync("/api/file/tasks")).All(t =>
            t.GetProperty("status").GetString() == "Completed"));
        await DoneAsync();
        var count = (await ItemsAsync(history)).Length;
        await ReadAsync(await _client.PutAsJsonAsync($"{rules}/{ruleId}", rule));
        await DoneAsync();
        Assert.Equal(count, (await ItemsAsync(history)).Length);
        await ReadAsync(await _client.PutAsJsonAsync(file + "/tags", new { tagRevision = 1, tags = Array.Empty<object>() }));
        await DoneAsync();
        await worker.StopAsync(default);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync(file)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync($"{Bin}/{id}/restore", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync(file)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{Bin}/{id}")).StatusCode);
        var events = (await ItemsAsync(history)).Select(e => e.GetProperty("operation").GetString()).ToArray();
        foreach (var expected in new[] { "Created", "Appended", "VersionRestored", "Renamed", "TagAdded", "TagRemoved",
                     "Linked", "Unlinked", "Archived", "Unarchived", "Deleted", "Restored", "Purged" })
            Assert.Contains(expected, events);
    }

    [Fact]
    public async Task Batch_delete_and_restore_select_active_files_and_bin_separately()
    {
        Login("alice");
        var first = (await UploadAsync("first", new { })).GetProperty("fileId").GetGuid();
        var second = (await UploadAsync("second", new { })).GetProperty("fileId").GetGuid();
        using var worker = await StartAsync("BatchFiles");
        async Task BatchAsync(object input)
        {
            const string tasks = "/api/file/tasks";
            var receipt = await ReadAsync(await _client.PostAsJsonAsync(tasks + "/batch", input), HttpStatusCode.Accepted);
            await WaitAsync(async () => (await ReadAsync(await _client.GetAsync(tasks + "/" + receipt.GetProperty("taskId").GetGuid())))
                .GetProperty("status").GetString() == "Completed");
        }
        await BatchAsync(new { operation = "Delete", matching = new { } });
        Assert.Equal(2, (await ItemsAsync(Bin)).Length);
        await BatchAsync(new { operation = "Restore", fileIds = new[] { first } });
        Assert.Equal(second, Assert.Single(await ItemsAsync(Bin)).GetProperty("id").GetGuid());
        await BatchAsync(new { operation = "Restore", matching = new { } });
        Assert.Empty(await ItemsAsync(Bin));
        Assert.Equal(2, (await ItemsAsync(Files)).Length);
        await worker.StopAsync(default);
    }

    private async Task<T> SqlAsync<T>(string sql)
    {
        await using var db = new Npgsql.NpgsqlConnection(_environment.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, db);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    private async Task PurgeAsync(Guid id)
    {
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{Files}/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{Bin}/{id}")).StatusCode);
    }

    [Fact]
    public async Task Reuse_cancels_pending_cleanup_and_deleting_blocks_new_references_until_retry()
    {
        Login("alice");
        async Task<Guid> UploadSharedAsync() => (await UploadAsync("shared", new { })).GetProperty("fileId").GetGuid();
        var first = await UploadSharedAsync();
        var second = await UploadSharedAsync();
        await PurgeAsync(first);
        Assert.Equal("shared", await _client.GetStringAsync($"{Files}/{second}/download"));
        Assert.True(await SqlAsync<bool>("""SELECT "UnreferencedAt" IS NULL FROM "Blobs" """));
        await PurgeAsync(second);
        Assert.True(await SqlAsync<bool>("""SELECT "UnreferencedAt" IS NOT NULL FROM "Blobs" """));
        var fresh = await UploadSharedAsync();
        Assert.True(await SqlAsync<bool>("""SELECT "UnreferencedAt" IS NULL FROM "Blobs" """));
        await PurgeAsync(fresh);
        await SqlAsync<int>("""UPDATE "Blobs" SET "UnreferencedAt" = now() - interval '23 hours'; SELECT 1""");
        using var worker = await StartAsync("Cleanup");
        await WaitAsync(async () => (await ItemsAsync("/api/file/tasks?type=Cleanup"))
            .Any(t => t.GetProperty("status").GetString() == "Completed"));
        Assert.Equal(1L, await SqlAsync<long>("""SELECT count(*) FROM "Blobs" """));
        var key = await SqlAsync<string>("""SELECT "ObjectKey" FROM "Blobs" """);
        var path = Path.Combine(_root.FullName, key);
        if (!TransferStorage.UsesS3)
        {
            System.IO.File.Move(path, path + ".blocked");
            Directory.CreateDirectory(path);
        }
        await SqlAsync<int>("""UPDATE "Blobs" SET "UnreferencedAt" = now() - interval '24 hours'; SELECT 1""");
        if (!TransferStorage.UsesS3)
        {
            await WaitAsync(async () => await SqlAsync<bool>("""SELECT "Deleting" FROM "Blobs" """));
            await UploadAsync("shared", new { }, HttpStatusCode.ServiceUnavailable);
            Directory.Delete(path);
            System.IO.File.Move(path + ".blocked", path);
            await SqlAsync<int>("""UPDATE "FileTasks" SET "AvailableAt" = now() WHERE "Type"='Cleanup' AND "Status"='Pending'; SELECT 1""");
        }
        await WaitAsync(async () => await SqlAsync<long>("""SELECT count(*) FROM "Blobs" """) == 0);
        if (!TransferStorage.UsesS3) Assert.False(System.IO.File.Exists(path));
        var replacement = await UploadSharedAsync();
        Assert.Equal("shared", await _client.GetStringAsync($"{Files}/{replacement}/download"));
        await worker.StopAsync(default);
    }

    [Fact]
    public async Task Cleanup_removes_unregistered_parts_and_sessions_but_keeps_shared_content_and_request_deadlines()
    {
        Login("alice");
        async Task<Guid> PartAsync(string requestId)
        {
            var session = await CreateAsync(new { requestId }, fileSize: 3);
            using var part = new ByteArrayContent([97, 98, 99]);
            part.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
            Assert.Equal(HttpStatusCode.NoContent, (await _client.PutAsync(PathOf(session) + "/parts/1", part)).StatusCode);
            return session.GetProperty("uploadId").GetGuid();
        }
        const string uploads = "/api/file/uploads/";
        var completed = await PartAsync("complete");
        var result = await ReadAsync(await _client.PostAsync(uploads + completed + "/complete", null));
        var other = await UploadAsync("abc", new { });
        var cancelled = await PartAsync("cancelled");
        var expired = await PartAsync("expired");
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync(uploads + cancelled)).StatusCode);
        await SqlAsync<int>("""
            UPDATE "UploadSessions" SET "ExpiresAt" = "ExpiresAt" - interval '8 days' WHERE "Status" <> 'Cancelled';
            UPDATE "UploadRequests" SET "ExpiresAt" = "ExpiresAt" - interval '8 days' WHERE "Result" IS NOT NULL;
            DELETE FROM "UploadParts" WHERE "UploadId" IN (SELECT "Id" FROM "UploadSessions" WHERE "Status" = 'Cancelled');
            SELECT 1
            """);
        var active = await PartAsync("active");
        using var calls = new S3Requests();
        using var worker = await StartAsync("Cleanup");
        await WaitAsync(async () => await SqlAsync<long>("""SELECT count(*) FROM "UploadSessions" WHERE "Status"='Completed' """) == 0);
        await WaitAsync(async () => await SqlAsync<long>("""SELECT count(*) FROM "UploadParts" """) == 1);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(uploads + completed)).StatusCode);
        Assert.True(JsonElement.DeepEquals(result, await ReadAsync(await _client.GetAsync(uploads + "by-request/complete"))));
        foreach (var status in new[] { "Cancelled", "Expired" })
        {
            var terminal = await ReadAsync(await _client.GetAsync(uploads + "by-request/" + status.ToLowerInvariant()));
            Assert.Equal(status, terminal.GetProperty("status").GetString());
            Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsync(PathOf(terminal) + "/complete", null)).StatusCode);
        }
        if (TransferStorage.UsesS3)
        {
            calls.AssertAborted(expired);
            foreach (var id in new[] { completed, cancelled, expired }) calls.AssertPartDeleted(id);
        }
        else
        {
            Assert.Single(_root.GetFiles("*", SearchOption.AllDirectories), f => f.FullName.Contains("/parts/"));
        }
        Assert.Equal("abc", await _client.GetStringAsync(Files + "/" + other.GetProperty("fileId").GetGuid() + "/download"));
        await ReadAsync(await _client.PostAsync(uploads + active + "/complete", null));
        await SqlAsync<int>($"""
            UPDATE "UploadRequests" SET "ExpiresAt" = "ExpiresAt" -
                CASE WHEN "Id"='{completed}' THEN interval '23 days' ELSE interval '31 days' END
            WHERE "Result" IS NOT NULL;
            UPDATE "UploadSessions" SET "ExpiresAt" = now();
            SELECT 1
            """);
        await WaitAsync(async () => await SqlAsync<long>("""SELECT count(*) FROM "UploadRequests" """) == 0);
        await WaitAsync(async () => await SqlAsync<long>("""SELECT count(*) FROM "UploadSessions" """) == 0);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(uploads + "by-request/complete")).StatusCode);
        await worker.StopAsync(default);
        var renewed = await PartAsync("complete");
        Assert.NotEqual(completed, renewed);
        var again = await ReadAsync(await _client.PostAsync(uploads + renewed + "/complete", null));
        Assert.NotEqual(result.GetProperty("fileId").GetGuid(), again.GetProperty("fileId").GetGuid());
    }

    [Fact]
    public async Task Worker_purges_only_old_files_tasks_and_independent_history()
    {
        Login("alice");
        var first = (await UploadAsync("one", new { })).GetProperty("fileId").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{Files}/{first}")).StatusCode);
        await SqlAsync<int>("""
            UPDATE "Files" SET "DeletionTime" = now() - interval '30 days';
            UPDATE "FileTasks" SET "Status" = 'Completed', "FinishedAt" = now() - interval '90 days';
            UPDATE "FileOperationLogs" SET "OccurredAt" = now() - interval '200 days';
            SELECT 1
            """);
        var second = (await UploadAsync("two", new { })).GetProperty("fileId").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{Files}/{second}")).StatusCode);
        using var worker = await StartAsync("Cleanup");
        await WaitAsync(async () => (await ItemsAsync(Bin)).Length == 1);
        Assert.Equal(second, Assert.Single(await ItemsAsync(Bin)).GetProperty("id").GetGuid());
        await WaitAsync(async () => (await ItemsAsync("/api/file/tasks?type=Archive")).Length == 1);
        Assert.Equal(3, (await ItemsAsync($"{Files}/{first}/history")).Length);
        await SqlAsync<int>("""
            UPDATE "FileOperationLogs" SET "OccurredAt" = now() - interval '180 days' WHERE "Operation" = 'Purged';
            SELECT 1
            """);
        await WaitAsync(async () => (await ItemsAsync($"{Files}/{first}/history")).Length == 0);
        Assert.Equal(2, (await ItemsAsync($"{Files}/{second}/history")).Length);
        await worker.StopAsync(default);
    }

    [Fact]
    public async Task Concurrent_purge_and_reupload_never_leave_a_version_pointing_at_an_unprotected_object()
    {
        Login("alice");
        var original = (await UploadAsync("same", new { })).GetProperty("fileId").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{Files}/{original}")).StatusCode);
        await using var db = new Npgsql.NpgsqlConnection(_environment.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        await using var held = await db.BeginTransactionAsync();
        await using var block = new Npgsql.NpgsqlCommand("""SELECT "Id" FROM "Blobs" FOR UPDATE""", db, held);
        var blob = Assert.IsType<Guid>(await block.ExecuteScalarAsync());
        var purge = _client.DeleteAsync($"{Bin}/{original}");
        var replace = UploadAsync("same", new { });
        await WaitAsync(async () => await SqlAsync<long>("""
            SELECT count(*) FROM pg_stat_activity WHERE datname = current_database()
                AND wait_event_type = 'Lock' AND query LIKE '%"Blobs"%'
            """) >= 2);
        await held.CommitAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await purge).StatusCode);
        var current = (await replace).GetProperty("fileId").GetGuid();
        Assert.Equal("same", await _client.GetStringAsync($"{Files}/{current}/download"));
        Assert.Equal(blob, await SqlAsync<Guid>("""SELECT "Id" FROM "Blobs" WHERE NOT "Deleting" AND "UnreferencedAt" IS NULL"""));
        Assert.Equal(1L, await SqlAsync<long>("""SELECT count(*) FROM "Blobs" """));
    }

    [Fact]
    public async Task Legacy_upload_without_session_deadline_can_expire_without_losing_its_version()
    {
        Login("alice");
        var original = await UploadAsync("legacy", new { });
        var id = original.GetProperty("fileId").GetGuid();
        // DiskUpload 阶段的完成记录没有 ExpiresAt、MergedSha256 和 Result。
        await SqlAsync<int>("""
            UPDATE "UploadSessions" SET "ExpiresAt" = NULL, "Result" = NULL, "MergedSha256" = NULL,
                "CreationTime" = now() - interval '8 days';
            SELECT 1
            """);
        using var worker = await StartAsync("Cleanup");
        await WaitAsync(async () => (await ItemsAsync("/api/file/tasks?type=Cleanup&status=Completed")).Length != 0);
        Assert.Equal(0L, await SqlAsync<long>("""SELECT count(*) FROM "UploadSessions" """));
        Assert.Equal("legacy", await _client.GetStringAsync($"{Files}/{id}/download"));
        await worker.StopAsync(default);
    }
}
