using System.Diagnostics;
using System.Buffers.Binary;
using Nexus.File.Worker;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.HttpApi.Host;
using System.Net;
using System.Text.Json;
using Nexus.File.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.File.IntegrationTests.Files;

public sealed class PreviewTests : FileApiTestBase
{
    public PreviewTests()
    {
    }

    private async Task<string> PublishAsync(string name, byte[] bytes, object? metadata = null)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(bytes), "file", name);
        if (metadata != null) form.Add(new StringContent(JsonSerializer.Serialize(metadata)), "metadata");
        var result = await ReadAsync(await _client.PostAsync("/api/file/files", form));
        return $"/api/file/files/{result.GetProperty("fileId")}/versions/{result.GetProperty("versionId")}";
    }

    [Fact]
    public async Task Disabled_preview_requires_access_and_leaves_browsing_and_transfers_available()
    {
        var path = await PublishAsync("report.pdf", "%PDF-1.7"u8.ToArray());
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync(path + "/preview")).StatusCode);
        Login("denied");
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync(path + "/preview")).StatusCode);
        Login("alice");
        var response = await ReadAsync(await _client.GetAsync(path + "/preview"), HttpStatusCode.ServiceUnavailable);
        Assert.Equal("Nexus.File:PreviewDisabled", response.GetProperty("error").GetProperty("code").GetString());
        await ReadAsync(await _client.GetAsync("/api/file/files"));
        Assert.Equal("%PDF-1.7", await _client.GetStringAsync(path + "/download"));
        await PublishAsync("other.pdf", "other"u8.ToArray());
    }

    private sealed class KkFactAttribute : FactAttribute
    {
        public KkFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("NEXUS_FILE_KK") == null)
                Skip = "需配置隔离 kkFileView、回源端口与样本目录";
        }
    }

    [KkFact]
    public async Task Isolated_renderer_keeps_same_name_and_revisions_separate()
    {
        var settings = _environment.Settings;
        var origin = "http://127.0.0.1:" + int.Parse(Environment.GetEnvironmentVariable("NEXUS_FILE_PORT")!);
        var samples = Environment.GetEnvironmentVariable("NEXUS_FILE_SAMPLES")!;
        settings["File:Preview:Renderer"] = Environment.GetEnvironmentVariable("NEXUS_FILE_KK");
        settings["File:Preview:Origin"] = origin;
        var api = await FileHost.CreateAsync(["--environment", "Testing"], settings, web =>
            web.UseUrls(origin).ConfigureServices(services =>
                services.AddHttpClient("Issuer").ConfigurePrimaryHttpMessageHandler(() => new SessionEndpoint())));
        await _environment.StartHostAsync(api);
        _client.Dispose();
        _client = new HttpClient { BaseAddress = new Uri(origin) };
        Login("alice");
        foreach (var ext in new[] { "png", "pdf", "docx" })
        {
            var a = await System.IO.File.ReadAllBytesAsync(Path.Combine(samples, "sample." + ext));
            var b = await System.IO.File.ReadAllBytesAsync(Path.Combine(samples, "revised." + ext));
            var name = "report." + ext;
            var first = await PublishAsync(name, a);
            var version = await PublishAsync(name, b, new { fileId = first.Split('/')[4], baseVersion = 1 });
            var other = await PublishAsync(name, a);
            async Task<byte[]> RenderAsync(string path)
            {
                using var result = await _client.GetAsync(path + "/preview");
                var data = await result.Content.ReadAsByteArrayAsync();
                Assert.True(result.IsSuccessStatusCode, $"{ext} {result.StatusCode} {await result.Content.ReadAsStringAsync()}");
                Assert.Equal(ext == "png" ? "image/png" : "application/pdf", result.Content.Headers.ContentType?.MediaType);
                if (ext == "docx") Assert.True(data.AsSpan().StartsWith("%PDF-"u8));
                return data;
            }

            var initial = await RenderAsync(first);
            var current = await RenderAsync(version);
            Assert.NotEqual(initial, current);
            Assert.Equal(initial, await RenderAsync(first));
            var duplicate = await RenderAsync(other);
            Assert.NotEqual(current, duplicate);
            if (ext != "docx")
            {
                Assert.Equal(a, initial);
                Assert.Equal(b, current);
                Assert.Equal(a, duplicate);
            }
        }
        if (Environment.GetEnvironmentVariable("NEXUS_FILE_BROWSER") is { } folder)
        {
            var start = new ProcessStartInfo("node")
            {
                WorkingDirectory = folder,
                RedirectStandardOutput = true
            };
            start.ArgumentList.Add("--test");
            start.ArgumentList.Add("tests/preview.test.mjs");
            start.Environment["NEXUS_FILE_PREVIEW_API"] = origin;
            using var run = Process.Start(start)!;
            var output = await run.StandardOutput.ReadToEndAsync();
            await run.WaitForExitAsync();
            Assert.True(run.ExitCode == 0, output);
        }
    }

    [Fact]
    public async Task Timeout_revokes_source_and_unsupported_preview_keeps_files_available()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var renderer = builder.Build();
        string? callback = null;
        renderer.MapGet("/onlinePreview", async (string url, CancellationToken ct) =>
        {
            callback = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(url));
            await Task.Delay(TimeSpan.FromSeconds(8), ct);
        });
        await renderer.StartAsync();
        var settings = _environment.Settings;
        settings["File:Preview:Renderer"] = renderer.Urls.Single();
        settings["File:Preview:Origin"] = "http://127.0.0.1:51717";
        settings["File:Preview:TimeoutSeconds"] = "1";
        var api = await FileHost.CreateAsync(["--environment", "Testing"], settings, web =>
            web.UseTestServer().ConfigureServices(services =>
                services.AddHttpClient("Issuer").ConfigurePrimaryHttpMessageHandler(() => new SessionEndpoint())));
        await _environment.StartHostAsync(api);
        _client.Dispose();
        _client = api.GetTestClient();
        Login("alice");
        var path = await PublishAsync("report.pdf", "%PDF-1.7"u8.ToArray());
        var error = await ReadAsync(await _client.GetAsync(path + "/preview"), HttpStatusCode.GatewayTimeout);
        Assert.Equal("Nexus.File:PreviewTimeout", error.GetProperty("error").GetProperty("code").GetString());
        Assert.StartsWith("http://127.0.0.1:51717/internal/file-preview/", callback);
        Assert.DoesNotContain("ticket", error.ToString());
        Assert.DoesNotContain(_root.FullName, error.ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(new Uri(callback!).PathAndQuery)).StatusCode);
        var unknown = await PublishAsync("report.bin", "safe"u8.ToArray());
        await ReadAsync(await _client.GetAsync(unknown + "/preview"), HttpStatusCode.UnsupportedMediaType);
        await ReadAsync(await _client.GetAsync("/api/file/files"));
        Assert.Equal("safe", await _client.GetStringAsync(unknown + "/download"));
    }

    [Fact]
    public async Task Thumbnail_retry_produces_both_sizes_once_per_shared_blob()
    {
        Login("alice");
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAgAAAAEACAIAAABK8lkwAAABlElEQVR4nO3BgQAAAADDoPlTX+AIVQEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAPAMAVoAAXcpTtoAAAAASUVORK5CYII=");
        var path = await PublishAsync("first.png", png);
        var endpoint = "/api/file/tasks?type=Thumbnail";
        async Task<JsonElement> TaskAsync()
        {
            var page = await ReadAsync(await _client.GetAsync(endpoint));
            return Assert.Single(page.GetProperty("items").EnumerateArray());
        }

        var initial = await TaskAsync();
        Assert.Equal("Pending", initial.GetProperty("status").GetString());
        var other = await PublishAsync("copy.PNG", png);
        await PublishAsync("not-an-image.pdf", png);
        var id = initial.GetProperty("id").GetGuid();
        Assert.Equal(id, (await TaskAsync()).GetProperty("id").GetGuid());

        var settings = _environment.Settings;
        settings["File:Worker:Groups:Thumbnail"] = "1";
        settings["File:Worker:PollMilliseconds"] = "100";
        using var worker = await FileWorker.CreateAsync([], settings);
        // 仅在处理时暂时撤下隔离根目录，验证文件存储恢复后允许重试。
        var offline = _root.FullName + "-offline";
        Directory.Move(_root.FullName, offline);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            await worker.StartAsync();
            try
            {
                while ((await TaskAsync()).GetProperty("status").GetString() != "Failed")
                    await Task.Delay(100, limit.Token);
            }
            finally
            {
                Directory.Move(offline, _root.FullName);
            }
            Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync($"/api/file/tasks/{id}/retry", null)).StatusCode);
            while ((await TaskAsync()).GetProperty("status").GetString() != "Completed")
                await Task.Delay(100, limit.Token);
        }
        finally
        {
            await worker.StopAsync();
        }
        var copy = await PublishAsync("third.png", png);
        Assert.Equal(id, (await TaskAsync()).GetProperty("id").GetGuid());
        foreach (var (size, width) in new[] { ("small", 48), ("medium", 192) })
        {
            var url = "/thumbnail?size=" + size;
            var data = await _client.GetByteArrayAsync(path + url);
            Assert.Equal(width, BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16)));
            Assert.Equal(width / 2, BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(20)));
            Assert.Equal(data, await _client.GetByteArrayAsync(other + url));
            Assert.Equal(data, await _client.GetByteArrayAsync(copy + url));
        }
        Assert.Equal(png, await _client.GetByteArrayAsync(path + "/download"));
        _client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync(path + "/thumbnail?size=small")).StatusCode);
    }
}
