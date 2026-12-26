using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Machines;
using Xunit;
using static Nexus.Iam.IntegrationTests.Gateway.VersionGrantTests;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class FileSelectionTests
{
    public FileSelectionTests()
    {
    }

    [Fact]
    public async Task Only_granted_current_and_fixed_versions_with_launch_permission_are_listed()
    {
        await using var site = new FileAuthorizationFixture();
        await site.StartAsync(true, "Workbench", "Upload");
        var (file, first) = await UploadAsync(site.Gateway);
        await UploadAsync(site.Gateway, file, 1);
        var (_, version) = await UploadAsync(site.Gateway, file, 2);
        await UploadAsync(site.Gateway, number: 2);
        var admin = site.Admin;
        var iam = site.Identity;
        await site.PublishCutoverAsync("2.0.0", "r1");
        await PublishAsync(iam, "r2");
        string[] operations = ["File.Qa.Current", "File.Qa.Versions", "File.Qa.Launch"];
        await OnlineDelegationTests.PublishAsync(iam, "File", "FileSelection", "file-selection", "r3", operations);
        var manager = await MachineIdentityTests.ReaderAsync(admin);
        var reader = await CreateRoleAsync(admin, "Selection");
        await PermitAsync(admin, manager, ["Workbench", "GrantCreate", "GrantList"]);
        string[] features = ["SelectCurrent", "SelectVersions", "VersionQa"];
        await PermitAsync(admin, reader, [..features, "LaunchAssistant"]);
        await Inspection.RunAsync<IdentityFixture>(iam.Settings, async fixture =>
        {
            var user = new Volo.Abp.Identity.IdentityUser(Guid.NewGuid(), "chooser", "chooser@example.org");
            Assert.True((await fixture.Users.CreateAsync(user, iam.Password)).Succeeded);
            Assert.True((await fixture.Users.AddToRoleAsync(user, "Selection")).Succeeded);
        });
        site.Settings["File:Authorization:VersionGrantUser"] = Credential(iam.Settings, "user");
        site.Settings["File:Authorization:Selection"] = OnlineDelegationTests.Credential(iam.Settings, "selection", "site", "File");
        for (var n = 0; n < operations.Length; n++)
            iam.Settings["Authorization:MachineExecutors:selection:Operations:" + n] = operations[n];
        var allowed = new[] { first, version };
        for (var n = 0; n < allowed.Length; n++)
        {
            var path = $"File:Authorization:GrantAdministrators:{n}:";
            site.Settings[path + "RoleId"] = manager.ToString();
            site.Settings[path + "Scope"] = "global";
            site.Settings[path + "FileId"] = file.ToString();
            site.Settings[path + "VersionId"] = allowed[n].ToString();
            site.Settings[path + "Purposes:0"] = "qa";
        }
        await site.DeployAsync("r4");
        var root = $"/api/file/files/{file}";
        foreach (var id in allowed)
            (await site.Gateway.PostAsJsonAsync(root + $"/versions/{id}/grants",
                new { roleId = reader, scope = "global", organizationId = (Guid?)null, purpose = "qa" })).EnsureSuccessStatusCode();
        using var browser = await site.SignInAsync("chooser");
        using var direct = await site.DirectAsync("chooser");
        const string list = "/api/file/qa/files";
        async Task<Guid[]> ReadAsync(HttpClient client, string path)
        {
            using var response = await client.GetAsync(path);
            Assert.True(response.IsSuccessStatusCode, response.StatusCode + await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items").EnumerateArray()
                .Select(x => x.GetProperty("versionId").GetGuid()).ToArray();
        }
        Assert.Equal([version], await ReadAsync(browser, list));
        Assert.Equal([version, first], await ReadAsync(direct, root + "/qa/versions"));
        var malformed = new { requestId = Guid.NewGuid(), user = "other", items = new[]
        {
            new { fileId = file, versionId = version, selection = "current" }
        }};
        Assert.Equal(HttpStatusCode.BadRequest, (await direct.PostAsJsonAsync("/api/file/assistant-launches", malformed)).StatusCode);
        var invalid = new { requestId = Guid.NewGuid(), items = new[]
        {
            new { fileId = file, versionId = Guid.NewGuid(), selection = "fixed" }
        }};
        Assert.Equal(HttpStatusCode.NotFound, (await browser.PostAsJsonAsync("/api/file/assistant-launches", invalid)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await browser.GetAsync(list + "?cursor=50.invalid")).StatusCode);
        await PermitAsync(admin, reader, features);
        Assert.Empty(await ReadAsync(browser, list));
        await PermitAsync(admin, reader, ["SelectCurrent", "LaunchAssistant"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await direct.GetAsync(list)).StatusCode);
        await PermitAsync(admin, reader, ["VersionQa"]);
        var count = site.Arrivals;
        Assert.Equal(HttpStatusCode.Forbidden, (await browser.GetAsync(list)).StatusCode);
        Assert.Equal(count, site.Arrivals);
        Assert.Equal(HttpStatusCode.Forbidden, (await direct.GetAsync(list)).StatusCode);
    }
}
