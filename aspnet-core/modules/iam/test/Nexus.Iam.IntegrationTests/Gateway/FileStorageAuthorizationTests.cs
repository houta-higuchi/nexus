using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Machines;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class FileStorageAuthorizationTests
{
    private const string Storages = "/api/file/storages";
    private const string Files = "/api/file/files";
    private const string Uploads = "/api/file/uploads";
    private const string Sample = "%PDF-1.7-private-sample";
    private const string Secret = "isolated-secret-canary";

    public FileStorageAuthorizationTests()
    {
    }

    [Fact]
    public async Task Gateway_and_direct_requests_require_current_File_admissionAsync()
    {
        await using var site = new FileAuthorizationFixture();
        using var spare = new TemporaryDisk();
        site.Settings["File:Locations:spare:DiskRoot"] = spare.Root.FullName;
        await site.StartAsync(true, "Workbench", "Upload", "Download");
        var logs = new Logs();
        site.ObserveLogs(logs);
        using var direct = await site.DirectAsync();
        using var anonymous = site.Anonymous();
        using var guest = site.AnonymousGateway();
        var reader = await site.CompareAsync();
        await ExerciseAsync(site.Gateway, reader.UserId);
        await ExerciseAsync(direct, reader.UserId);

        var created = await ExpectAsync(direct, "POST", Files, Sample);
        var fileId = created.GetProperty("fileId").GetGuid();
        var file = $"{Files}/{fileId}";
        var version = $"{file}/versions/{created.GetProperty("versionId")}";
        var pending = await ExpectAsync(direct, "POST", Uploads, Session("active"));
        var session = $"{Uploads}/{pending.GetProperty("uploadId")}";
        var storage = await ExpectAsync(direct, "POST", Storages, Disk());
        var instance = $"{Storages}/{storage.GetProperty("id")}";
        var bin = $"/api/file/recycle-bin/{fileId}";
        (string Method, string Path, object? Body)[] requests =
        [
            ("GET", Storages, null),
            ("POST", Storages, new { location = "remote", provider = "S3", accessKey = "test-key", secretKey = Secret }),
            ("PUT", instance, new { name = "changed" }), ("DELETE", instance, null),
            ("POST", instance + "/test", null), ("POST", instance + "/default", null),
            ("PUT", instance + "/status", new { status = "Disabled" }),
            ("POST", Files, Sample), ("POST", Uploads, Session("new")),
            ("GET", session, null), ("GET", Uploads + "/by-request/active", null),
            ("PUT", session + "/parts/1", SampleBytes()), ("PATCH", session + "/metadata", new { fileName = "changed" }),
            ("POST", session + "/complete", null), ("DELETE", session, null),
            ("GET", file + "/download", null), ("GET", version + "/download", null),
            ("GET", version + "/preview", null), ("GET", version + "/thumbnail?size=small", null),
            ("POST", version + "/restore", new { baseVersion = 1 }), ("DELETE", file, null),
            ("POST", bin + "/restore", null), ("DELETE", bin, null)
        ];
        var second = await ExpectAsync(site.Gateway, "POST", Files, "second-private-file");
        var foreign = $"{file}/versions/{second.GetProperty("versionId")}";
        using var create = await site.Admin.PostAsJsonAsync("/api/iam/users",
            new { userName = "uploader", name = "第二位上传者", password = site.Identity.Password });
        create.EnsureSuccessStatusCode();
        var users = await site.Admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=uploader");
        var uploader = users.GetProperty("items")[0].GetProperty("id").GetGuid();
        using var assign = await site.Admin.PutAsJsonAsync($"/api/iam/users/{uploader}/roles", new { roles = new[] { "Reader" } });
        assign.EnsureSuccessStatusCode();
        using var browser = await site.SignInAsync("uploader");
        using var api = await site.DirectAsync("uploader");
        using var machine = await MachineAsync(site);
        var before = await site.FileStateAsync();
        foreach (var other in new[] { browser, api })
        {
            await ExpectAsync(other, "GET", Storages);
            foreach (var (method, path, body) in requests.Where(r => r.Path.StartsWith(Uploads + "/", StringComparison.Ordinal)))
                await ExpectAsync(other, method, path, body, HttpStatusCode.NotFound);
            foreach (var action in new[] { "download", "preview", "thumbnail?size=small" })
                await ExpectAsync(other, "GET", foreign + "/" + action, null, HttpStatusCode.NotFound);
            await ExpectAsync(other, "POST", foreign + "/restore", new { baseVersion = 1 }, HttpStatusCode.NotFound);
        }
        foreach (var (method, path, body) in requests)
            await ExpectAsync(machine, method, path, body, HttpStatusCode.Unauthorized);
        await RejectedAsync(guest, anonymous, HttpStatusCode.Unauthorized);
        site.SessionUnavailable = true;
        await RejectedAsync(site.Gateway, direct, HttpStatusCode.ServiceUnavailable);
        site.SessionUnavailable = false;

        using var revoke = await site.Admin.PutAsJsonAsync($"/api/iam/roles/{Assert.Single(reader.Roles)}",
            new { permissions = new[] { "IAM.Access" } });
        revoke.EnsureSuccessStatusCode();
        var changes = await site.Admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        Assert.Contains(changes!, e => e.GetProperty("action").GetString() == "RolePermissionsChanged");
        await RejectedAsync(site.Gateway, direct, HttpStatusCode.Forbidden);
        Assert.Equal(before, await site.FileStateAsync());
        Assert.Empty(spare.Root.GetFiles("*", SearchOption.AllDirectories));
        var audit = await site.Admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        Assert.Contains(audit!, e => e.GetProperty("action").GetString() == "AccessDenied" &&
            e.GetProperty("application").GetString() == "File" && e.GetProperty("actorId").GetGuid() == reader.UserId);
        Clean(JsonSerializer.Serialize(audit));
        Assert.NotEmpty(logs.Messages);
        var log = string.Join("\n", logs.Messages);
        Clean(log);
        foreach (var client in new[] { machine, direct })
            Assert.False(log.Contains(client.DefaultRequestHeaders.Authorization!.Parameter!, StringComparison.Ordinal));

        async Task RejectedAsync(HttpClient gateway, HttpClient api, HttpStatusCode expected)
        {
            var arrivals = site.Arrivals;
            foreach (var (method, path, body) in requests)
            {
                await ExpectAsync(gateway, method, path, body, expected);
                Assert.Equal(arrivals, site.Arrivals);
                var response = await ExpectAsync(api, method, path, body, expected);
                if (expected == HttpStatusCode.ServiceUnavailable)
                    Assert.Equal("Nexus.File:SessionUnavailable", response.GetProperty("error").GetProperty("code").GetString());
            }
        }
    }

    private static async Task<HttpClient> MachineAsync(FileAuthorizationFixture site)
    {
        using var create = await site.Admin.PostAsJsonAsync("/api/iam/roles",
            new { name = "Runtime", permissions = new[] { "File.Access" } });
        create.EnsureSuccessStatusCode();
        var roles = await site.Admin.GetFromJsonAsync<JsonElement[]>("/api/iam/roles");
        var role = roles!.Single(r => r.GetProperty("name").GetString() == "Runtime").GetProperty("id").GetGuid();
        await MachineIdentityTests.PermitAsync(site.Admin, role, "File", "Download");
        using var created = await site.Admin.PostAsJsonAsync("/api/iam/machines", new
        {
            name = "隔离运行服务", clientId = "runtime", kind = "service", application = "IAM",
            enabled = true, roleIds = new[] { role }
        });
        var secret = await MachineIdentityTests.SecretAsync(created);
        using var auth = site.Auth();
        var token = await MachineIdentityTests.AccessTokenAsync(auth, "runtime", secret, "File");
        auth.DefaultRequestHeaders.Authorization = new("Bearer", token);
        var identity = await auth.GetFromJsonAsync<JsonElement>("/auth/session?machine=true&application=File");
        Assert.Equal("runtime", identity.GetProperty("clientId").GetString());
        var machine = site.Anonymous();
        machine.DefaultRequestHeaders.Authorization = auth.DefaultRequestHeaders.Authorization;
        return machine;
    }

    private static object Disk() => new { name = "备用", provider = "Disk", location = "spare" };

    private static byte[] SampleBytes() => Encoding.UTF8.GetBytes(Sample);

    private static object Session(string requestId) =>
        new { originalFileName = "sample.pdf", fileSize = SampleBytes().Length, metadata = new { requestId } };

    private static async Task ExerciseAsync(HttpClient client, Guid actor)
    {
        var instances = await ExpectAsync(client, "GET", Storages);
        var primary = Assert.Single(instances.GetProperty("items").EnumerateArray());
        var storage = await ExpectAsync(client, "POST", Storages, Disk());
        var instance = $"{Storages}/{storage.GetProperty("id")}";
        const HttpStatusCode empty = HttpStatusCode.NoContent;
        await ExpectAsync(client, "PUT", instance, new { name = "备用磁盘" }, empty);
        await ExpectAsync(client, "POST", instance + "/test", null, empty);
        await ExpectAsync(client, "POST", instance + "/default", null, empty);
        await ExpectAsync(client, "POST", $"{Storages}/{primary.GetProperty("id")}/default", null, empty);
        await ExpectAsync(client, "PUT", instance + "/status", new { status = "Disabled" }, empty);
        await ExpectAsync(client, "DELETE", instance, null, empty);

        var requestId = Guid.NewGuid().ToString("N");
        var pending = await ExpectAsync(client, "POST", Uploads, Session(requestId));
        var session = $"{Uploads}/{pending.GetProperty("uploadId")}";
        await ExpectAsync(client, "GET", session);
        await ExpectAsync(client, "GET", Uploads + "/by-request/" + requestId);
        await ExpectAsync(client, "PUT", session + "/parts/1", SampleBytes(), empty);
        await ExpectAsync(client, "PATCH", session + "/metadata", new { fileName = "report.pdf" });
        await ExpectAsync(client, "POST", session + "/complete");
        var cancel = await ExpectAsync(client, "POST", Uploads, Session(Guid.NewGuid().ToString("N")));
        await ExpectAsync(client, "DELETE", $"{Uploads}/{cancel.GetProperty("uploadId")}", null, empty);

        var created = await ExpectAsync(client, "POST", Files, Sample);
        var id = created.GetProperty("fileId");
        var file = $"{Files}/{id}";
        var version = $"{file}/versions/{created.GetProperty("versionId")}";
        Assert.Equal(Sample, await client.GetStringAsync(file + "/download"));
        Assert.Equal(Sample, await client.GetStringAsync(version + "/download"));
        var status = $"{Storages}/{primary.GetProperty("id")}/status";
        await ExpectAsync(client, "PUT", status, new { status = "Disabled" }, empty);
        var offline = await ExpectAsync(client, "GET", version + "/download", null, HttpStatusCode.ServiceUnavailable);
        Assert.Equal("Nexus.File:UploadUnavailable", offline.GetProperty("error").GetProperty("code").GetString());
        await ExpectAsync(client, "PUT", status, new { status = "Enabled" }, empty);
        var preview = await ExpectAsync(client, "GET", version + "/preview", null, HttpStatusCode.ServiceUnavailable);
        Assert.Equal("Nexus.File:PreviewDisabled", preview.GetProperty("error").GetProperty("code").GetString());
        await ExpectAsync(client, "GET", version + "/thumbnail?size=small", null, HttpStatusCode.UnsupportedMediaType);
        await ExpectAsync(client, "POST", version + "/restore", new { baseVersion = 1 });
        await ExpectAsync(client, "DELETE", file, null, empty);
        await ExpectAsync(client, "POST", $"/api/file/recycle-bin/{id}/restore", null, empty);
        await ExpectAsync(client, "DELETE", file, null, empty);
        await ExpectAsync(client, "DELETE", $"/api/file/recycle-bin/{id}", null, empty);
        var history = await ExpectAsync(client, "GET", file + "/history");
        var events = history.GetProperty("items").EnumerateArray().ToArray();
        Assert.Contains(events, e => e.GetProperty("operation").GetString() == "Purged");
        Assert.All(events, e => Assert.Equal(actor, e.GetProperty("actorId").GetGuid()));
    }

    private static async Task<JsonElement> ExpectAsync(HttpClient client, string method, string path,
        object? body = null, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (body is string sample)
        {
            var form = new MultipartFormDataContent();
            form.Add(new StringContent(sample), "file", "sample.pdf");
            request.Content = form;
        }
        else if (body is byte[] bytes)
        {
            request.Content = new ByteArrayContent(bytes);
            request.Content.Headers.ContentType = new("application/octet-stream");
        }
        else if (body != null) request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request);
        Assert.True(expected == response.StatusCode, $"{method} {path} expected {expected}, got {response.StatusCode}");
        Assert.Null(response.Headers.Location);
        Assert.Null(response.Content.Headers.ContentDisposition);
        var text = await response.Content.ReadAsStringAsync();
        Clean(text);
        return text.Length == 0 ? default : JsonSerializer.Deserialize<JsonElement>(text);
    }

    private static void Clean(string text)
    {
        foreach (var value in new[] { Sample, "second-private-file", Secret, "X-Amz-Signature", "q-signature=" })
            Assert.False(text.Contains(value, StringComparison.OrdinalIgnoreCase), "Sensitive data in response or log");
    }

    private sealed class Logs : ILoggerProvider, ILogger
    {
        internal readonly ConcurrentQueue<string> Messages = new ConcurrentQueue<string>();

        public Logs()
        {
        }

        public ILogger CreateLogger(string categoryName) => this;
        public bool IsEnabled(LogLevel level) => true;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public void Dispose() { }

        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error,
            Func<TState, Exception?, string> formatter) => Messages.Enqueue(formatter(state, error) + error);
    }

    private sealed class TemporaryDisk : IDisposable
    {
        internal readonly DirectoryInfo Root = Directory.CreateTempSubdirectory("file-spare-");

        public TemporaryDisk()
        {
        }

        public void Dispose() => Root.Delete(true);
    }
}
