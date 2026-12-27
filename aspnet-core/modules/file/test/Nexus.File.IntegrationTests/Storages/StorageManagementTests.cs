using Nexus.File.Worker;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.File.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.File.IntegrationTests.Storages;

public sealed class StorageManagementTests : FileApiTestBase
{
    private const string Root = "/api/file/storages";

    public StorageManagementTests()
    {
    }

    private async Task<JsonElement[]> ListAsync() =>
        (await ReadAsync(await _client.GetAsync(Root))).GetProperty("items").EnumerateArray().ToArray();

    [Fact]
    public async Task Only_admitted_users_can_review_physical_usage()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync(Root)).StatusCode);
        Login("denied");
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(Root)).StatusCode);
        Login("alice");
        await UploadAsync("abc", new { });
        await UploadAsync("abc", new { });
        await UploadAsync("1234", new { });
        var disk = Assert.Single(await ListAsync());
        Assert.True(disk.GetProperty("isDefault").GetBoolean());
        Assert.Equal("Enabled", disk.GetProperty("status").GetString());
        Assert.Equal(2, disk.GetProperty("objectCount").GetInt64());
        Assert.Equal(7, disk.GetProperty("usedBytes").GetInt64());
        Assert.Equal(2, Directory.GetFiles(Path.Combine(_root.FullName, "blobs"), "*", SearchOption.AllDirectories).Length);
    }

    protected override Task ConfigureStorageAsync()
    {
        _environment.Settings["File:Locations:spare:DiskRoot"] = Path.Combine(_root.FullName, "spare");
        return Task.CompletedTask;
    }

    private async Task<Guid> SpareAsync()
    {
        var storage = await ReadAsync(await _client.PostAsJsonAsync(Root,
            new { name = "备用", provider = "Disk", location = "spare" }));
        return storage.GetProperty("id").GetGuid();
    }

    private static string Download(JsonElement result) =>
        $"/api/file/files/{result.GetProperty("fileId")}/versions/{result.GetProperty("versionId")}/download";

    [Fact]
    public async Task Default_switch_preserves_session_and_version_location()
    {
        Login("alice");
        var spare = await SpareAsync();
        var path = PathOf(await CreateAsync(new { }, fileSize: 3));
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync($"{Root}/{spare}/default", null)).StatusCode);
        await PartAsync(path, 1, "old"u8.ToArray());
        var first = await ReadAsync(await _client.PostAsync(path + "/complete", null));
        var second = await UploadAsync("next", new { fileId = first.GetProperty("fileId"), baseVersion = 1 });
        Assert.Equal("old", await _client.GetStringAsync(Download(first)));
        Assert.Equal("next", await _client.GetStringAsync(Download(second)));
        var list = await ListAsync();
        Assert.Equal(3, list.Single(x => !x.GetProperty("isDefault").GetBoolean()).GetProperty("usedBytes").GetInt64());
        Assert.Equal(4, list.Single(x => x.GetProperty("id").GetGuid() == spare).GetProperty("usedBytes").GetInt64());
        var stored = Assert.Single(Directory.GetFiles(Path.Combine(_root.FullName, "spare", "blobs"), "*", SearchOption.AllDirectories));
        Assert.Equal("next", await System.IO.File.ReadAllTextAsync(stored));
    }

    private async Task PartAsync(string path, int part, byte[] bytes, HttpStatusCode expected = HttpStatusCode.NoContent)
    {
        using var body = new ByteArrayContent(bytes);
        body.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        using var response = await _client.PutAsync($"{path}/parts/{part}", body);
        Assert.Equal(expected, response.StatusCode);
    }

    private async Task StatusAsync(Guid id, string status, HttpStatusCode expected = HttpStatusCode.NoContent)
    {
        using var response = await _client.PutAsJsonAsync($"{Root}/{id}/status", new { status });
        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Drain_allows_ninety_percent_session_and_never_falls_back()
    {
        await TransferStorage.ConfigureAsync(_environment.Settings);
        Login("alice");
        var storage = Assert.Single(await ListAsync());
        Assert.Equal(TransferStorage.UsesS3 ? "S3" : "Disk", storage.GetProperty("provider").GetString());
        var primary = storage.GetProperty("id").GetGuid();
        var spare = await SpareAsync();
        const int chunk = 8 * 1024 * 1024;
        var path = PathOf(await CreateAsync(new { }, fileSize: 10 * chunk));
        var bytes = new byte[chunk];
        for (var i = 1; i <= 9; i++) await PartAsync(path, i, bytes);
        await StatusAsync(primary, "ReadOnly", HttpStatusCode.Conflict);
        await StatusAsync(primary, "Draining");
        await StatusAsync(primary, "ReadOnly", HttpStatusCode.Conflict);
        await RefuseNewAsync();
        await PartAsync(path, 10, bytes);
        var first = await ReadAsync(await _client.PostAsync(path + "/complete", null));
        await StatusAsync(primary, "ReadOnly");
        await RefuseNewAsync();
        using var read = await _client.GetAsync(Download(first), HttpCompletionOption.ResponseHeadersRead);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        await StatusAsync(primary, "Disabled");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await _client.GetAsync(Download(first))).StatusCode);
        await RefuseNewAsync();
        Assert.False(Directory.Exists(Path.Combine(_root.FullName, "spare")));
        Assert.Equal(0, (await ListAsync()).Single(x => x.GetProperty("id").GetGuid() == spare).GetProperty("objectCount").GetInt64());
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync($"{Root}/{spare}/default", null)).StatusCode);
        var next = await UploadAsync("explicit", new { });
        Assert.Equal("explicit", await _client.GetStringAsync(Download(next)));
        var session = PathOf(await CreateAsync(new { }, fileSize: 1));
        await PartAsync(session, 1, [1]);
        await ReadAsync(await _client.PostAsync(session + "/complete", null));
        Assert.Equal(2, (await ListAsync()).Single(x => x.GetProperty("id").GetGuid() == spare).GetProperty("objectCount").GetInt64());
    }

    private async Task RefuseNewAsync()
    {
        var ordinary = await UploadAsync("no", new { }, HttpStatusCode.ServiceUnavailable);
        var multipart = await CreateAsync(new { }, HttpStatusCode.ServiceUnavailable, 1);
        foreach (var error in new[] { ordinary, multipart })
            Assert.Equal("Nexus.File:DefaultStorageUnavailable", error.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Missing_default_and_emergency_stop_do_not_redirect_writes()
    {
        Login("alice");
        var id = Assert.Single(await ListAsync()).GetProperty("id").GetGuid();
        var spare = await SpareAsync();
        var path = PathOf(await CreateAsync(new { }, fileSize: 1));
        var empty = PathOf(await CreateAsync(new { }));
        await StatusAsync(id, "Disabled");
        await PartAsync(path, 1, [1], HttpStatusCode.ServiceUnavailable);
        await ReadAsync(await _client.PostAsync(empty + "/complete", null), HttpStatusCode.ServiceUnavailable);
        await using var db = new Npgsql.NpgsqlConnection(_environment.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        await using var unset = new Npgsql.NpgsqlCommand("""UPDATE "StorageInstances" SET "IsDefault"=false""", db);
        await unset.ExecuteNonQueryAsync();
        await RefuseNewAsync();
        Assert.False(Directory.Exists(Path.Combine(_root.FullName, "spare")));
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync($"{Root}/{spare}/default", null)).StatusCode);
        await UploadAsync("new", new { });
        await PartAsync(path, 1, [1], HttpStatusCode.ServiceUnavailable);
        await StatusAsync(id, "Enabled");
        await PartAsync(path, 1, [1]);
    }

    [Fact]
    public async Task Cancelled_session_with_inflight_part_still_prevents_read_only()
    {
        Login("alice");
        var id = Assert.Single(await ListAsync()).GetProperty("id").GetGuid();
        var path = PathOf(await CreateAsync(new { }, fileSize: 2));
        var spare = await SpareAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync($"{Root}/{spare}/default", null)).StatusCode);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var part = new PausedContent(release.Task);
        part.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        var upload = _client.PutAsync(path + "/parts/1", part);
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            while (!Directory.EnumerateFiles(_root.FullName, "*.upload", SearchOption.AllDirectories).Any())
                await Task.Delay(50, timeout.Token);
            await StatusAsync(id, "Draining");
            Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await _client.DeleteAsync($"{Root}/{id}")).StatusCode);
            await StatusAsync(id, "ReadOnly", HttpStatusCode.Conflict);
        }
        finally
        {
            release.TrySetResult();
            using var response = await upload;
            part.Dispose();
        }
        await StatusAsync(id, "ReadOnly");
    }

    [Fact]
    public async Task Cleanup_skips_cancelled_upload_while_a_part_is_still_being_written()
    {
        Login("alice");
        var path = PathOf(await CreateAsync(new { }, fileSize: 2));
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var part = new PausedContent(release.Task);
        part.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        var settings = _environment.Settings;
        settings["File:Worker:PollMilliseconds"] = "100";
        settings["File:Worker:Cleanup:IntervalSeconds"] = "1";
        settings["File:Worker:Groups:Cleanup"] = "1";
        using var worker = await FileWorker.CreateAsync([], settings);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var upload = _client.PutAsync(path + "/parts/1", part);
        try
        {
            while (!Directory.EnumerateFiles(_root.FullName, "*.upload", SearchOption.AllDirectories).Any())
                await Task.Delay(50, timeout.Token);
            Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync(path)).StatusCode);
            await worker.StartAsync(timeout.Token);
            while ((await ReadAsync(await _client.GetAsync("/api/file/tasks?type=Cleanup&status=Completed")))
                .GetProperty("items").GetArrayLength() == 0)
                await Task.Delay(100, timeout.Token);
            Assert.Single(_root.GetFiles("*.upload", SearchOption.AllDirectories));
        }
        finally
        {
            release.TrySetResult();
        }
        using var response = await upload;
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        while (_root.GetFiles("*", SearchOption.AllDirectories).Length > 0) await Task.Delay(100, timeout.Token);
        await worker.StopAsync(default);
    }

    private sealed class PausedContent : HttpContent
    {
        private readonly Task _release;

        public PausedContent(Task release)
        {
            _release = release;
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 2;
            return true;
        }

        protected override async Task SerializeToStreamAsync(Stream destination, TransportContext? context)
        {
            await destination.WriteAsync(new byte[] { 1 });
            await destination.FlushAsync();
            await _release.WaitAsync(TimeSpan.FromSeconds(20));
            await destination.WriteAsync(new byte[] { 2 });
        }
    }

    [Fact]
    public async Task Location_is_fixed_renames_are_safe_and_referenced_storage_cannot_be_deleted()
    {
        Login("alice");
        var disk = Assert.Single(await ListAsync()).GetProperty("id").GetGuid();
        var spare = await SpareAsync();
        await ReadAsync(await _client.PostAsJsonAsync(Root, new { name = "duplicate", provider = "Disk", location = "spare" }),
            HttpStatusCode.Conflict);
        await ReadAsync(await _client.PostAsJsonAsync(Root, new { name = "bad", provider = "Disk", location = "../x" }),
            HttpStatusCode.BadRequest);
        var path = $"{Root}/{disk}";
        var file = await UploadAsync("kept", new { });
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync($"{Root}/{spare}/default", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.DeleteAsync(path)).StatusCode);
        await ReadAsync(await _client.PutAsJsonAsync(path, new { name = "bad", location = "spare" }), HttpStatusCode.Conflict);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PutAsJsonAsync(path, new { name = "历史盘" })).StatusCode);
        Assert.Equal("kept", await _client.GetStringAsync(Download(file)));
        Assert.Equal("历史盘", (await ListAsync()).Single(x => x.GetProperty("id").GetGuid() == disk).GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync(path + "/default", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{Root}/{spare}")).StatusCode);
        Assert.Single(await ListAsync());
    }

    [Fact]
    public async Task Connection_test_performs_real_disk_probe_without_creating_blobs()
    {
        Login("alice");
        var spare = await SpareAsync();
        var probe = $"{Root}/{spare}/test";
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync(probe, null)).StatusCode);
        var root = Path.Combine(_root.FullName, "spare");
        Assert.Empty(Directory.GetFiles(root, "*", SearchOption.AllDirectories));
        Directory.Delete(root, true);
        await System.IO.File.WriteAllTextAsync(root, "not a directory");
        await ReadAsync(await _client.PostAsync(probe, null), HttpStatusCode.ServiceUnavailable);
        await StatusAsync(spare, "Disabled");
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsync(probe, null)).StatusCode);
    }

    [Fact]
    public async Task Original_disk_rejects_host_location_drift_after_first_upload()
    {
        Login("alice");
        var file = await UploadAsync("retained", new { });
        var changed = Path.Combine(_root.FullName, "relocated");
        _environment.Settings["File:DiskRoot"] = changed;
        await RefuseNewAsync();
        Assert.False(Directory.Exists(changed));
        _environment.Settings["File:DiskRoot"] = _root.FullName;
        Assert.Equal("retained", await _client.GetStringAsync(Download(file)));
    }
}
