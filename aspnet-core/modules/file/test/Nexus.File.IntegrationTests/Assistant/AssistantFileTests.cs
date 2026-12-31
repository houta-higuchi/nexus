using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Nexus.File.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.HttpApi;
using Nexus.File.IntegrationTests.Fixtures;
using Volo.Abp.Uow;
using Xunit;

namespace Nexus.File.IntegrationTests.Assistant;

public sealed class AssistantFileTests : FileApiTestBase
{
    private const string Attachments = "https://localhost/internal/file/private-attachments";
    private const string Statistics = "https://localhost/internal/file/statistics-manifests";

    public AssistantFileTests()
    {
    }

    [Fact]
    public async Task Internal_ingress_rejects_direct_upload_without_a_delegationAsync()
    {
        using var response = await _client.PostAsJsonAsync(Attachments, new { });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Subject", error.GetProperty("code").GetString());
        Assert.Equal(2, error.EnumerateObject().Count());
        using var scope = _services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<Nexus.File.Assistant.IAssistantFileAppService>();
        await Assert.ThrowsAsync<Volo.Abp.Authorization.AbpAuthorizationException>(() =>
            service.AttachmentCreateAsync(default));
        await Assert.ThrowsAsync<Volo.Abp.Authorization.AbpAuthorizationException>(() =>
            service.StatisticsFreezeAsync(new Nexus.File.Assistant.StatisticsFreezeInput(
                Guid.NewGuid(), "s", "r", [Guid.NewGuid(), Guid.NewGuid()], "synthetic-temperature-v1"), default));
    }

    private readonly Guid role = Guid.NewGuid();
    private readonly Guid machine = Guid.NewGuid();
    private readonly Guid machineRole = Guid.NewGuid();
    private readonly Guid worker = Guid.NewGuid();
    private readonly Guid workerRole = Guid.NewGuid();
    private readonly Guid owner = Guid.NewGuid();
    private readonly Guid tenant = Guid.NewGuid();
    private readonly TestClock clock = new TestClock();
    private bool issuerUnavailable;

    protected override Task ConfigureStorageAsync()
    {
        var settings = _environment.Settings;
        settings["File:Authorization:Authority"] = "https://iam.example.test/";
        foreach (var group in new[] { "Attachment", "Statistics" })
        {
            var prefix = $"File:Authorization:{group}:";
            settings[prefix + "TenantId"] = tenant.ToString();
            settings[prefix + "Revision"] = "r3";
            settings[prefix + "Target"] = new string('a', 40);
            settings[prefix + "OnlineClientId"] = "assistant";
            settings[prefix + "OnlineRoleId"] = machineRole.ToString();
        }
        const string grants = "File:Authorization:Attachment:Grants:";
        for (var i = 0; i < 2; i++)
        {
            settings[$"{grants}{i}:RoleId"] = (i == 0 ? role : machineRole).ToString();
            settings[$"{grants}{i}:Scope"] = "global";
            settings[$"{grants}{i}:Purposes:0"] = "upload";
            settings[$"{grants}{i}:Purposes:1"] = "qa";
            settings[$"{grants}{i}:Purposes:2"] = "preview";
            settings[$"{grants}{i}:Purposes:3"] = "download";
        }
        settings["File:Authorization:Attachment:WorkerClientId"] = "worker";
        settings["File:Authorization:Attachment:WorkerRoleId"] = workerRole.ToString();
        settings["File:Authorization:Attachment:WorkerTarget"] = new string('w', 40);
        settings[grants + "2:RoleId"] = workerRole.ToString();
        settings[grants + "2:Scope"] = "global";
        settings[grants + "2:Purposes:0"] = "qa";
        return System.IO.File.WriteAllTextAsync(Path.Combine(_root.FullName, ".nexus-file-cutover"), "");
    }

    protected override void ConfigureApi(IServiceCollection services)
    {
        services.AddHttpClient("FileAuthorization").ConfigurePrimaryHttpMessageHandler(() => new Decisions(this));
        services.AddSingleton<TimeProvider>(clock);
        services.PostConfigure<AbpDbContextOptions>(options =>
            options.PreConfigure<FileDbContext>(db => db.DbContextOptions.AddInterceptors(pause)));
        services.AddHttpClient("ExpiryIssuer").ConfigurePrimaryHttpMessageHandler(() => new Decisions(this));
    }

    private readonly PauseBeforeSnapshot pause = new PauseBeforeSnapshot();

    private sealed class PauseBeforeSnapshot : DbCommandInterceptor
    {
        public bool Armed;
        public readonly TaskCompletionSource Started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (Armed && command.Transaction?.IsolationLevel == System.Data.IsolationLevel.RepeatableRead &&
                Started.TrySetResult())
                await Resume.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
            return result;
        }
    }

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Decisions : HttpMessageHandler
    {
        private readonly AssistantFileTests suite;
        public Decisions(AssistantFileTests suite)
        {
            this.suite = suite;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (suite.issuerUnavailable && request.RequestUri!.AbsolutePath == "/connect/token")
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            if (request.RequestUri!.AbsolutePath == "/connect/token")
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { access_token = "expiry", token_type = "Bearer" })
                };
            var body = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
            if (request.RequestUri.AbsolutePath == "/authorization/v1/decisions")
            {
                Assert.Equal("expiry", request.Headers.GetValues("X-Nexus-Subject-Proof").Single());
                var api = body.GetProperty("api").GetString();
                Assert.Contains(api, new[] { "FileAttachment.Expire", "FileStatistics.Expire" });
                var response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { schemaVersion = "1.0", stage = "task", api, operation = api,
                        revision = "r3", plans = Array.Empty<string>(), decisionId = "cleanup", snapshot = "r3" })
                };
                response.Headers.Add("X-Nexus-Task-Actor", Guid.NewGuid().ToString());
                response.Headers.Add("X-Nexus-Task-Id", request.Headers.GetValues("X-Nexus-Task-Id").Single());
                return response;
            }
            var entry = body.GetProperty("entry");
            var operation = entry.GetProperty("operation").GetString()!;
            var group = operation.StartsWith("FileAttachment.") ? "Attachment" : "Statistics";
            var path = group == "Attachment" ? "private-attachments" : "statistics";
            Assert.Equal("https://iam.example.test/authorization/v1/" + path + "-decisions", request.RequestUri!.AbsoluteUri);
            var proof = request.Headers.GetValues("X-Nexus-Upstream-Proof").Single();
            var task = proof == "worker";
            Assert.Equal(new string(task ? 'w' : 'a', 40), request.Headers.Authorization!.Parameter);
            Assert.Equal(suite.Token(task), request.Headers.GetValues("X-Nexus-Subject-Proof").Single());
            Assert.Equal(task, body.GetProperty("call").TryGetProperty("taskId", out _));
            if (proof == "revoked")
                return new HttpResponseMessage(HttpStatusCode.Forbidden)
                {
                    Content = JsonContent.Create(new { code = "Operation", correlationId = "test" })
                };
            if (proof == "fault") throw new HttpRequestException();
            using var stream = typeof(NexusFileHttpApiModule).Assembly.GetManifestResourceStream("File." + group)!;
            var use = JsonSerializer.Deserialize<JsonElement>(stream).GetProperty("apis").EnumerateArray()
                .Single(api => api.GetProperty("code").GetString() == operation).GetProperty("uses")[0];
            object Scope(string source, Guid roleId) => new
            {
                source, sourceId = source, roleId, organizationId = (Guid?)null, feature = operation,
                resource = use.GetProperty("resource"), action = use.GetProperty("action"), purpose = use.GetProperty("purpose"),
                boundary = "global", mandatory = new { type = "all" }, fields = use.GetProperty("fieldCeiling")
            };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    schemaVersion = "1.0", stage = "service", mode = task ? "onBehalfTask" : "delegated", entry, call = body.GetProperty("call"),
                    decisionId = Guid.NewGuid().ToString("N"), chainId = Guid.NewGuid().ToString("N"), snapshot = "r3",
                    subject = new { kind = "user", subjectId = proof is "alice" or "worker" ? suite.owner : Guid.NewGuid(),
                        assignments = new[] { Scope("global", suite.role) } },
                    service = new { kind = "service", subjectId = task ? suite.worker : suite.machine, clientId = task ? "worker" : "assistant",
                        assignments = new[] { Scope("machine", task ? suite.workerRole : suite.machineRole) } }
                })
            };
        }
    }

    private string Token(bool task) => "test." + WebEncoders.Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(
        new { sub = $"machine:{(task ? worker : machine):D}", machine_client = task ? "worker" : "assistant" })) + ".token";

    private async Task<HttpResponseMessage> SendAsync(string url, object? body = null, string proof = "alice",
        string? purpose = null, bool get = false)
    {
        using var request = new HttpRequestMessage(get ? HttpMethod.Get : HttpMethod.Post, url);
        request.Headers.Authorization = new("Bearer", Token(proof == "worker"));
        if (proof == "worker") request.Headers.Add("X-Nexus-Task-Id", Guid.NewGuid().ToString());
        request.Headers.Add("X-Nexus-Upstream-Proof", proof);
        request.Headers.Add("X-Nexus-Call-Id", Guid.NewGuid().ToString());
        if (purpose != null) request.Headers.Add("X-Nexus-Purpose", purpose);
        if (body != null) request.Content = JsonContent.Create(body);
        return await _client.SendAsync(request);
    }

    [Fact]
    public async Task Upload_returns_one_version_with_immutable_expiry_and_conflicts_on_changeAsync()
    {
        var requestId = Guid.NewGuid();
        var upload = new { requestId, fileName = "text.txt", content = "YWJj" };
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(Attachments, upload, "revoked")).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await SendAsync(Attachments, upload, "fault")).StatusCode);
        clock.Now = clock.Now.AddHours(1);
        var file = await ReadAsync(await SendAsync(Attachments, upload));
        Assert.Equal(1, file.GetProperty("version").GetInt32());
        Assert.Equal(clock.Now.AddHours(24).ToUnixTimeMilliseconds(), file.GetProperty("expiresAt").GetInt64());
        clock.Now = clock.Now.AddHours(1);
        Assert.True(JsonElement.DeepEquals(file, await ReadAsync(await SendAsync(Attachments, upload))));
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(Attachments, upload with { content = "YQ==" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(Attachments, new { requestId, upload.fileName, upload.content, owner })).StatusCode);
    }

    [Fact]
    public async Task Known_ids_do_not_bypass_owner_grant_or_inclusive_expiryAsync()
    {
        var upload = new { requestId = Guid.NewGuid(), fileName = "个人.txt", content = "YQ0KYg==" };
        var file = await ReadAsync(await SendAsync(Attachments, upload));
        var version = $"{Attachments}/{file.GetProperty("fileId")}/versions/{file.GetProperty("versionId")}";
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(version + "/check", purpose: "qa")).StatusCode);
        Assert.Equal("a\r\nb", await (await SendAsync(version + "/content", get: true)).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(version + "/content", proof: "worker", get: true)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(version + "/download", proof: "worker", get: true)).StatusCode);
        var lines = await ReadAsync(await SendAsync(version + "/lines", new { first = 2, last = 2 }));
        Assert.Equal("b", lines.GetProperty("lines")[0].GetString());
        using var download = await SendAsync(version + "/download", get: true);
        Assert.Equal("个人.txt", download.Content.Headers.ContentDisposition!.FileNameStar);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(version + "/download", proof: "bob", get: true)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(version + "/check", proof: "bob", purpose: "qa")).StatusCode);
        var settings = _services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
        settings["File:Authorization:Attachment:Grants:1:Purposes:3"] = "reuse";
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(version + "/download", get: true)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(version + "/check", purpose: "reuse")).StatusCode);
        clock.Now = clock.Now.AddHours(24).AddMilliseconds(-1);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(version + "/content", get: true)).StatusCode);
        clock.Now = clock.Now.AddMilliseconds(1);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(version + "/content", get: true)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(Attachments, upload)).StatusCode);
        await ExpireAsync("Attachment");
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(Attachments, upload)).StatusCode);
        Assert.True(await RetiredAsync(file));
    }

    [Fact]
    public async Task Snapshot_deduplicates_pins_current_csv_and_rechecks_previously_delivered_rowsAsync()
    {
        var settings = _services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
        const string scope = "File:Authorization:Statistics:";
        var directoryIds = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var versions = new SortedDictionary<Guid, Guid>();
        var links = new List<(Guid Id, Guid Directory)>();
        async Task<(Guid Id, Guid Version)> CsvAsync(int value)
        {
            using var content = new MultipartFormDataContent();
            var body = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes($"设备,温度(℃)\nE001,{value}"));
            body.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/csv");
            content.Add(body, "file", "report.csv");
            var result = await ReadAsync(await _client.PostAsync("/api/file/files", content));
            return (result.GetProperty("fileId").GetGuid(), result.GetProperty("versionId").GetGuid());
        }
        var sample = await CsvAsync(100);
        var index = 0;
        void Grant(Guid id, Guid version)
        {
            foreach (var holder in new[] { role, machineRole })
            {
                var prefix = $"{scope}Grants:{index++}:";
                settings[prefix + "RoleId"] = holder.ToString();
                settings[prefix + "Scope"] = "global";
                settings[prefix + "Purposes:0"] = "statistics";
                settings[prefix + "FileId"] = id.ToString();
                settings[prefix + "VersionId"] = version.ToString();
            }
        }
        for (var i = 0; i < 2; i++)
        {
            var (id, version) = await CsvAsync(70);
            versions.Add(id, version);
            links.Add((id, directoryIds[i]));
        }
        foreach (var (id, version) in versions) Grant(id, version);
        links.Add((links[0].Id, directoryIds[1]));
        using (var services = _services.CreateScope())
        {
            var provider = services.ServiceProvider;
            using var unit = provider.GetRequiredService<Volo.Abp.Uow.IUnitOfWorkManager>().Begin(isTransactional: true);
            foreach (var id in directoryIds)
                await provider.GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<Nexus.File.Directories.VirtualDirectory, Guid>>()
                    .InsertAsync(new Nexus.File.Directories.VirtualDirectory(id, null, id.ToString()));
            foreach (var link in links)
                await provider.GetRequiredService<Volo.Abp.Domain.Repositories.IRepository<Nexus.File.Directories.FileDirectory, Guid>>()
                    .InsertAsync(new Nexus.File.Directories.FileDirectory(Guid.NewGuid(), link.Id, link.Directory));
            await unit.CompleteAsync();
        }
        settings[scope + "DirectoryIds:0"] = directoryIds[0].ToString();
        settings[scope + "DirectoryIds:1"] = directoryIds[1].ToString();
        settings[scope + "ScopeId"] = "s";
        settings[scope + "SourceRevision"] = "r";
        settings[scope + "PageSize"] = "1";
        var freeze = new { requestId = Guid.NewGuid(), scopeId = "s", sourceRevision = "r", directoryIds,
            ruleId = "synthetic-temperature-v1" };
        var result = await ReadAsync(await SendAsync(Statistics, freeze));
        Assert.Equal(2, result.GetProperty("total").GetInt32());
        var path = Statistics + "/" + result.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(path + "/pages", new { offset = 1 })).StatusCode);
        var first = await ReadAsync(await SendAsync(path + "/pages", new { offset = 0 }));
        Assert.False(first.GetProperty("end").GetBoolean());
        var last = versions.Last();
        // Pause before the first SELECT. V2 commits before the snapshot and has no grant yet.
        pause.Armed = true;
        var freezing = SendAsync(Statistics, freeze with { requestId = Guid.NewGuid() });
        await pause.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var revision = await VersionPublication.AppendAsync(_services.CreateScope(), last.Key, 1, sample.Id);
        clock.Now = clock.Now.AddSeconds(30);
        pause.Resume.SetResult();
        var hidden = await ReadAsync(await freezing);
        Assert.Equal(clock.Now.ToUnixTimeMilliseconds(), hidden.GetProperty("cutoff").GetInt64());
        Assert.Equal(1, hidden.GetProperty("total").GetInt32());
        Grant(last.Key, revision);
        Assert.True(JsonElement.DeepEquals(result, await ReadAsync(await SendAsync(Statistics, freeze))));
        // Revoking a row on the previous page also blocks the next page without advancing it.
        settings[scope + "Grants:0:RoleId"] = Guid.NewGuid().ToString();
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(path + "/pages", new { offset = 1 })).StatusCode);
        settings[scope + "Grants:0:RoleId"] = role.ToString();
        var second = await ReadAsync(await SendAsync(path + "/pages", new { offset = 1 }));
        Assert.True(second.GetProperty("end").GetBoolean());
        Assert.Equal(3, first.GetProperty("items")[0].GetProperty("matches").GetInt32() +
            second.GetProperty("items")[0].GetProperty("matches").GetInt32());
        Assert.Equal(last.Value, second.GetProperty("items")[0].GetProperty("versionId").GetGuid());
        var input = path + "/files/" + last.Key + "/versions/";
        Assert.Equal("设备,温度(℃)\nE001,70", await (await SendAsync(input + last.Value, get: true)).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(input + revision, get: true)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(path + "/check")).StatusCode);
        var next = await ReadAsync(await SendAsync(Statistics, freeze with { requestId = Guid.NewGuid() }));
        var newPath = Statistics + "/" + next.GetProperty("id").GetGuid() + "/pages";
        await ReadAsync(await SendAsync(newPath, new { offset = 0 }));
        var changed = await ReadAsync(await SendAsync(newPath, new { offset = 1 }));
        Assert.Equal(revision, changed.GetProperty("items")[0].GetProperty("versionId").GetGuid());
        settings[scope + "Grants:0:RoleId"] = Guid.NewGuid().ToString();
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(path + "/check")).StatusCode);
        settings[scope + "Grants:0:RoleId"] = role.ToString();
        settings[scope + "Grants:1:RoleId"] = Guid.NewGuid().ToString();
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(path + "/check")).StatusCode);
        settings[scope + "Grants:1:RoleId"] = machineRole.ToString();
        clock.Now = clock.Now.AddMinutes(15);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(path + "/check")).StatusCode);
        await ExpireAsync("Statistics");
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(Statistics, freeze)).StatusCode);
    }

    private async Task ExpireAsync(string kind)
    {
        using var scope = _services.CreateScope();
        var settings = _services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
        var prefix = "File:Authorization:" + kind + ":";
        settings[prefix + "ExpireEnabled"] = "true";
        settings[prefix + "ExpireClientId"] = "cleanup";
        settings[prefix + "ExpireSecret"] = new string('s', 40);
        settings[prefix + "ExpireExecutor"] = new string('e', 40);
        var job = ActivatorUtilities.CreateInstance<Nexus.File.Worker.BackgroundServices.AssistantExpiryJob>(scope.ServiceProvider);
        issuerUnavailable = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => job.RunAsync(clock.Now, default));
        issuerUnavailable = false;
        await job.RunAsync(clock.Now, default);
        await job.RunAsync(clock.Now, default);
    }

    private async Task<bool> RetiredAsync(JsonElement file)
    {
        using var scope = _services.CreateScope();
        var provider = scope.ServiceProvider;
        using var unit = provider.GetRequiredService<Volo.Abp.Uow.IUnitOfWorkManager>().Begin(isTransactional: false);
        var retired = await provider.GetRequiredService<Nexus.File.Files.IRecycleRepository>().RetiredAsync(
            tenant.ToString(), file.GetProperty("fileId").GetGuid(), file.GetProperty("versionId").GetGuid(), default);
        await unit.CompleteAsync();
        return retired;
    }
}
