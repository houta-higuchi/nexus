using Microsoft.Extensions.DependencyInjection;
using Nexus.File.VersionGrants;
using Volo.Abp.Authorization;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Manifests;
using Nexus.Iam.IntegrationTests.Machines;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class VersionGrantTests
{
    private const string Decision = "/authorization/v1/file-version-decisions";
    private const string Qa = "File.Eligibility.Qa";

    public VersionGrantTests()
    {
    }

    internal static string Credential(IConfiguration config, string mode)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var prefix = $"Authorization:MachineExecutors:versions-{mode}:";
        config[prefix + "Application"] = "File";
        config[prefix + "Stage"] = "service";
        config[prefix + "VersionGrants"] = mode;
        config[prefix + "Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        if (mode == "machine") config[prefix + "ClientId"] = "version-index";
        return token;
    }

    internal static async Task PublishAsync(AdminFixture iam, string baseline)
    {
        var template = JsonNode.Parse(await System.IO.File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "TestData", "version-grants.json")))!;
        using var publisher = ManifestTests.Publisher(iam, "version-grants", "VersionGrants", "File");
        template["baseRevision"] = baseline;
        var entries = template["apis"]!.AsArray();
        Assert.Equal(7, entries.Count);
        foreach (var api in entries)
        {
            Assert.False(api!["enabled"]!.GetValue<bool>());
            api["enabled"] = true;
        }
        (await publisher.PutAsJsonAsync("/authorization/v1/applications/File/modules/VersionGrants/manifest",
            template)).EnsureSuccessStatusCode();
    }

    internal static async Task PermitAsync(HttpClient admin, Guid role, string[] features,
        string range = "all", bool machine = false, string application = "File", string? hide = null)
    {
        var path = $"/api/iam/roles/{role}/features/{application}";
        var current = await admin.GetFromJsonAsync<JsonElement>(path);
        var scopes = current.GetProperty("contributions").EnumerateObject()
            .Where(p => features.Contains(p.Value.GetString())).ToDictionary(p => p.Name, _ => range);
        var reads = current.GetProperty("readOptions").EnumerateObject()
            .Where(p => scopes.Keys.Any(k => p.Name.StartsWith(k + "/", StringComparison.Ordinal)))
            .ToDictionary(p => p.Name, p => hide != null && p.Name.EndsWith("/" + hide, StringComparison.Ordinal) ? "hidden" : "plain");
        string[] Selected(string name) => current.GetProperty(name).EnumerateArray()
            .Select(p => p.GetString()!).Where(p => scopes.Keys.Any(k => p.StartsWith(k + "/", StringComparison.Ordinal))).ToArray();
        (await admin.PutAsJsonAsync(path, new
        {
            revision = current.GetProperty("revision"), features, scopes, reads, writes = Selected("writeOptions"), queries = Selected("queryOptions"),
            machineSubjects = machine ? new[] { "service" } : Array.Empty<string>()
        })).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Decisions_require_bound_executor_and_current_exact_assignment()
    {
        await using var iam = new AdminFixture();
        await iam.StartAsync();
        using var admin = (await iam.LoginAsync("admin", iam.Settings["AdminPassword"], newPassword: "New!" + Guid.NewGuid())).Api;
        using var service = iam.Api();
        var request = new { schemaVersion = "1.0", stage = "service", application = "File", mode = "user",
            api = Qa, operation = Qa, revision = "r1", capabilities = new[] { "exactAssignment" } };
        Assert.Equal(HttpStatusCode.Unauthorized, (await service.PostAsJsonAsync(Decision, request)).StatusCode);
        await PublishAsync(iam, "0");
        await iam.GrantAsync("File.Access");
        var role = await MachineIdentityTests.ReaderAsync(admin);
        using var user = (await iam.LoginAsync(clientId: "file-web", clientSecret: iam.Settings["File:Secret"],
            callback: new Uri(new Uri(iam.Settings["File:Home"]!), "bff/callback").AbsoluteUri)).Api;
        service.DefaultRequestHeaders.Authorization = new("Bearer", Credential(iam.Settings, "user"));
        service.DefaultRequestHeaders.Add("X-Nexus-Subject-Proof", user.DefaultRequestHeaders.Authorization!.Parameter);
        Assert.Equal(HttpStatusCode.Forbidden, (await service.PostAsJsonAsync(Decision, request)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await service.PostAsJsonAsync("/authorization/v1/decisions", request)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await service.PostAsJsonAsync(Decision, request with { revision = "r2" })).StatusCode);
        await PermitAsync(admin, role, ["VersionQa", "VersionPreview"]);
        using var result = await service.PostAsJsonAsync(Decision, request);
        var body = await result.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();
        var row = Assert.Single(body.GetProperty("assignments").EnumerateArray());
        Assert.Equal(role, row.GetProperty("roleId").GetGuid());
        Assert.Equal("global", row.GetProperty("source").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("organizationId").ValueKind);
        Assert.Equal("VersionQa", row.GetProperty("feature").GetString());
        Assert.Equal("qa", row.GetProperty("purpose").GetString());
        Assert.Equal("all", row.GetProperty("mandatory").GetProperty("type").GetString());
        await PermitAsync(admin, role, ["VersionPreview"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await service.PostAsJsonAsync(Decision, request)).StatusCode);
    }
    internal static async Task<Guid> CreateRoleAsync(HttpClient admin, string name)
    {
        (await admin.PostAsJsonAsync("/api/iam/roles", new { name, permissions = new[] { "File.Access" } }))
            .EnsureSuccessStatusCode();
        return (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/roles"))!
            .Single(r => r.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
    }

    internal static async Task<(Guid File, Guid Version)> UploadAsync(HttpClient site, Guid? file = null, int number = 0)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("manual " + number), "file", "sample.txt");
        form.Add(new StringContent(file == null ? "{}" : JsonSerializer.Serialize(new { fileId = file, baseVersion = number })), "metadata");
        using var reply = await site.PostAsync("/api/file/files", form);
        var data = await reply.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();
        return (data.GetProperty("fileId").GetGuid(), data.GetProperty("versionId").GetGuid());
    }

    [Fact]
    public async Task Version_grants_bind_the_actual_factory_version_and_purpose_until_revoked()
    {
        await using var site = new FileAuthorizationFixture();
        await site.StartAsync(true, "Workbench", "Upload");
        var (file, _) = await UploadAsync(site.Gateway);
        var (_, v2) = await UploadAsync(site.Gateway, file, 1);
        var (_, version) = await UploadAsync(site.Gateway, file, 2);
        var (_, v4) = await UploadAsync(site.Gateway, file, 3);
        var (copy, copyVersion) = await UploadAsync(site.Gateway, number: 2);
        var original = $"/api/file/files/{file}/versions/{version}";
        var unreviewed = site.Arrivals;
        Assert.Equal(HttpStatusCode.Forbidden, (await site.Gateway.GetAsync(original + "/grants")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await site.Gateway.PostAsync(original + "/eligibility/qa", null)).StatusCode);
        Assert.Equal(unreviewed, site.Arrivals);
        var admin = site.Admin;
        var iam = site.Identity;
        await site.PublishCutoverAsync("2.0.0", "r1");
        await PublishAsync(iam, "r2");
        var manager = await CreateRoleAsync(admin, "GrantManager");
        var quality = await CreateRoleAsync(admin, "Quality");
        await CreateRoleAsync(admin, "SiteMember");
        var global = await MachineIdentityTests.ReaderAsync(admin);
        await PermitAsync(admin, manager, ["GrantList", "GrantCreate", "GrantRevoke"], "organization");
        await PermitAsync(admin, global, ["GrantList", "GrantCreate", "GrantRevoke", "Workbench"]);
        await PermitAsync(admin, quality, ["VersionQa", "VersionPreview", "VersionDownload"]);
        await Inspection.RunAsync<IdentityFixture>(iam.Settings, async services =>
        {
            await services.Permissions.SeedAsync("R", "系统管理员", ["IAM.Organizations"]);
            foreach (var name in new[] { "engineer", "otherplant", "world" })
            {
                var user = new IdentityUser(Guid.NewGuid(), name, name + "@example.org");
                Assert.True((await services.Users.CreateAsync(user, iam.Password)).Succeeded);
                Assert.True((await services.Users.AddToRoleAsync(user, name == "world" ? "Quality" : "SiteMember")).Succeeded);
            }
        });
        const string orgs = "/api/iam/organizations";
        foreach (var name in new[] { "一厂", "二厂" })
            (await admin.PostAsJsonAsync(orgs, new { name, kind = "工厂" })).EnsureSuccessStatusCode();
        var org = (await admin.GetFromJsonAsync<JsonElement>(orgs)).GetProperty("items");
        var first = org[0].GetProperty("id").GetGuid();
        var second = org[1].GetProperty("id").GetGuid();
        async Task AssignAsync(string name, Guid organizationId, Guid roleId)
        {
            var id = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=" + name))
                .GetProperty("items")[0].GetProperty("id").GetGuid();
            var member = $"{orgs}/members/{id}";
            (await admin.PutAsJsonAsync(member, new { version = 0, primaryId = organizationId,
                organizationIds = new[] { organizationId } })).EnsureSuccessStatusCode();
            (await admin.PostAsJsonAsync(member + "/roles", new { version = 1, organizationId, roleId,
                reason = "指定版本隔离演练" })).EnsureSuccessStatusCode();
        }
        await AssignAsync("reader", first, manager);
        await AssignAsync("engineer", first, quality);
        await AssignAsync("otherplant", second, quality);

        site.Settings["File:Authorization:VersionGrantUser"] = Credential(iam.Settings, "user");
        for (var n = 0; n < 2; n++)
        {
            var key = "File:Authorization:GrantAdministrators:" + n + ":";
            site.Settings[key + "RoleId"] = (n == 0 ? manager : global).ToString();
            site.Settings[key + "Scope"] = n == 0 ? "organization" : "global";
            if (n == 0) site.Settings[key + "OrganizationId"] = first.ToString();
            site.Settings[key + "FileId"] = file.ToString();
            site.Settings[key + "VersionId"] = version.ToString();
            site.Settings[key + "Purposes:0"] = "qa";
            site.Settings[key + "Purposes:1"] = "download";
            site.Settings[key + "Purposes:2"] = "preview";
            if (n == 1) site.Settings[key + "Purposes:3"] = "index";
        }
        await site.DeployAsync("r3");
        using (var scope = site.FileScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IVersionGrantAppService>();
            await Assert.ThrowsAsync<AbpAuthorizationException>(() => service.ListAsync(file, version, default));
        }
        var prefix = original;
        var grants = prefix + "/grants";
        var profile = await site.Gateway.GetFromJsonAsync<JsonElement>("/bff/user");
        Assert.Contains("File.VersionGrant.List", profile.GetProperty("permissions").ToString());
        var empty = await site.Gateway.GetFromJsonAsync<JsonElement>(grants);
        Assert.Empty(empty.GetProperty("items").EnumerateArray());
        Assert.True(empty.GetProperty("canCreate").GetBoolean());
        using var user = await site.SignInAsync("engineer");
        using var direct = await site.DirectAsync("engineer");
        using var other = await site.SignInAsync("otherplant");
        using var world = await site.SignInAsync("world");
        var target = new { roleId = quality, scope = "organization", organizationId = first, purpose = "qa" };
        var userProfile = await user.GetFromJsonAsync<JsonElement>("/bff/user");
        Assert.DoesNotContain("File.VersionGrant.List", userProfile.GetProperty("permissions").ToString());
        user.DefaultRequestHeaders.Add("X-Nexus-Role", manager.ToString());
        user.DefaultRequestHeaders.Add("X-Nexus-Organization", second.ToString());
        user.DefaultRequestHeaders.Add("X-Nexus-Operation", "File.VersionGrant.Create");
        user.DefaultRequestHeaders.Add("X-Nexus-Subject-Proof", "untrusted");
        var before = site.Arrivals;
        Assert.Equal(HttpStatusCode.Forbidden, (await user.PostAsJsonAsync(grants, target)).StatusCode);
        Assert.Equal(before, site.Arrivals);
        Assert.Equal(HttpStatusCode.Forbidden, (await direct.PostAsJsonAsync(grants, target)).StatusCode);
        var deniedAudit = await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        Assert.Contains(deniedAudit!, row => row.GetProperty("action").GetString() == "ApiDenied" &&
            row.GetProperty("application").GetString() == "File");
        Assert.Equal(HttpStatusCode.Forbidden, (await site.Gateway.PostAsJsonAsync(grants, target with { roleId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await site.Gateway.PostAsJsonAsync(grants, target with { organizationId = second })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await site.Gateway.PostAsJsonAsync(grants, target with { roleId = manager })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await site.Gateway.PostAsJsonAsync(grants,
            new { roleId = quality, scope = "organization", organizationId = first, purpose = "qa", canCreate = true })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await site.Gateway.PostAsJsonAsync(grants,
            target with { scope = "global" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await site.Gateway.PostAsJsonAsync(
            grants.Replace(version.ToString(), v2.ToString()), target)).StatusCode);
        Assert.Empty((await site.Gateway.GetFromJsonAsync<JsonElement>(grants)).GetProperty("items").EnumerateArray());
        var path = prefix + "/eligibility/qa";
        Assert.Equal(HttpStatusCode.NotFound, (await user.PostAsync(path, null)).StatusCode);
        if (Environment.GetEnvironmentVariable("NEXUS_BROWSER") == "1")
            await VersionGrantBrowser.RunAsync(site.Gateway, file, version, quality, first);
        else
            Assert.Equal(HttpStatusCode.NoContent, (await site.Gateway.PostAsJsonAsync(grants, target)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await site.Gateway.PostAsJsonAsync(grants, target)).StatusCode);
        var item = Assert.Single((await site.Gateway.GetFromJsonAsync<JsonElement>(grants)).GetProperty("items").EnumerateArray());
        Assert.True(item.GetProperty("canRevoke").GetBoolean());
        var revoke = grants + "/" + item.GetProperty("grantId").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await direct.PostAsync(path, null)).StatusCode);
        using var check = await user.PostAsync(path, null);
        Assert.Equal(HttpStatusCode.NoContent, check.StatusCode);
        Assert.Empty(await check.Content.ReadAsByteArrayAsync());
        Assert.Null(check.Content.Headers.ContentDisposition);
        Assert.Null(check.Headers.Location);
        Assert.Equal(HttpStatusCode.NotFound, (await direct.PostAsync(
            $"/api/file/files/{copy}/versions/{copyVersion}/eligibility/qa", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await direct.PostAsync(path.Replace(file.ToString(), copy.ToString()), null)).StatusCode);
        foreach (var damage in new Action<JsonNode>[]
        {
            body => body["assignments"]![0]!.AsObject().Remove("source"),
            body => body["assignments"]![0]!["mandatory"]!["type"] = "unknown",
            body => body["subjectId"] = Guid.NewGuid(),
            body => body["revision"] = "stale",
            body => body["assignments"]![0]!["purpose"] = "download",
            body => body["assignments"]![0]!["fields"]!["roleId"] = "plain",
            _ => throw new HttpRequestException("IAM unavailable")
        })
        {
            site.DamageDecision = damage;
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await direct.PostAsync(path, null)).StatusCode);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await site.Gateway.DeleteAsync(revoke)).StatusCode);
        }
        site.DamageDecision = null;
        Assert.Equal(HttpStatusCode.NoContent, (await direct.PostAsync(path, null)).StatusCode);
        foreach (var client in new[] { other, world })
            Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync(path, null)).StatusCode);
        foreach (var denied in new[] { path.Replace(version.ToString(), v2.ToString()), path.Replace(version.ToString(), v4.ToString()),
            prefix + "/eligibility/preview", prefix + "/eligibility/download" })
            Assert.Equal(HttpStatusCode.NotFound, (await user.PostAsync(denied, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await direct.DeleteAsync(revoke)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await site.Gateway.DeleteAsync(revoke)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await direct.PostAsync(path, null)).StatusCode);
        var repeated = await Task.WhenAll(site.Gateway.PostAsJsonAsync(grants, target),
            site.Gateway.PostAsJsonAsync(grants, target));
        Assert.All(repeated, response => Assert.Equal(HttpStatusCode.NoContent, response.StatusCode));
        var replacement = Assert.Single((await site.Gateway.GetFromJsonAsync<JsonElement>(grants)).GetProperty("items").EnumerateArray());
        var replacementPath = grants + "/" + replacement.GetProperty("grantId").GetGuid();
        Assert.NotEqual(revoke, replacementPath);
        Assert.Equal(HttpStatusCode.NotFound, (await site.Gateway.DeleteAsync(revoke)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await direct.PostAsync(path, null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await site.Gateway.DeleteAsync(replacementPath)).StatusCode);
        foreach (var purpose in new[] { "preview", "download" })
        {
            Assert.Equal(HttpStatusCode.NoContent, (await site.Gateway.PostAsJsonAsync(grants, target with { purpose = purpose })).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await direct.PostAsync(prefix + "/eligibility/" + purpose, null)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await user.PostAsync(path, null)).StatusCode);
            var row = Assert.Single((await site.Gateway.GetFromJsonAsync<JsonElement>(grants)).GetProperty("items").EnumerateArray());
            Assert.Equal(HttpStatusCode.NoContent, (await site.Gateway.DeleteAsync(grants + "/" + row.GetProperty("grantId").GetGuid())).StatusCode);
        }
        var globalTarget = new { roleId = quality, scope = "global", organizationId = (Guid?)null, purpose = "qa" };
        Assert.Equal(HttpStatusCode.NoContent, (await site.Gateway.PostAsJsonAsync(grants, globalTarget)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await user.PostAsync(path, null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await world.PostAsync(path, null)).StatusCode);
        var audit = await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        Assert.Contains(audit!, row => row.GetProperty("action").GetString() == "ApiAllowed");
        await site.DeployAsync("r3");
        Assert.Single((await site.Gateway.GetFromJsonAsync<JsonElement>(grants)).GetProperty("items").EnumerateArray());
        Assert.Equal(HttpStatusCode.NoContent, (await world.PostAsync(path, null)).StatusCode);
        await PermitAsync(admin, quality, ["VersionPreview"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await world.PostAsync(path, null)).StatusCode);
        iam.Settings["Authorization:MachineExecutors:versions-user:Sha256"] = null;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await site.Gateway.GetAsync(grants)).StatusCode);
    }

    [Fact]
    public async Task Index_eligibility_requires_a_dedicated_machine_and_separate_global_grant()
    {
        await using var site = new FileAuthorizationFixture();
        await site.StartAsync(true, "Workbench", "Upload");
        var (file, version) = await UploadAsync(site.Gateway);
        var admin = site.Admin;
        var iam = site.Identity;
        await site.PublishCutoverAsync("2.0.0", "r1");
        await PublishAsync(iam, "r2");
        var manager = await MachineIdentityTests.ReaderAsync(admin);
        var role = await CreateRoleAsync(admin, "IndexOnly");
        await PermitAsync(admin, manager, ["GrantList", "GrantCreate", "GrantRevoke", "Workbench"]);
        await MachineIdentityTests.PermitAsync(admin, role, "IAM");
        await PermitAsync(admin, role, ["VersionIndex"], machine: true);
        var secret = await MachineIdentityTests.SecretAsync(await admin.PostAsJsonAsync("/api/iam/machines", new
        {
            name = "索引测试", clientId = "version-index", kind = "service", application = "IAM",
            enabled = true, roleIds = new[] { role }
        }));
        using var auth = site.Auth();
        var token = await MachineIdentityTests.AccessTokenAsync(auth, "version-index", secret, "File");
        site.Settings["File:Authorization:VersionGrantUser"] = Credential(iam.Settings, "user");
        site.Settings["File:Authorization:VersionGrantMachine"] = Credential(iam.Settings, "machine");
        site.Settings["File:Authorization:IndexClientId"] = "version-index";
        const string key = "File:Authorization:GrantAdministrators:0:";
        site.Settings[key + "RoleId"] = manager.ToString();
        site.Settings[key + "Scope"] = "global";
        site.Settings[key + "FileId"] = file.ToString();
        site.Settings[key + "VersionId"] = version.ToString();
        site.Settings[key + "Purposes:0"] = "index";
        await site.DeployAsync("r3");
        using var machine = await site.MachineGatewayAsync("r3");
        machine.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var direct = site.Anonymous();
        direct.DefaultRequestHeaders.Authorization = new("Bearer", token);
        var prefix = $"/api/file/files/{file}/versions/{version}";
        var grants = prefix + "/grants";
        var index = prefix + "/eligibility/index";
        var target = new { roleId = role, scope = "global", organizationId = (Guid?)null, purpose = "index" };
        Assert.Equal(HttpStatusCode.NoContent, (await site.Gateway.PostAsJsonAsync(grants, target)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await machine.PostAsync(index, null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await direct.PostAsync(index, null)).StatusCode);
        Assert.False((await site.Gateway.PostAsync(index, null)).IsSuccessStatusCode);
        foreach (var purpose in new[] { "qa", "preview", "download" })
            Assert.False((await machine.PostAsync(prefix + "/eligibility/" + purpose, null)).IsSuccessStatusCode);
        var item = Assert.Single((await site.Gateway.GetFromJsonAsync<JsonElement>(grants)).GetProperty("items").EnumerateArray());
        var revoke = grants + "/" + item.GetProperty("grantId").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await site.Gateway.DeleteAsync(revoke)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await direct.PostAsync(index, null)).StatusCode);
        var audit = await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        Assert.Contains(audit!, row => row.GetProperty("action").GetString() == "MachineAllowed");
    }
}
