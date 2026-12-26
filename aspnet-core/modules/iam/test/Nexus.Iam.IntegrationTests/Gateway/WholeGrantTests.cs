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
        var person = Guid.NewGuid();
        await Inspection.RunAsync<IdentityFixture>(iam.Settings, async services =>
        {
            var user = new IdentityUser(person, "engineer", "engineer@example.org");
            Assert.True((await services.Users.CreateAsync(user, iam.Password)).Succeeded);
            Assert.True((await services.Users.AddToRoleAsync(user, "Quality")).Succeeded);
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
    }
}
