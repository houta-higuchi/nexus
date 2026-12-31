using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.Files;
using Volo.Abp.Authorization;
using Volo.Abp.Security.Claims;
using Nexus.File.Permissions;
using Nexus.Iam.Authorization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class FileMigrationTests
{
    private const string Workbench = "/bff/user/workbench";

    public FileMigrationTests()
    {
    }

    [Fact]
    public async Task Legacy_site_blocks_each_controlled_route_before_forwardingAsync()
    {
        await using var site = new FileAuthorizationFixture();
        await site.StartAsync(true, "Workbench");
        Assert.Equal(HttpStatusCode.OK, (await site.Gateway.GetAsync(Workbench)).StatusCode);
        var file = $"{Files}/{Guid.NewGuid()}";
        var version = $"{file}/versions/{Guid.NewGuid()}";
        (string method, string path)[] routes =
        [
            ("GET", "/api/file/qa/files"), ("POST", "/api/file/assistant-launches"),
            ("GET", file + "/qa/versions"), ("POST", file + "/delegate-grants"),
            ("DELETE", file + $"/delegate-grants/{Guid.NewGuid()}"),
            ("POST", file + "/grants"), ("DELETE", file + $"/grants/{Guid.NewGuid()}"),
            ("GET", version + "/grant-sources"), ("POST", version + "/remaining-access"),
            ("GET", version + "/grants"), ("POST", version + "/grants"),
            ("DELETE", version + $"/grants/{Guid.NewGuid()}"), ("POST", version + "/eligibility/qa"),
            ("GET", version + "/index/content"), ("GET", version + "/index/metadata"),
            ("GET", version.ToUpperInvariant() + "/GRANT-SOURCES/")
        ];
        foreach (var (method, path) in routes)
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), path);
            using var response = await site.Gateway.SendAsync(request);
            Assert.Equal(0, site.Arrivals);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    [Fact]
    public async Task Published_cutover_blocks_old_tickets_and_restarts_without_migration_settings()
    {
        await using var site = new FileAuthorizationFixture();
        await site.StartAsync(true, "Workbench");
        Assert.Equal(HttpStatusCode.OK, (await site.Gateway.GetAsync(Workbench)).StatusCode);
        var actor = (await site.CompareAsync()).UserId;
        using var old = await site.DirectAsync();
        await site.PublishCutoverAsync("2.0.0", "r1");
        await site.GrantAsync("View");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await site.Gateway.GetAsync(Workbench)).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await UploadAsync(old)).StatusCode);
        await site.DeployAsync(null);
        using var direct = await site.DirectAsync();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await UploadAsync(direct)).StatusCode);
        await CheckDirectAccessAsync(site, actor);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await site.Gateway.GetAsync(Workbench)).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await UploadAsync(site.Gateway)).StatusCode);
        Assert.Equal(0, site.Arrivals);
    }

    [Fact]
    public async Task Reviewed_workbench_never_restores_legacy_permission_after_a_revocation_or_rollback()
    {
        await using var site = new FileAuthorizationFixture();
        await site.StartAsync(true, "View");
        var report = await site.CompareAsync();
        var user = report.UserId;
        Assert.False(report.CanSwitch(user, "File", "Batch", 1, "File.Workbench", "File.Workbench"));
        Assert.Equal(HttpStatusCode.OK, (await site.Gateway.GetAsync(Workbench)).StatusCode);

        await site.GrantAsync("Workbench");
        report = await site.CompareAsync();
        Assert.True(report.CanSwitch(user, "File", "Batch", 1, "File.Workbench", "File.Workbench"));
        var audit = await AuditAsync(site.Admin);
        var before = await ReaderAsync(site.Admin);
        await site.PublishCutoverAsync("1.0.0", "r1");
        await site.DeployAsync("r2");
        Assert.Equal(HttpStatusCode.OK, (await site.Gateway.GetAsync(Workbench)).StatusCode);
        await site.GrantAsync("View");
        Assert.Equal(HttpStatusCode.Forbidden, (await site.Gateway.GetAsync(Workbench)).StatusCode);
        var profile = await site.Gateway.GetFromJsonAsync<JsonElement>("/bff/user");
        Assert.DoesNotContain("File.Workbench", profile.GetProperty("permissions").ToString());

        await site.DeployAsync("r9");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await site.Gateway.GetAsync(Workbench)).StatusCode);
        await site.DeployAsync("r2");
        Assert.Equal(HttpStatusCode.Forbidden, (await site.Gateway.GetAsync(Workbench)).StatusCode);
        Assert.Equal(before, await ReaderAsync(site.Admin));
        var after = await AuditAsync(site.Admin);
        Assert.True(audit.Count > 0 && after.Count > audit.Count && audit.IsSubsetOf(after));
    }

    private static async Task<Guid> ReaderAsync(HttpClient admin) =>
        (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=reader")).GetProperty("items")[0]
            .GetProperty("id").GetGuid();

    private static async Task<HashSet<Guid>> AuditAsync(HttpClient admin) =>
        (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit"))!
            .Where(e => e.GetProperty("action").GetString() == "RoleFeaturesChanged")
            .Select(e => e.GetProperty("id").GetGuid()).ToHashSet();

    private const string Files = "/api/file/files";
    private const string Uploads = "/api/file/uploads";

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, string metadata = "{}")
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("content"), "file", "sample.txt");
        form.Add(new StringContent(metadata), "metadata");
        return await client.PostAsync(Files, form);
    }

    [Fact]
    public async Task Transfer_requires_a_current_operation_on_each_request_and_never_grants_an_unknown_target()
    {
        await using var site = new FileAuthorizationFixture();
        await site.StartAsync(true, "Upload", "Workbench", "Delete");
        await site.PublishCutoverAsync("1.0.0", "r1");
        await site.DeployAsync("r2");
        using var previous = await site.DirectAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadAsync(previous)).StatusCode);
        await site.PublishCutoverAsync("2.0.0", "r2");
        await site.DeployAsync("r3");
        var gateway = site.Gateway;
        using var direct = await site.DirectAsync();
        using var allowed = await UploadAsync(gateway);
        Assert.True(allowed.IsSuccessStatusCode, await allowed.Content.ReadAsStringAsync());
        var id = (await allowed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("fileId").GetGuid();
        var target = JsonSerializer.Serialize(new { fileId = id, baseVersion = 1 });
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadAsync(direct, target)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await direct.DeleteAsync($"{Files}/{id}")).StatusCode);
        using var created = await gateway.PostAsJsonAsync(Uploads, new { originalFileName = "file", fileSize = 1 });
        var upload = (await created.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>()).GetProperty("uploadId");
        var path = $"{Uploads}/{upload}";
        using var part = new ByteArrayContent([1]);
        part.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        (await gateway.PutAsync(path + "/parts/1", part)).EnsureSuccessStatusCode();
        await site.GrantAsync("Workbench");
        var arrivals = site.Arrivals;
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadAsync(gateway)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.PostAsync(path + "/complete", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.PostAsJsonAsync("/api/file/tasks/batch",
            new { operation = "Delete", fileIds = new[] { id } })).StatusCode);
        Assert.Equal(arrivals, site.Arrivals);
        Assert.Equal(HttpStatusCode.Forbidden, (await direct.PostAsync(path + "/complete", null)).StatusCode);
        await site.GrantAsync("Upload", "Delete", "Workbench", "TaskStatus");
        (await gateway.PostAsync(path + "/complete", null)).EnsureSuccessStatusCode();
        using var submission = await gateway.PostAsJsonAsync("/api/file/tasks/batch",
            new { operation = "Delete", fileIds = new[] { id } });
        Assert.Equal(HttpStatusCode.Accepted, submission.StatusCode);
        var task = (await submission.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("taskId").GetGuid();
        var taskPath = $"/api/file/tasks/{task}";
        var pending = await gateway.GetFromJsonAsync<JsonElement>(taskPath);
        Assert.Equal("Delete", pending.GetProperty("operation").GetString());
        await site.GrantAsync("Upload", "Delete", "Workbench");
        Assert.Equal(HttpStatusCode.Forbidden, (await direct.GetAsync(taskPath)).StatusCode);
        using var anonymous = site.Anonymous();
        Assert.Equal(HttpStatusCode.Unauthorized, (await UploadAsync(anonymous)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Files)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.DeleteAsync($"{Files}/{id}")).StatusCode);
    }

    [Fact]
    public async Task List_and_both_download_routes_use_only_reviewed_file_ids_and_close_on_rollback()
    {
        await using var site = new FileAuthorizationFixture();
        await site.StartAsync(true, "View", "Download", "Workbench");
        using var first = await UploadAsync(site.Gateway);
        using var second = await UploadAsync(site.Gateway);
        var result = await first.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();
        var id = result.GetProperty("fileId").GetGuid();
        var version = result.GetProperty("versionId").GetGuid();
        var secondResult = await second.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();
        var other = secondResult.GetProperty("fileId").GetGuid();
        var report = await site.CompareAsync();
        var actor = report.UserId;
        const string list = "File.File.List";
        Assert.False(report.CanSwitch(actor, "File", "Batch", 1, list, list));
        var grants = new ReadGrants(actor, id);
        await site.PublishCutoverAsync("2.0.0", "r1");
        await site.DeployAsync("r2");
        Assert.Equal(HttpStatusCode.Forbidden, (await site.Gateway.GetAsync(Files)).StatusCode);

        var review = new GrantReview(actor, "File", "Batch", 1, list, "READ-43");
        Assert.True(report.CanSwitch(actor, "File", "Batch", 1, list, list, review));
        await site.DeployAsync("r2", grants: grants, anonymous: true);
        await CheckDirectAccessAsync(site, actor);
        using var anonymous = site.Anonymous();
        (await UploadAsync(anonymous)).EnsureSuccessStatusCode();
        (await anonymous.PostAsJsonAsync(Uploads, new { originalFileName = "test", fileSize = 1 })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Files)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.DeleteAsync($"{Files}/{id}")).StatusCode);
        var page = await site.Gateway.GetFromJsonAsync<JsonElement>(Files);
        Assert.Equal(1, page.GetProperty("total").GetInt64());
        Assert.Equal(id, Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("fileId").GetGuid());
        Assert.Equal("content", await site.Gateway.GetStringAsync($"{Files}/{id}/download"));
        Assert.Equal("content", await site.Gateway.GetStringAsync($"{Files}/{id}/versions/{version}/download"));
        var otherVersion = secondResult.GetProperty("versionId").GetGuid();
        using var direct = await site.DirectAsync();
        var before = await site.FileStateAsync();
        foreach (var client in new[] { site.Gateway, direct })
        {
            foreach (var path in new[] { $"{Files}/{other}/download", $"{Files}/{other}/versions/{otherVersion}/download" })
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, path);
                request.Headers.Range = new(0, 2);
                using var denied = await client.SendAsync(request);
                Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
                Assert.Null(denied.Headers.ETag);
                Assert.Null(denied.Content.Headers.ContentRange);
                Assert.Null(denied.Content.Headers.ContentDisposition);
                Assert.Empty(await denied.Content.ReadAsByteArrayAsync());
            }
            using var mismatch = await client.GetAsync($"{Files}/{id}/versions/{otherVersion}/download");
            Assert.Equal(HttpStatusCode.NotFound, mismatch.StatusCode);
            Assert.Null(mismatch.Headers.ETag);
            Assert.Null(mismatch.Content.Headers.ContentDisposition);
        }
        Assert.Equal(before, await site.FileStateAsync());
        direct.DefaultRequestHeaders.Add("X-Nexus-Operation", "File.File.List");
        Assert.Equal(HttpStatusCode.Forbidden, (await direct.GetAsync($"{Files}/{id}/download")).StatusCode);
        direct.DefaultRequestHeaders.Remove("X-Nexus-Operation");
        await site.GrantAsync("Workbench", "View");
        Assert.Equal(HttpStatusCode.Forbidden, (await direct.GetAsync($"{Files}/{id}/download")).StatusCode);
        var arrivals = site.Arrivals;
        Assert.Equal(HttpStatusCode.Forbidden, (await site.Gateway.GetAsync($"{Files}/{id}/download")).StatusCode);
        Assert.Equal(arrivals, site.Arrivals);
        Assert.False((await site.CompareAsync()).CanSwitch(actor, "File", "Batch", 1,
            "File.Version.Download", "File.Version.Download"));
        await site.PublishCutoverAsync("1.0.1", "r2");
        await site.DeployAsync("r3");
        Assert.Equal(HttpStatusCode.Forbidden, (await site.Gateway.GetAsync($"{Files}/{id}/download")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await site.Gateway.GetAsync(Workbench)).StatusCode);
        (await site.Admin.PutAsJsonAsync($"/api/iam/roles/{Assert.Single(report.Roles)}",
            new { permissions = new[] { "IAM.Access" } })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await site.Gateway.GetAsync("/bff/user")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await site.Gateway.GetAsync(Workbench)).StatusCode);
    }

    [NodeFileAccessFact]
    public async Task Node_machine_cannot_download_a_version_and_missing_resource_grants_close_both_routesAsync()
    {
        await using var site = new FileAuthorizationFixture();
        await site.StartAsync(true, "View", "Download", "Workbench");
        using var upload = await UploadAsync(site.Gateway);
        var result = await upload.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();
        var file = result.GetProperty("fileId").GetGuid();
        var version = result.GetProperty("versionId").GetGuid();
        var path = $"{Files}/{file}/versions/{version}/download";
        Assert.Equal("content", await site.Gateway.GetStringAsync(path));
        await site.PublishCutoverAsync("2.0.0", "r1");
        await site.DeployAsync("r2");
        using var direct = await site.DirectAsync();
        using var machine = site.Anonymous();
        using var auth = site.Auth();
        (await site.Admin.PostAsJsonAsync("/api/iam/roles", new { name = "Indexer", permissions = new[] { "File.Access" } }))
            .EnsureSuccessStatusCode();
        var role = (await site.Admin.GetFromJsonAsync<JsonElement[]>("/api/iam/roles"))!
            .Single(r => r.GetProperty("name").GetString() == "Indexer").GetProperty("id").GetGuid();
        await Machines.MachineIdentityTests.PermitAsync(site.Admin, role, "File", "Download");
        var secret = await Machines.MachineIdentityTests.SecretAsync(await site.Admin.PostAsJsonAsync("/api/iam/machines",
            new { name = "索引测试", clientId = "index-test", kind = "service", application = "IAM",
                enabled = true, roleIds = new[] { role } }));
        var token = await NodeFileAccess.CallAsync(auth, "machineToken",
            new { clientId = "index-test", secret, targetApplication = "File" }, new { });
        machine.DefaultRequestHeaders.Authorization = new("Bearer", token.GetString());
        auth.DefaultRequestHeaders.Authorization = machine.DefaultRequestHeaders.Authorization;
        var identity = await auth.GetFromJsonAsync<JsonElement>("/auth/session?machine=true&application=File");
        Assert.Equal("index-test", identity.GetProperty("clientId").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await auth.GetAsync("/auth/session?machine=true&application=IAM")).StatusCode);
        await ClosedAsync(machine, HttpStatusCode.Unauthorized);
        await ClosedAsync(site.Gateway, HttpStatusCode.Forbidden);
        await ClosedAsync(direct, HttpStatusCode.Forbidden);
        site.RemoveServiceExecutor();
        await ClosedAsync(site.Gateway, HttpStatusCode.ServiceUnavailable);
        await ClosedAsync(direct, HttpStatusCode.ServiceUnavailable);

        async Task ClosedAsync(HttpClient client, HttpStatusCode status)
        {
            using var response = await client.GetAsync(path);
            Assert.Equal(status, response.StatusCode);
            Assert.Null(response.Headers.Location);
            Assert.Null(response.Content.Headers.ContentDisposition);
            var body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain("sample.txt", body);
            Assert.DoesNotContain("content", body);
            Assert.DoesNotContain(path, body);
        }
    }

    private static async Task CheckDirectAccessAsync(FileAuthorizationFixture site, Guid actor)
    {
        using (var scope = site.FileScope())
        {
            var principal = new ClaimsPrincipal(new ClaimsIdentity([
                new Claim(AbpClaimTypes.UserId, actor.ToString()), FileAccessGrant.Verified(actor)], "Bearer"));
            using var change = scope.ServiceProvider.GetRequiredService<ICurrentPrincipalAccessor>().Change(principal);
            var service = scope.ServiceProvider.GetRequiredService<IFileAppService>();
            await Assert.ThrowsAsync<AbpAuthorizationException>(() =>
                service.GetListAsync(new FileListInput(), CancellationToken.None));
        }
    }

    private sealed class ReadGrants : IFileReadGrants
    {
        private readonly Guid _actor;
        private readonly Guid _file;

        public ReadGrants(Guid actor, Guid file)
        {
            _actor = actor;
            _file = file;
        }

        public Task<IReadOnlyCollection<Guid>?> ResolveAsync(Guid actor, string operation, CancellationToken ct) =>
            Task.FromResult<IReadOnlyCollection<Guid>?>(actor == _actor && operation is "File.File.List" or
                "File.Version.Download" or "File.Version.DownloadVersion" ? [_file] : null);
    }
}
