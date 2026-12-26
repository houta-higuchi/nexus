using Microsoft.Extensions.Logging;
using Nexus.TestBase.Logging;
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.VersionGrants;
using Volo.Abp.Authorization;
using Nexus.File.IntegrationTests.Fixtures;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Machines;
using Nexus.Iam.IntegrationTests.Manifests;
using Volo.Abp.Identity;
using Xunit;
using static Nexus.Iam.IntegrationTests.Gateway.VersionGrantTests;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class WholeGrantTests
{
    public WholeGrantTests()
    {
    }

    private static async Task PublishFileGrantsAsync(AdminFixture iam)
    {
        using var publisher = ManifestTests.Publisher(iam, "whole-grants", "FileGrants", "File");
        var template = JsonNode.Parse(await System.IO.File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "TestData", "file-grants.json")))!;
        template["baseRevision"] = "r3";
        foreach (var api in template["apis"]!.AsArray())
        {
            Assert.False(api!["enabled"]!.GetValue<bool>());
            api["enabled"] = true;
        }
        (await publisher.PutAsJsonAsync("/authorization/v1/applications/File/modules/FileGrants/manifest",
            template)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Whole_file_grant_covers_future_versions_but_not_other_files_or_purposes()
    {
        await using var site = new FileAuthorizationFixture();
        await site.StartAsync(true, "Workbench", "Upload");
        var (file, v1) = await UploadAsync(site.Gateway);
        var (_, v2) = await UploadAsync(site.Gateway, file, 1);
        var (_, v3) = await UploadAsync(site.Gateway, file, 2);
        var (copy, duplicate) = await UploadAsync(site.Gateway, number: 2);
        var admin = site.Admin;
        var iam = site.Identity;
        await site.PublishCutoverAsync("2.0.0", "r1");
        await PublishAsync(iam, "r2");
        await PublishFileGrantsAsync(iam);
        var manager = await MachineIdentityTests.ReaderAsync(admin);
        var quality = await CreateRoleAsync(admin, "Quality");
        await PermitAsync(admin, manager, ["GrantList", "GrantCreate", "GrantRevoke", "GrantWhole",
            "RevokeWhole", "GrantSources", "GrantInspect", "Workbench", "Upload"]);
        await PermitAsync(admin, quality, ["VersionQa", "VersionPreview"]);
        var backup = await CreateRoleAsync(admin, "Backup");
        await PermitAsync(admin, backup, ["VersionQa"]);
        var person = Guid.NewGuid();
        await Inspection.RunAsync<IdentityFixture>(iam.Settings, async services =>
        {
            var user = new IdentityUser(person, "engineer", "engineer@example.org");
            Assert.True((await services.Users.CreateAsync(user, iam.Password)).Succeeded);
            Assert.True((await services.Users.AddToRoleAsync(user, "Quality")).Succeeded);
            Assert.True((await services.Users.AddToRoleAsync(user, "Backup")).Succeeded);
        });
        const string prefix = "Authorization:MachineExecutors:grant-site:";
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        iam.Settings[prefix + "Application"] = "File";
        iam.Settings[prefix + "Stage"] = "service";
        iam.Settings[prefix + "FileQaProfile"] = "site";
        iam.Settings[prefix + "Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        var actions = new[] { "GrantAll", "RevokeAll", "Sources", "Remaining" };
        for (var n = 0; n < actions.Length; n++)
            iam.Settings[prefix + "Operations:" + n] = "File.VersionGrant." + actions[n];
        site.Settings["File:Authorization:FileQaSite"] = token;
        site.Settings["File:Authorization:VersionGrantUser"] = Credential(iam.Settings, "user");
        void Range(string key, Guid? version = null)
        {
            var path = "File:Authorization:" + key + ":";
            site.Settings[path + "RoleId"] = manager.ToString();
            site.Settings[path + "Scope"] = "global";
            site.Settings[path + "FileId"] = file.ToString();
            site.Settings[path + "VersionId"] = version?.ToString();
            site.Settings[path + "Purposes:0"] = "qa";
        }
        Range("WholeGrantAdministrators:0");
        Range("GrantAdministrators:0", v3);
        Range("GrantAdministrators:1", v1);
        Range("GrantAdministrators:2", v2);
        iam.Settings["Authorization:FileQa:Inspectors:0:RoleId"] = manager.ToString();
        iam.Settings["Authorization:FileQa:Inspectors:0:UserIds:0"] = person.ToString();
        await site.DeployAsync("r4");
        using var direct = await site.DirectAsync("engineer");
        var root = $"/api/file/files/{file}";
        string Version(Guid id) => root + "/versions/" + id;
        var grant = new { roleId = quality, scope = "global", organizationId = (Guid?)null, purpose = "qa" };
        var whole = new { grant.roleId, grant.scope, grant.organizationId, grant.purpose, versionScope = "wholeFile" };
        Assert.Equal(HttpStatusCode.NoContent, (await site.Gateway.PostAsJsonAsync(Version(v3) + "/grants", grant)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await direct.PostAsync(Version(v1) + "/eligibility/qa", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await site.Gateway.PostAsJsonAsync(root + "/grants", whole)).StatusCode);
        async Task<Guid> PublishNextAsync(int version)
        {
            var (sample, _) = await UploadAsync(site.Gateway, number: version);
            return await VersionPublication.AppendAsync(site.FileScope(), file, version, sample);
        }
        var v4 = await PublishNextAsync(3);
        foreach (var id in new[] { v1, v2, v3, v4 })
            Assert.Equal(HttpStatusCode.NoContent, (await direct.PostAsync(Version(id) + "/eligibility/qa", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await direct.PostAsync(Version(v4) + "/eligibility/preview", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await direct.PostAsync(
            $"/api/file/files/{copy}/versions/{duplicate}/eligibility/qa", null)).StatusCode);
        Range("GrantAdministrators:3", v4);
        Range("GrantInspectors:0", v4);
        site.Settings["File:Authorization:GrantInspectors:0:AllOrganizations"] = "true";
        var v5 = await PublishNextAsync(4);
        Range("GrantAdministrators:4", v5);
        await site.DeployAsync("r4");
        using var engineer = await site.SignInAsync("engineer");
        using var log = new CapturedLogs();
        using (var scope = site.FileScope())
        {
            scope.ServiceProvider.GetRequiredService<ILoggerFactory>().AddProvider(log);
            var service = scope.ServiceProvider.GetRequiredService<IVersionGrantAppService>();
            await Assert.ThrowsAsync<AbpAuthorizationException>(() => service.SourcesAsync(file, v4, default));
            await Assert.ThrowsAsync<AbpAuthorizationException>(() => service.RemainingAsync(file, v4,
                new InspectGrantInput { UserId = person, Purpose = "qa" }, default));
        }
        var path = Version(v4) + "/eligibility/qa";
        var sources = Version(v4) + "/grant-sources";
        var remaining = Version(v4) + "/remaining-access";
        var inspect = new { userId = person, purpose = "qa" };
        var reached = site.Arrivals;
        Assert.Equal(HttpStatusCode.Forbidden, (await engineer.GetAsync(sources)).StatusCode);
        Assert.Equal(reached, site.Arrivals);
        Assert.Equal(HttpStatusCode.Forbidden, (await direct.GetAsync(sources)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await site.Gateway.PostAsJsonAsync(root + "/grants", grant)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await site.Gateway.PostAsJsonAsync(root + "/grants", whole)).StatusCode);
        var listed = await site.Gateway.GetFromJsonAsync<JsonElement>(sources);
        var initial = Assert.Single(listed.GetProperty("items").EnumerateArray());
        Assert.True(initial.GetProperty("canRevoke").GetBoolean());
        Assert.Equal("wholeFile", initial.GetProperty("versionScope").GetString());
        Assert.Equal("user", initial.GetProperty("principal").GetString());
        var revoke = root + "/grants/" + initial.GetProperty("grantId").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await site.Gateway.DeleteAsync(
            Version(v4) + "/grants/" + initial.GetProperty("grantId").GetGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await site.Gateway.PostAsJsonAsync(remaining, inspect with { userId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await site.Gateway.PostAsJsonAsync(Version(v3) + "/remaining-access", inspect)).StatusCode);
        async Task CheckAsync(params Guid[] expected)
        {
            using var response = await site.Gateway.PostAsJsonAsync(remaining, inspect);
            var result = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();
            var matches = result.GetProperty("sources").EnumerateArray().ToArray();
            Assert.Equal(expected.Order(), matches.Select(r => r.GetProperty("roleId").GetGuid()).Order());
            Assert.All(matches, item => Assert.False(item.GetProperty("canRevoke").GetBoolean()));
            Assert.Equal(expected.Length > 0, result.GetProperty("allowed").GetBoolean());
            Assert.Equal(expected.Length > 0 ? HttpStatusCode.NoContent : HttpStatusCode.NotFound,
                (await engineer.PostAsync(path, null)).StatusCode);
        }
        await CheckAsync(quality);
        foreach (var fault in new Action<JsonNode>[]
        {
            body => body["inspect"]!["purpose"] = "download",
            body => body["inspectedAssignments"]![0]!.AsObject().Remove("roleId"),
            body => body.AsObject().Remove("inspectedAssignments"),
            _ => throw new HttpRequestException("IAM unavailable")
        })
        {
            site.DamageDecision = fault;
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await site.Gateway.PostAsJsonAsync(remaining, inspect)).StatusCode);
        }
        site.DamageDecision = null;
        var fixedV4 = Version(v4) + "/grants";
        Assert.Equal(HttpStatusCode.NoContent, (await site.Gateway.PostAsJsonAsync(fixedV4, grant with { roleId = backup })).StatusCode);
        await CheckAsync(quality, backup);
        Assert.Equal(HttpStatusCode.NoContent, (await site.Gateway.DeleteAsync(revoke)).StatusCode);
        await CheckAsync(backup);
        foreach (var id in new[] { v1, v2, v3, v5 })
            Assert.Equal(HttpStatusCode.NoContent, (await site.Gateway.PostAsJsonAsync(Version(id) + "/grants", grant)).StatusCode);
        var fixedRow = Assert.Single((await site.Gateway.GetFromJsonAsync<JsonElement>(fixedV4)).GetProperty("items").EnumerateArray());
        Assert.Equal(HttpStatusCode.NoContent, (await site.Gateway.DeleteAsync(fixedV4 + "/" + fixedRow.GetProperty("grantId").GetGuid())).StatusCode);
        await CheckAsync();
        var v6 = await PublishNextAsync(5);
        foreach (var id in new[] { v1, v2, v3, v5 })
            Assert.Equal(HttpStatusCode.NoContent, (await engineer.PostAsync(Version(id) + "/eligibility/qa", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await engineer.PostAsync(Version(v6) + "/eligibility/qa", null)).StatusCode);
        if (Environment.GetEnvironmentVariable("NEXUS_BROWSER") == "1")
        {
            var profile = await site.Gateway.GetFromJsonAsync<JsonElement>("/bff/user");
            Assert.Contains("File.VersionGrant.Sources", profile.GetProperty("permissions").ToString());
            await VersionGrantBrowser.RunAsync(site.Gateway, file, v4, quality, Guid.Empty, person);
            await CheckAsync();
        }
        var audit = await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        Assert.Contains(audit!, entry => entry.GetProperty("action").GetString() == "ApiAllowed" &&
            entry.GetProperty("application").GetString() == "File");
        void AssertRevoke(string operation, Guid grantId)
        {
            Assert.Contains(log.Records, record =>
                record.Any(field => field.Key == "Operation" && field.Value as string == operation) &&
                record.Any(field => field.Key == "GrantId" && field.Value is Guid id && id == grantId) &&
                record.Any(field => field.Key == "DecisionId" && field.Value is string { Length: > 0 }) &&
                record.Any(field => field.Key == "Purpose" && field.Value as string == "qa") &&
                record.Any(field => field.Key == "FileId" && field.Value is Guid id && id == file));
        }
        AssertRevoke("File.VersionGrant.RevokeAll", initial.GetProperty("grantId").GetGuid());
        AssertRevoke("File.VersionGrant.Revoke", fixedRow.GetProperty("grantId").GetGuid());
    }
}
