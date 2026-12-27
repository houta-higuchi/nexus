using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Nexus.File.IntegrationTests.Fixtures;
using SkiaSharp;
using Xunit;

namespace Nexus.File.IntegrationTests.Storages;

public sealed class StorageRollbackTests : FileApiTestBase
{
    private const string Storages = "/api/file/storages";

    public StorageRollbackTests()
    {
    }

    private sealed class VirtualHostFactAttribute : FactAttribute
    {
        public VirtualHostFactAttribute()
        {
            if (!TransferStorage.UsesVirtualHost) Skip = "需要 Fixtures/run-s3.sh virtual 的隔离回环桶";
        }
    }

    protected override async Task ConfigureStorageAsync()
    {
        var settings = _environment.Settings;
        TransferStorage.ConfigureLocation(settings.GetSection("File:Locations:remote"));
        settings["File:StorageKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        settings["File:AsyncUploadCompletion"] = "true";
        settings["File:Worker:Groups:UploadMerge"] = "1";
        settings["File:Worker:Groups:Thumbnail"] = "1";
        settings["File:AllowAnonymousUpload"] = "false";

        // 模拟 kkFileView 的 PNG 透传。用无登录态的客户端向本次 API 回源，不访问外部地址。
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var renderer = builder.Build();
        static Uri Source(string value) => new Uri(Encoding.UTF8.GetString(Convert.FromBase64String(value)));
        renderer.MapGet("/onlinePreview", (string url) => $"<img data-original-url=\"{Source(url).AbsoluteUri}\">");
        renderer.MapGet("/getCorsFile", async (string urlPath, CancellationToken ct) =>
        {
            var source = Source(urlPath);
            Assert.StartsWith("/internal/file-preview/", source.AbsolutePath);
            using var client = _services.GetRequiredService<IHost>().GetTestClient();
            return Results.Bytes(await client.GetByteArrayAsync(source.PathAndQuery, ct), "image/png");
        });
        await _environment.StartHostAsync(renderer);
        settings["File:Preview:Renderer"] = renderer.Urls.Single();
        settings["File:Preview:Origin"] = "http://localhost";
    }

    [VirtualHostFact]
    public async Task Switching_back_to_disk_preserves_both_sessions_and_version_history()
    {
        Login("alice");
        var disk = Assert.Single(await ListAsync()).GetProperty("id").GetGuid();
        var firstImage = Png(96, 48);
        var secondImage = Png(48, 96);
        var first = await PublishAsync(firstImage, new { });
        var fileId = first.GetProperty("fileId").GetGuid();
        var file = $"/api/file/files/{fileId}";
        var onDisk = PathOf(await CreateAsync(new { }, fileSize: 3));
        var registered = await ReadAsync(await _client.PostAsJsonAsync(Storages, new
        {
            name = "隔离桶", provider = "S3", location = "remote",
            accessKey = Environment.GetEnvironmentVariable("AWS_ACCESS_KEY_ID"),
            secretKey = Environment.GetEnvironmentVariable("AWS_SECRET_ACCESS_KEY")
        }));
        var remote = registered.GetProperty("id").GetGuid();
        await SetDefaultAsync(remote);
        var oldSession = await FinishAsync(onDisk, "old"u8.ToArray(), 1);
        await AssertDownloadAsync(VersionPath(oldSession), "old"u8.ToArray());
        var second = await PublishAsync(secondImage, new { fileId, baseVersion = 1 });
        Assert.Equal(fileId, second.GetProperty("fileId").GetGuid());
        await AssertDownloadAsync(file, secondImage);
        await AssertUsageAsync(disk, firstImage.Length + 3, secondImage.Length);

        var onRemote = PathOf(await CreateAsync(new { }, fileSize: 6));
        await SetDefaultAsync(disk);
        await StatusAsync(remote, "Draining");
        await SetDefaultAsync(remote, HttpStatusCode.Conflict);
        await StatusAsync(remote, "ReadOnly", HttpStatusCode.Conflict);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.DeleteAsync($"{Storages}/{remote}")).StatusCode);
        var local = await UploadAsync("back", new { });

        _client.Dispose();
        await _services.GetRequiredService<IHost>().StopAsync();
        var restarted = await StartApiAsync();
        _services = restarted.Services;
        _client = restarted.GetTestClient();
        Login("alice");
        var drained = await FinishAsync(onRemote, "remote"u8.ToArray(), 2);
        await StatusAsync(remote, "ReadOnly");
        await SetDefaultAsync(remote, HttpStatusCode.Conflict);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.DeleteAsync($"{Storages}/{remote}")).StatusCode);
        await AssertDownloadAsync(VersionPath(drained), "remote"u8.ToArray());
        await AssertDownloadAsync(VersionPath(local), "back"u8.ToArray());
        await AssertImageAsync(first, firstImage, 48, 24);
        await AssertImageAsync(second, secondImage, 24, 48);
        var restored = await ReadAsync(await _client.PostAsJsonAsync(VersionPath(first) + "/restore", new { baseVersion = 2 }));
        Assert.Equal(3, restored.GetProperty("version").GetInt32());
        var history = await ReadAsync(await _client.GetAsync(file + "/versions"));
        var ids = new[] { restored, second, first }.Select(v => v.GetProperty("versionId").GetGuid()).ToArray();
        Assert.Equal(3, ids.Distinct().Count());
        Assert.Equal(ids, history.GetProperty("items").EnumerateArray().Select(v => v.GetProperty("versionId").GetGuid()));
        await AssertDownloadAsync(file, firstImage);
        await AssertDownloadAsync(VersionPath(first), firstImage);
        await AssertDownloadAsync(VersionPath(second), secondImage);
        await AssertUsageAsync(disk, firstImage.Length + 7, secondImage.Length + 6);

        await StatusAsync(remote, "Disabled");
        await SetDefaultAsync(remote, HttpStatusCode.Conflict);
        foreach (var suffix in new[] { "/download", "/preview", "/thumbnail?size=small" })
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await _client.GetAsync(VersionPath(second) + suffix)).StatusCode);
        await AssertDownloadAsync(file, firstImage);
    }

    private async Task<JsonElement[]> ListAsync() =>
        (await ReadAsync(await _client.GetAsync(Storages))).GetProperty("items").EnumerateArray().ToArray();

    private async Task AssertUsageAsync(Guid disk, long diskBytes, long remoteBytes)
    {
        var list = await ListAsync();
        Assert.Equal(diskBytes, list.Single(x => x.GetProperty("id").GetGuid() == disk).GetProperty("usedBytes").GetInt64());
        Assert.Equal(remoteBytes, list.Single(x => x.GetProperty("provider").GetString() == "S3").GetProperty("usedBytes").GetInt64());
        Assert.Equal(diskBytes, new DirectoryInfo(Path.Combine(_root.FullName, "blobs")).GetFiles("*", SearchOption.AllDirectories).Sum(f => f.Length));
    }

    private async Task SetDefaultAsync(Guid id, HttpStatusCode expected = HttpStatusCode.NoContent)
    {
        using var response = await _client.PostAsync($"{Storages}/{id}/default", null);
        Assert.Equal(expected, response.StatusCode);
    }

    private async Task StatusAsync(Guid id, string status, HttpStatusCode expected = HttpStatusCode.NoContent)
    {
        using var response = await _client.PutAsJsonAsync($"{Storages}/{id}/status", new { status });
        Assert.Equal(expected, response.StatusCode);
    }

    private async Task<JsonElement> FinishAsync(string path, byte[] bytes, int thumbnails)
    {
        using var part = new ByteArrayContent(bytes);
        part.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PutAsync(path + "/parts/1", part)).StatusCode);
        await ReadAsync(await _client.PostAsync(path + "/complete", null), HttpStatusCode.Accepted);
        using var worker = StartMergeWorker("File:DiskRoot", "File:StorageKey", "File:Worker:Groups:Thumbnail",
            "File:Locations:remote:Endpoint", "File:Locations:remote:Bucket", "File:Locations:remote:Region",
            "File:Locations:remote:AddressingStyle");
        worker.BeginOutputReadLine();
        worker.BeginErrorReadLine();
        try
        {
            var wait = int.TryParse(Environment.GetEnvironmentVariable("NEXUS_FILE_TEST_WORKER_SECONDS"), out var seconds)
                ? Math.Clamp(seconds, 60, 900) : 60;
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(wait));
            while (true)
            {
                Assert.False(worker.HasExited, "独立 Worker 在完成合并和缩略图前退出");
                await Task.Delay(250, limit.Token);
                var session = await _client.GetFromJsonAsync<JsonElement>(path, limit.Token);
                if (session.TryGetProperty("completionError", out var error))
                    Assert.Fail($"第 {thumbnails} 次 Worker 合并失败，错误码 {error.GetString()}");
                if (session.GetProperty("status").GetString() != "Completed") continue;
                var tasks = await _client.GetFromJsonAsync<JsonElement>("/api/file/tasks?type=Thumbnail", limit.Token);
                var items = tasks.GetProperty("items").EnumerateArray().ToArray();
                Assert.DoesNotContain(items, item => item.GetProperty("status").GetString() == "Failed");
                if (items.Count(item => item.GetProperty("status").GetString() == "Completed") == thumbnails)
                    return session;
            }
        }
        finally
        {
            if (!worker.HasExited) worker.Kill();
            await worker.WaitForExitAsync();
        }
    }

    private static byte[] Png(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Blue);
        using var image = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return image.ToArray();
    }

    private async Task<JsonElement> PublishAsync(byte[] png, object metadata)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(png), "file", "sample.png");
        form.Add(new StringContent(JsonSerializer.Serialize(metadata)), "metadata");
        return await ReadAsync(await _client.PostAsync("/api/file/files", form));
    }

    private static string VersionPath(JsonElement result) =>
        $"/api/file/files/{result.GetProperty("fileId")}/versions/{result.GetProperty("versionId")}";

    private async Task AssertDownloadAsync(string path, byte[] expected) =>
        Assert.Equal(SHA256.HashData(expected), SHA256.HashData(await _client.GetByteArrayAsync(path + "/download")));

    private async Task AssertImageAsync(JsonElement result, byte[] expected, int width, int height)
    {
        var path = VersionPath(result);
        Assert.Equal(expected, await _client.GetByteArrayAsync(path + "/preview"));
        using var thumbnail = SKBitmap.Decode(await _client.GetByteArrayAsync(path + "/thumbnail?size=small"));
        Assert.Equal(width, thumbnail.Width);
        Assert.Equal(height, thumbnail.Height);
    }
}
