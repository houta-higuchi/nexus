using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.Errors;
using Nexus.File.IntegrationTests.Fixtures;
using Nexus.File.Storage;
using Nexus.File.Storage.S3;
using Nexus.File.Uploads;
using Volo.Abp;
using Xunit;

namespace Nexus.File.IntegrationTests.Cos;

internal sealed partial class CosSmoke : FileApiTestBase
{
    private readonly CosTarget _target;
    private readonly TextWriter _report;

    public CosSmoke(CosTarget target, TextWriter report)
    {
        _target = target;
        _report = report;
    }

    protected override Task ConfigureStorageAsync()
    {
        var settings = _environment.Settings;
        settings["File:AllowAnonymousUpload"] = "false";
        settings["File:StorageKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        _target.Configure(settings);
        return Task.CompletedTask;
    }

    public async Task TestAsync(string access, string secret, CosInventory inventory, CosNetwork network,
        bool acceptance)
    {
        Login("alice");
        _client.BaseAddress = new Uri("https://localhost");
        _report.WriteLine("probe");
        const string root = "/api/file/storages";
        var created = await ReadAsync(await _client.PostAsJsonAsync(root,
            new { provider = "S3", location = "cos", name = "COS smoke", accessKey = access, secretKey = secret }));
        Assert.DoesNotContain(access, created.GetRawText());
        Assert.DoesNotContain(secret, created.GetRawText());
        var id = created.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync($"{root}/{id}/test", null)).StatusCode);
        await inventory.CheckAsync();
        await SetDefaultStorageAsync(id);

        _report.WriteLine("ordinary");
        var original = await UploadAsync("ordinary", new { });
        await DownloadAsync(original, "ordinary"u8.ToArray());
        await inventory.CheckAsync(1);
        _report.WriteLine("API " + network.Evidence());

        await using var scope = _services.CreateAsyncScope();
        var configuration = scope.ServiceProvider.GetRequiredService<IStorageConfiguration>();
        var storage = configuration.Create(id, "COS smoke", "S3", "cos");
        configuration.SetCredentials(storage, access, secret);
        IFileStorageProvider backend = scope.ServiceProvider.GetRequiredService<S3StorageProvider>();
        await MergeAsync(original.GetProperty("fileId").GetGuid(), storage, backend, network);
        await inventory.CheckAsync(3);

        var put = await ConflictAsync(backend, storage, network, 3);
        var complete = await ConflictAsync(backend, storage, network, 8 * 1024 * 1024 + 1);
        Assert.True(put && complete);
        if (acceptance) await AcceptanceAsync(id, inventory, network);
        _report.WriteLine("API " + network.Evidence());
    }

    private async Task DownloadAsync(JsonElement result, byte[] expected)
    {
        var path = DownloadPath(result);
        var actual = await _client.GetByteArrayAsync(path);
        Assert.Equal(expected, actual);
        var digest = SHA256.HashData(actual);
        Assert.Equal(SHA256.HashData(expected), digest);
        _report.WriteLine($"bytes={actual.Length} SHA256={Convert.ToHexStringLower(digest)}");
    }

    private async Task MergeAsync(Guid fileId, StorageInstance storage, IFileStorageProvider backend, CosNetwork network)
    {
        _report.WriteLine("merge");
        var bytes = new byte[8 * 1024 * 1024 + 1];
        bytes[0] = 1;
        bytes[^1] = 2;
        var session = await CreateAsync(new { fileId, baseVersion = 1 }, fileSize: bytes.Length);
        var path = PathOf(session);
        await PartAsync(path, 1, bytes[..^1]);
        await PartAsync(path, 2, bytes[^1..]);
        await ReadAsync(await _client.PostAsync(path + "/complete", null), HttpStatusCode.Accepted);
        await RunWorkerAsync(network, async worker =>
        {
            var result = await WaitAsync(worker, path);
            Assert.Equal(2, result.GetProperty("version").GetInt32());
            await DownloadAsync(result, bytes);

            _report.WriteLine("conflicting merge");
            var conflict = await CreateAsync(new { fileId, baseVersion = 2 }, fileSize: 3);
            var retry = PathOf(conflict);
            await PartAsync(retry, 1, "new"u8.ToArray());
            var key = UploadSession.Multipart(conflict.GetProperty("uploadId").GetGuid(), storage.Id,
                "updated.bin", 3, "{}", null).ObjectKey;
            await backend.WriteAsync(storage, key, new MemoryStream("old"u8.ToArray()), 3, default);
            await ReadAsync(await _client.PostAsync(retry + "/complete", null), HttpStatusCode.Accepted);
            var failed = await WaitAsync(worker, retry);
            Assert.Equal(UploadErrorCodes.InvalidUpload, failed.GetProperty("completionError").GetString());
            Assert.Equal("Uploaded", failed.GetProperty("status").GetString());
            var versions = await ReadAsync(await _client.GetAsync($"/api/file/files/{fileId}/versions"));
            Assert.Equal(2, versions.GetProperty("items").GetArrayLength());
            Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync(retry)).StatusCode);
            await AssertOriginalAsync(backend, storage, key);
        });
    }

    private async Task RunWorkerAsync(CosNetwork network, Func<Process, Task> verify, bool cleanup = false)
    {
        using var worker = CosRunner.StartWorker(_root.FullName, cleanup);
        try
        {
            await worker.StandardInput.WriteLineAsync(_environment.Settings["ConnectionStrings:File"]);
            await worker.StandardInput.WriteLineAsync(_environment.Settings["File:StorageKey"]);
            if (cleanup) await worker.StandardInput.WriteLineAsync(_root.FullName);
            await verify(worker);
            worker.StandardInput.Close();
            await worker.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Equal(0, worker.ExitCode);
            var evidence = await worker.StandardOutput.ReadLineAsync() ?? throw new InvalidOperationException();
            network.IncludeWorkerCreations(await worker.StandardOutput.ReadLineAsync() ?? throw new InvalidOperationException());
            _report.WriteLine("Worker " + evidence);
        }
        finally
        {
            if (!worker.HasExited) worker.Kill();
            await worker.WaitForExitAsync();
        }
    }

    private async Task PartAsync(string path, int number, byte[] bytes)
    {
        using var part = new ByteArrayContent(bytes);
        part.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PutAsync($"{path}/parts/{number}", part)).StatusCode);
    }

    private async Task<JsonElement> WaitAsync(Process worker, string path)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        while (!worker.HasExited)
        {
            await Task.Delay(250, timeout.Token);
            var result = await _client.GetFromJsonAsync<JsonElement>(path, timeout.Token);
            if (result.TryGetProperty("completionError", out _) ||
                result.GetProperty("status").GetString() == "Completed") return result;
        }
        throw new InvalidOperationException();
    }

    private static async Task AssertOriginalAsync(IFileStorageProvider backend, StorageInstance storage, string key)
    {
        await using var data = await backend.OpenReadAsync(storage, key, 0, 3, default);
        using var output = new MemoryStream();
        await data.CopyToAsync(output);
        Assert.Equal("old"u8.ToArray(), output.ToArray());
    }

    private async Task<bool> ConflictAsync(IFileStorageProvider backend, StorageInstance storage, CosNetwork network, int size)
    {
        // 用公开存储写入契约直达相同目标，避免 File 的发布前查重短路条件写。
        var key = new UploadSession(Guid.NewGuid(), storage.Id, "test", "text/plain", 3, "{}").ObjectKey;
        await backend.WriteAsync(storage, key, new MemoryStream("old"u8.ToArray()), 3, default);
        var rejected = false;
        try
        {
            await backend.WriteAsync(storage, key, new MemoryStream(new byte[size]), size, default);
        }
        catch (BusinessException error) when (error.Code == UploadErrorCodes.DefaultStorageUnavailable)
        {
            rejected = network.Conflict(key, multipart: size != 3);
        }
        _report.WriteLine($"{(size == 3 ? "PUT" : "Complete")} 412={rejected}");
        if (rejected) await AssertOriginalAsync(backend, storage, key);
        return rejected;
    }
}
