using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nexus.File.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.File.IntegrationTests.Storages;

public sealed class StorageCredentialsTests : FileApiTestBase
{
    private const string Root = "/api/file/storages";

    public StorageCredentialsTests()
    {
    }

    protected override Task ConfigureStorageAsync()
    {
        var settings = _environment.Settings;
        settings["File:StorageKey"] = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        if (TransferStorage.UsesS3)
            TransferStorage.ConfigureLocation(settings.GetSection("File:Locations:remote"));
        else
        {
            settings["File:Locations:remote:Endpoint"] = "http://127.0.0.1:1";
            settings["File:Locations:remote:Bucket"] = "isolated";
        }
        settings["File:AsyncUploadCompletion"] = "true";
        settings["File:Worker:Groups:UploadMerge"] = "1";
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Stored_S3_credentials_are_write_only_and_worker_can_merge_with_rotated_key()
    {
        _services.GetRequiredService<ILoggerFactory>().AddProvider(_log);
        Login("alice");
        var access = Guid.NewGuid().ToString("N");
        var secret = Guid.NewGuid().ToString("N");
        var create = await ReadAsync(await _client.PostAsJsonAsync(Root,
            new { provider = "S3", location = "remote", name = "归档桶", accessKey = access, secretKey = secret }));
        var id = create.GetProperty("id").GetGuid();
        var path = $"{Root}/{id}";
        var error = await ReadAsync(await _client.PostAsync(path + "/test", null), HttpStatusCode.ServiceUnavailable);
        await using var db = new Npgsql.NpgsqlConnection(_environment.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        await using var row = new Npgsql.NpgsqlCommand("""SELECT row_to_json(s)::text FROM "StorageInstances" s WHERE "Id"=@id""", db);
        row.Parameters.AddWithValue("id", id);
        var stored = (string)(await row.ExecuteScalarAsync())!;
        var ciphertext = JsonSerializer.Deserialize<JsonElement>(stored).GetProperty("ProtectedCredentials").GetString();
        Assert.False(string.IsNullOrWhiteSpace(ciphertext));
        var listing = await _client.GetStringAsync(Root);
        var visible = create.GetRawText() + listing + error.GetRawText();
        Assert.DoesNotContain(ciphertext!, visible);
        foreach (var value in new[] { access, secret })
            Assert.DoesNotContain(value, visible + stored + _log);

        if (!TransferStorage.UsesS3) return;
        var accessKey = Environment.GetEnvironmentVariable("AWS_ACCESS_KEY_ID")!;
        var secretKey = Environment.GetEnvironmentVariable("AWS_SECRET_ACCESS_KEY")!;
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PutAsJsonAsync(path, new { accessKey, secretKey })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PutAsJsonAsync(path, new { name = "新名称" })).StatusCode);
        using var calls = new S3Requests();
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync(path + "/test", null)).StatusCode);
        calls.AssertProbeAborted();
        var rows = (await ReadAsync(await _client.GetAsync(Root))).GetProperty("items").EnumerateArray();
        Assert.Equal("Disk", rows.Single(item => item.GetProperty("isDefault").GetBoolean()).GetProperty("provider").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync(path + "/default", null)).StatusCode);
        var first = await UploadAsync("abc", new { });
        Assert.Equal(1, first.GetProperty("version").GetInt32());
        Assert.Equal(3, first.GetProperty("size").GetInt64());
        var url = $"/api/file/files/{first.GetProperty("fileId")}/versions/{first.GetProperty("versionId")}/download";
        _client.Dispose();
        await _services.GetRequiredService<IHost>().StopAsync();
        var restarted = await StartApiAsync();
        _client = restarted.GetTestClient();
        restarted.Services.GetRequiredService<ILoggerFactory>().AddProvider(_log);
        Login("alice");
        var bytes = await _client.GetByteArrayAsync(url);
        Assert.Equal(3, bytes.Length);
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));

        var remote = _environment.Settings.GetSection("File:Locations:remote");
        var bucket = remote["Bucket"];
        remote["Bucket"] = "other-target";
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await _client.GetAsync(url)).StatusCode);
        await UploadAsync("blocked", new { }, HttpStatusCode.ServiceUnavailable);
        remote["Bucket"] = bucket;
        Assert.Equal("abc", await _client.GetStringAsync(url));
        var upload = PathOf(await CreateAsync(new { }, fileSize: 3));
        using var part = new ByteArrayContent("xyz"u8.ToArray());
        part.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PutAsync(upload + "/parts/1", part)).StatusCode);
        await ReadAsync(await _client.PostAsync(upload + "/complete", null), HttpStatusCode.Accepted);
        using var worker = StartMergeWorker("File:StorageKey", "File:Locations:remote:Endpoint", "File:Locations:remote:Bucket",
            "File:Locations:remote:Region", "File:Locations:remote:AddressingStyle");
        var output = worker.StandardOutput.ReadToEndAsync();
        var errors = worker.StandardError.ReadToEndAsync();
        try
        {
            var wait = int.TryParse(Environment.GetEnvironmentVariable("NEXUS_FILE_TEST_WORKER_SECONDS"), out var seconds)
                ? Math.Clamp(seconds, 60, 900) : 60;
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(wait));
            JsonElement session;
            do
            {
                Assert.False(worker.HasExited);
                await Task.Delay(100, limit.Token);
                session = await _client.GetFromJsonAsync<JsonElement>(upload, limit.Token);
                if (session.TryGetProperty("completionError", out var code))
                    Assert.Fail($"Worker 合并失败，错误码 {code.GetString()}");
            } while (session.GetProperty("status").GetString() != "Completed");
            Assert.Equal("xyz", await _client.GetStringAsync($"/api/file/files/{session.GetProperty("fileId")}/versions/{session.GetProperty("versionId")}/download"));
        }
        finally
        {
            if (!worker.HasExited) worker.Kill();
            await worker.WaitForExitAsync();
        }
        var data = await _client.GetStringAsync(Root) + await row.ExecuteScalarAsync() + _log + await output + await errors;
        Assert.DoesNotContain(accessKey, data);
        Assert.DoesNotContain(secretKey, data);
    }

    private readonly Capture _log = new Capture();

    private sealed class Capture : ILoggerProvider, ILogger
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<string> _entries =
            new System.Collections.Concurrent.ConcurrentQueue<string>();

        public Capture()
        {
        }

        public ILogger CreateLogger(string categoryName) => this;
        public void Dispose() { }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> formatter) =>
            _entries.Enqueue(formatter(state, error) + error);
        public override string ToString() => string.Join("\n", _entries);
    }

}
