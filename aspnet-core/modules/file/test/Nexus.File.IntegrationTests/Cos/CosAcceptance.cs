using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace Nexus.File.IntegrationTests.Cos;

internal sealed partial class CosSmoke
{
    private const string Storages = "/api/file/storages";

    private async Task AcceptanceAsync(Guid cos, CosInventory inventory, CosNetwork network)
    {
        var instances = await ReadAsync(await _client.GetAsync(Storages));
        var disk = instances.GetProperty("items").EnumerateArray().Single(item =>
            item.GetProperty("provider").GetString() == "Disk").GetProperty("id").GetGuid();
        _report.WriteLine("empty and ordinary");
        await DownloadAsync(await UploadAsync("", new { }), []);
        await LargeOrdinaryAsync();
        _report.WriteLine("cancellation");
        var pending = await CreateAsync(new { }, fileSize: 3);
        var upload = pending.GetProperty("uploadId").GetGuid();
        await PartAsync(PathOf(pending), 1, "tmp"u8.ToArray());
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync(PathOf(pending))).StatusCode);
        await inventory.CheckCancelledAsync(upload, false);
        _report.WriteLine($"aborted, inventory pages={await inventory.CheckPagesAsync(network)}");

        _report.WriteLine("disk to COS");
        await SelectAsync(disk);
        var first = await UploadAsync("on disk", new { });
        var fileId = first.GetProperty("fileId").GetGuid();
        await SelectAsync(cos);
        var second = await UploadAsync("on COS", new { fileId, baseVersion = 1 });
        await DeniedAsync(DownloadPath(second));
        _report.WriteLine("resume, rollback and drain");
        await ResumeAsync(cos, disk);
        _report.WriteLine($"cleanup worker, inventory pages={await inventory.CheckPagesAsync(network)}");
        await RunWorkerAsync(async worker =>
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
            while (!worker.HasExited)
            {
                await Task.Delay(500, timeout.Token);
                var tasks = await _client.GetFromJsonAsync<JsonElement>(
                    "/api/file/tasks?type=Cleanup&status=Completed", timeout.Token);
                if (tasks.GetProperty("items").GetArrayLength() > 0) return;
            }
            throw new InvalidOperationException();
        }, cleanup: true);
        await inventory.CheckCancelledAsync(upload, true);
        await StatusAsync(cos, "ReadOnly");
        await DownloadAsync(first, "on disk"u8.ToArray());
        await DownloadAsync(second, "on COS"u8.ToArray());
        var version = $"/api/file/files/{fileId}/versions/{first.GetProperty("versionId")}";
        var restored = await ReadAsync(await _client.PostAsJsonAsync(version + "/restore", new { baseVersion = 2 }));
        Assert.Equal(3, restored.GetProperty("version").GetInt32());
        Assert.Equal("on disk", await _client.GetStringAsync($"/api/file/files/{fileId}/download"));
        await StatusAsync(cos, "Disabled");
        using var blocked = await _client.GetAsync(DownloadPath(second));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, blocked.StatusCode);
        await StatusAsync(cos, "Enabled");
        await DownloadAsync(second, "on COS"u8.ToArray());
        await inventory.CheckAsync(3);
    }

    private async Task SelectAsync(Guid id)
    {
        using var response = await _client.PostAsync($"{Storages}/{id}/default", null);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private async Task StatusAsync(Guid id, string status, HttpStatusCode expected = HttpStatusCode.NoContent)
    {
        using var response = await _client.PutAsJsonAsync($"{Storages}/{id}/status", new { status });
        Assert.Equal(expected, response.StatusCode);
    }

    private static string DownloadPath(JsonElement result) =>
        $"/api/file/files/{result.GetProperty("fileId")}/versions/{result.GetProperty("versionId")}/download";

    private async Task DeniedAsync(string path)
    {
        foreach (var (identity, expected) in new[] { ("", HttpStatusCode.Unauthorized),
                     ("denied", HttpStatusCode.Forbidden), ("offline", HttpStatusCode.ServiceUnavailable) })
        {
            if (identity.Length == 0) _client.DefaultRequestHeaders.Authorization = null;
            else Login(identity);
            using var download = await _client.GetAsync(path);
            Assert.Equal(expected, download.StatusCode);
            Assert.DoesNotContain("on COS", await download.Content.ReadAsStringAsync());
            using var list = await _client.GetAsync(Storages);
            Assert.Equal(expected, list.StatusCode);
            using var create = await _client.PostAsJsonAsync("/api/file/uploads",
                new { originalFileName = "denied", fileSize = 3, metadata = new { } });
            Assert.Equal(expected, create.StatusCode);
        }
        Login("alice");
    }

    private async Task LargeOrdinaryAsync()
    {
        const int size = 129 * 1024 * 1024;
        using var form = new MultipartFormDataContent();
        await using var file = new FileStream(Path.Combine(_root.FullName, "source"), FileMode.CreateNew,
            FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.DeleteOnClose);
        file.SetLength(size);
        var digest = await SHA256.HashDataAsync(file);
        file.Position = 0;
        form.Add(new StreamContent(file), "file", "large.bin");
        var result = await ReadAsync(await _client.PostAsync("/api/file/files", form));
        await CheckDigestAsync(result, size, digest);
    }

    private async Task CheckDigestAsync(JsonElement result, int size, byte[] expected)
    {
        Assert.Equal(size, result.GetProperty("size").GetInt32());
        using var response = await _client.GetAsync(DownloadPath(result), HttpCompletionOption.ResponseHeadersRead);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(size, response.Content.Headers.ContentLength);
        await using var body = await response.Content.ReadAsStreamAsync();
        var digest = await SHA256.HashDataAsync(body);
        Assert.Equal(expected, digest);
        _report.WriteLine($"bytes={size} SHA256={Convert.ToHexStringLower(digest)}");
    }

    private async Task ResumeAsync(Guid cos, Guid disk)
    {
        const int chunk = 8 * 1024 * 1024;
        const int size = 128 * chunk;
        var data = new byte[chunk];
        // 在另一个 API 宿主写入首批分片并停止，再从新宿主查回。
        _client.Dispose();
        var api = await StartApiAsync();
        _client = api.GetTestClient();
        Login("alice");
        var session = await CreateAsync(new { requestId = "cos-resume" }, fileSize: size);
        var path = PathOf(session);
        foreach (var number in new[] { 128, 2 })
        {
            Array.Fill(data, (byte)number);
            await PartAsync(path, number, data);
        }
        _client.Dispose();
        await api.StopAsync();
        _client = (await StartApiAsync()).GetTestClient();
        Login("alice");
        const string byRequest = "/api/file/uploads/by-request/cos-resume";
        var resumed = await ReadAsync(await _client.GetAsync(byRequest));
        Assert.Equal(path, PathOf(resumed));
        var received = resumed.GetProperty("receivedParts").EnumerateArray().Select(range =>
            (range.GetProperty("start").GetInt32(), range.GetProperty("end").GetInt32())).ToArray();
        Assert.Equal([(2, 2), (128, 128)], received);

        await SelectAsync(disk);
        await StatusAsync(cos, "Draining");
        await StatusAsync(cos, "ReadOnly", HttpStatusCode.Conflict);
        await DownloadAsync(await UploadAsync("rollback", new { }), "rollback"u8.ToArray());
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (var i = 1; i <= 128; i++)
        {
            Array.Fill(data, (byte)i);
            hash.AppendData(data);
            if (i is not (2 or 128)) await PartAsync(path, i, data);
        }
        await ReadAsync(await _client.PostAsync(path + "/complete", null), HttpStatusCode.Accepted);
        await RunWorkerAsync(async worker =>
        {
            var result = await WaitAsync(worker, path);
            Assert.Equal(1, result.GetProperty("version").GetInt32());
            var repeated = await ReadAsync(await _client.PostAsync(path + "/complete", null));
            Assert.True(JsonElement.DeepEquals(result, repeated));
            Assert.True(JsonElement.DeepEquals(result, await ReadAsync(await _client.GetAsync(byRequest))));
            await CheckDigestAsync(result, size, hash.GetHashAndReset());
            var download = DownloadPath(result);
            using var tail = new HttpRequestMessage(HttpMethod.Get, download);
            tail.Headers.Range = new RangeHeaderValue(size - 3, null);
            using var response = await _client.SendAsync(tail);
            Assert.Equal(HttpStatusCode.PartialContent, response.StatusCode);
            Assert.Equal($"bytes {size - 3}-{size - 1}/{size}", response.Content.Headers.ContentRange?.ToString());
            Assert.Equal(new byte[] { 128, 128, 128 }, await response.Content.ReadAsByteArrayAsync());
            using var past = new HttpRequestMessage(HttpMethod.Get, download);
            past.Headers.Range = new RangeHeaderValue(size, null);
            using var invalid = await _client.SendAsync(past);
            Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, invalid.StatusCode);
            _report.WriteLine("replay, 206 and 416 OK");
        });
    }
}
