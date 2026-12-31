using Nexus.File.IntegrationTests.Fixtures;
using Nexus.File.Tasks;
using Nexus.File.Worker;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Nexus.File.HttpApi.Host;
using Nexus.Integration.TestBase.Fixtures;
using Xunit;

namespace Nexus.File.IntegrationTests.Files;

public sealed class VersionTests : FileApiTestBase
{
    protected override Task ConfigureStorageAsync() => TransferStorage.ConfigureAsync(_environment.Settings);

    public VersionTests()
    {
    }

    [Fact]
    public async Task Both_uploads_require_a_current_base_and_keep_the_file_name()
    {
        var first = await UploadAsync("one", new { fileName = "原报告", description = "出厂", properties = new { device = "A" } });
        var fileId = first.GetProperty("fileId").GetGuid();
        var second = await UploadAsync("two", new { fileId, baseVersion = 1, versionDescription = "更新" });
        Assert.Equal(fileId, second.GetProperty("fileId").GetGuid());
        Assert.Equal(2, second.GetProperty("version").GetInt32());
        Assert.Equal("原报告", second.GetProperty("fileName").GetString());
        Assert.NotEqual(first.GetProperty("versionId").GetGuid(), second.GetProperty("versionId").GetGuid());

        foreach (var invalid in new object[] { new { fileId }, new { baseVersion = 2 }, new { fileId, baseVersion = 0 },
                     new { fileId, baseVersion = 2, fileName = "替换" }, new { versionDescription = "孤立说明" } })
        {
            await UploadAsync("bad", invalid, HttpStatusCode.BadRequest);
            await CreateAsync(invalid, HttpStatusCode.BadRequest);
        }
        await UploadAsync("late", new { fileId, baseVersion = 1 }, HttpStatusCode.Conflict);
        await CreateAsync(new { fileId, baseVersion = 1 }, HttpStatusCode.Conflict);
        var session = await CreateAsync(new { fileId, baseVersion = 2 });
        var third = await ReadAsync(await _client.PostAsync(PathOf(session) + "/complete", null));
        Assert.Equal(fileId, third.GetProperty("fileId").GetGuid());
        Assert.Equal(3, third.GetProperty("version").GetInt32());
        Assert.Equal("原报告", third.GetProperty("fileName").GetString());
        Assert.Equal(0, third.GetProperty("size").GetInt64());
        Login("alice");
        Assert.Empty(await _client.GetByteArrayAsync($"/api/file/files/{fileId}/versions/{third.GetProperty("versionId")}/download"));
        var detail = await ReadAsync(await _client.GetAsync($"/api/file/files/{fileId}"));
        Assert.Equal("出厂", detail.GetProperty("description").GetString());
        Assert.Equal("A", detail.GetProperty("properties").GetProperty("device").GetString());
    }

    [Fact]
    public async Task Concurrent_appends_reuse_the_losing_content_after_base_correction()
    {
        var first = await UploadAsync("one", new { });
        var fileId = first.GetProperty("fileId").GetGuid();
        await UploadAsync("two", new { fileId, baseVersion = 1 });
        await UploadAsync("two", new { fileId, baseVersion = 2 });
        var inputs = new[] { "left", "right" }.Select(requestId => new { requestId, fileId, baseVersion = 3 }).ToArray();
        var paths = new string[2];
        for (var i = 0; i < inputs.Length; i++)
        {
            paths[i] = PathOf(await CreateAsync(inputs[i], fileSize: i + 1));
            using var part = new ByteArrayContent(new byte[i + 1]);
            part.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
            using var uploaded = await _client.PutAsync(paths[i] + "/parts/1", part);
            Assert.Equal(HttpStatusCode.NoContent, uploaded.StatusCode);
        }

        var commits = await Task.WhenAll(paths.Select(path => _client.PostAsync(path + "/complete", null)));
        var winner = Assert.Single(commits, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Equal(4, (await ReadAsync(winner)).GetProperty("version").GetInt32());
        var loser = Array.IndexOf(commits, Assert.Single(commits, response => response.StatusCode == HttpStatusCode.Conflict));
        var error = await ReadAsync(commits[loser], HttpStatusCode.Conflict);
        Assert.Equal("Nexus.File:VersionConflict", error.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal("基础版本已变更，请确认最新版本后重试。", error.GetProperty("error").GetProperty("message").GetString());
        var path = paths[loser];
        var merged = await _client.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal("Merged", merged.GetProperty("status").GetString());
        await using var db = new Npgsql.NpgsqlConnection(_environment.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        await using var shift = new Npgsql.NpgsqlCommand("""
            UPDATE "UploadSessions" SET "ExpiresAt" = "ExpiresAt" - interval '2 hours' WHERE "Status" = 'Merged'
            """, db);
        Assert.Equal(1, await shift.ExecuteNonQueryAsync());
        var before = await _client.GetFromJsonAsync<JsonElement>(path);
        await ReadAsync(await _client.PostAsync(path + "/complete", null), HttpStatusCode.Conflict);
        var after = await _client.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal(before.GetProperty("expiresAt").GetDateTime(), after.GetProperty("expiresAt").GetDateTime());
        await ReadAsync(await _client.PatchAsJsonAsync(path + "/metadata", new { fileName = "wrong" }), HttpStatusCode.BadRequest);
        await ReadAsync(await _client.PatchAsJsonAsync(path + "/metadata", new { baseVersion = 4 }));
        Assert.Equal(path, PathOf(await CreateAsync(inputs[loser], fileSize: loser + 1)));
        var fifth = await ReadAsync(await _client.PostAsync(path + "/complete", null));
        Assert.Equal(5, fifth.GetProperty("version").GetInt32());
        Assert.Equal(loser + 1, fifth.GetProperty("size").GetInt64());
        Assert.True(JsonElement.DeepEquals(fifth, await CreateAsync(inputs[loser], fileSize: loser + 1)));
    }

    [Fact]
    public async Task File_session_validation_isolates_authenticated_uploads_even_when_anonymous_upload_is_enabled()
    {
        var metadata = new { requestId = "same" };
        Login("alice");
        var path = PathOf(await CreateAsync(metadata));
        Login("bob");
        await ReadAsync(await _client.GetAsync(path), HttpStatusCode.NotFound);
        await ReadAsync(await _client.DeleteAsync(path), HttpStatusCode.NotFound);
        await ReadAsync(await _client.GetAsync("/api/file/uploads/by-request/same"), HttpStatusCode.NotFound);
        Assert.NotEqual(path, PathOf(await CreateAsync(metadata)));
        _client.DefaultRequestHeaders.Authorization = null;
        await ReadAsync(await _client.GetAsync(path), HttpStatusCode.NotFound);
        Login("alice");
        Assert.Equal(path, PathOf(await CreateAsync(metadata)));
        Login("denied");
        using var denied = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Login("expired");
        using var expired = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
        Login("offline");
        await ReadAsync(await _client.GetAsync(path), HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task Async_publication_preserves_the_verified_creator_on_the_archive_task()
    {
        _environment.Settings["File:Worker:Groups:UploadMerge"] = "2";
        _environment.Settings["File:AsyncUploadCompletion"] = "true";
        var api = await FileHost.CreateAsync(["--environment", "Testing"], _environment.Settings, web =>
            web.UseTestServer().ConfigureServices(services =>
                services.AddHttpClient("Issuer").ConfigurePrimaryHttpMessageHandler(() => new SessionEndpoint())));
        await _environment.StartHostAsync(api);
        _client.Dispose();
        _client = api.GetTestClient();
        Login("alice");
        var path = PathOf(await CreateAsync(new { }));
        await ReadAsync(await _client.PostAsync(path + "/complete", null), HttpStatusCode.Accepted);
        using var worker = await FileWorker.CreateAsync([], _environment.Settings);
        await worker.StartAsync();
        try
        {
            await using var scope = worker.Services.CreateAsyncScope();
            var queue = scope.ServiceProvider.GetRequiredService<FileTaskQueue>();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            FileTask[] archives;
            do
            {
                await Task.Delay(100, timeout.Token);
                archives = await queue.ClaimAsync(FileTaskGroup.Archive, 2, TimeSpan.FromMinutes(1), timeout.Token);
            } while (archives.Length == 0);
            Assert.Equal(Guid.Parse("fb891192-04ca-4529-95bb-917c5ffc2094"), Assert.Single(archives).CreatorId);
            Login("bob");
            await ReadAsync(await _client.GetAsync(path), HttpStatusCode.NotFound);
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    [Fact]
    public async Task Restore_appends_a_distinct_current_version_and_preserves_pinned_downloads()
    {
        var first = await UploadAsync("abc", new { fileName = "original" });
        var fileId = first.GetProperty("fileId").GetGuid();
        var initialId = first.GetProperty("versionId").GetGuid();
        var root = $"/api/file/files/{fileId}";
        var version = $"{root}/versions/{initialId}";
        var second = await UploadAsync("xyz", new { fileId, baseVersion = 1 });
        var other = await UploadAsync("private", new { });
        var foreign = root + "/versions/" + other.GetProperty("versionId").GetGuid();
        foreach (var path in new[] { version + "/download", root + "/download" })
        {
            using var anonymous = await _client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        }
        var input = new { baseVersion = 2 };
        using var denied = await _client.PostAsJsonAsync(version + "/restore", input);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);

        Login("alice");
        await ReadAsync(await _client.GetAsync(foreign + "/download"), HttpStatusCode.NotFound);
        await ReadAsync(await _client.PostAsJsonAsync(foreign + "/restore", input), HttpStatusCode.NotFound);
        var restored = await ReadAsync(await _client.PostAsJsonAsync(version + "/restore", input));
        Assert.Equal("original", restored.GetProperty("fileName").GetString());
        Assert.Equal(3, restored.GetProperty("version").GetInt32());
        var restoredId = restored.GetProperty("versionId").GetGuid();
        Assert.NotEqual(initialId, restoredId);
        Assert.NotEqual(second.GetProperty("versionId").GetGuid(), restoredId);
        await ReadAsync(await _client.PostAsJsonAsync(version + "/restore", input), HttpStatusCode.Conflict);
        using var current = await _client.GetAsync(root + "/download");
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
        Assert.Equal("abc", await current.Content.ReadAsStringAsync());
        Assert.Equal("application/octet-stream", current.Content.Headers.ContentType?.MediaType);
        Assert.Equal(3, current.Content.Headers.ContentLength);
        Assert.Equal($"\"{restoredId}\"", current.Headers.ETag?.Tag);
        Assert.Equal("abc", await _client.GetStringAsync(version + "/download"));
        var secondId = second.GetProperty("versionId").GetGuid();
        Assert.Equal("xyz", await _client.GetStringAsync($"{root}/versions/{secondId}/download"));
        var fourth = await UploadAsync("fourth", new { fileId, baseVersion = 3 });
        Assert.Equal(4, fourth.GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task Range_resume_uses_the_pinned_version_or_restarts_with_the_new_version()
    {
        Login("alice");
        var first = await UploadAsync("abcdefghij", new { });
        var fileId = first.GetProperty("fileId").GetGuid();
        var path = $"/api/file/files/{fileId}/download";
        var fixedPath = $"/api/file/files/{fileId}/versions/" + first.GetProperty("versionId").GetGuid() + "/download";
        async Task<HttpResponseMessage> RangeAsync(string target, string bytes, string? validator = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, target);
            request.Headers.TryAddWithoutValidation("Range", bytes);
            if (validator != null) request.Headers.TryAddWithoutValidation("If-Range", validator);
            return await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        }

        using var head = await RangeAsync(path, "bytes=0-3");
        Assert.Equal(HttpStatusCode.PartialContent, head.StatusCode);
        Assert.Equal(4, head.Content.Headers.ContentLength);
        Assert.Equal("bytes 0-3/10", head.Content.Headers.ContentRange?.ToString());
        Assert.Contains("bytes", head.Headers.AcceptRanges);
        Assert.Equal("abcd", await head.Content.ReadAsStringAsync());
        var tag = Assert.IsType<System.Net.Http.Headers.EntityTagHeaderValue>(head.Headers.ETag);
        Assert.False(tag.IsWeak);
        await UploadAsync("1234567890", new { fileId, baseVersion = 1 });
        using var restart = await RangeAsync(path, "bytes=4-", tag.Tag);
        Assert.Equal(HttpStatusCode.OK, restart.StatusCode);
        Assert.NotEqual(tag, restart.Headers.ETag);
        Assert.Null(restart.Content.Headers.ContentRange);
        Assert.Equal("1234567890", await restart.Content.ReadAsStringAsync());
        using var reads = new S3Requests();
        using var resume = await RangeAsync(fixedPath, "bytes=4-", tag.Tag);
        Assert.Equal(HttpStatusCode.PartialContent, resume.StatusCode);
        Assert.Equal(tag, resume.Headers.ETag);
        Assert.Equal("efghij", await resume.Content.ReadAsStringAsync());
        reads.AssertRange("bytes=4-9", 6);
        using var tail = await RangeAsync(path, "bytes=-3");
        Assert.Equal("bytes 7-9/10", tail.Content.Headers.ContentRange?.ToString());
        Assert.Equal("890", await tail.Content.ReadAsStringAsync());
        reads.AssertRange("bytes=7-9", 3);
        using var clipped = await RangeAsync(path, "bytes=8-99");
        Assert.Equal("90", await clipped.Content.ReadAsStringAsync());
        foreach (var target in new[] { path, fixedPath })
        {
            foreach (var invalid in new[] { "bytes=10-", "bytes=-0" })
            {
                using var response = await RangeAsync(target, invalid);
                Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, response.StatusCode);
                Assert.Equal("bytes */10", response.Content.Headers.ContentRange?.ToString());
                Assert.Empty(await response.Content.ReadAsByteArrayAsync());
            }
        }
    }

}
