using System.Text.Json;
using Microsoft.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.Permissions;
using Nexus.Iam.IntegrationTests.Gateway;
using Nexus.File.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal sealed partial class AiBrowserFixture
{
    private readonly AttachmentList attachmentList = new AttachmentList();
    private readonly Guid attachmentScope = Guid.NewGuid();
    private object? sourceSettings;
    private Guid indexRole;

    // The Testing site explicitly allows BOTH ids through its list filter.
    private sealed class AttachmentList : IFileReadGrants
    {
        public Guid Actor;
        public Guid[] Ids = [];

        public AttachmentList()
        {
        }

        public Task<IReadOnlyCollection<Guid>?> ResolveAsync(Guid actor, string operation, CancellationToken ct) =>
            Task.FromResult<IReadOnlyCollection<Guid>?>(actor == Actor && operation == "File.File.List" ? Ids : null);
    }

    private async Task PrepareAttachmentControlAsync()
    {
        const string clientId = "version-index";
        await PublishAsync("VersionGrants", "r3", "version-grants", "File.VersionGrant.List", "File.VersionGrant.Create",
            "File.VersionGrant.Revoke", "File.Eligibility.Index");
        await PublishAsync("FileSource", "r4", "file-source", "FileRead.Revision", "FileRead.Members");
        await PublishAsync("FileRead", "r5", "file-read", "FileRead.IndexMetadata", "FileRead.IndexContent");
        manager = await RoleAsync("ControlPublisher", "File.Access");
        await PermitAsync(manager, "File", ["Workbench", "Upload", "View", "GrantList", "GrantCreate", "GrantRevoke"]);
        await AdminAsync("users", "POST", new { userName = "editor", name = "editor", password = site.Password });
        var actor = (await AdminAsync("users?userName=editor")).GetProperty("items")[0].GetProperty("id").GetGuid();
        await AdminAsync($"users/{actor}/roles", "PUT", new { roles = new[] { "ControlPublisher" } });
        attachmentList.Actor = actor;
        indexRole = await RoleAsync("IndexOnly", "File.Access");
        await PermitAsync(indexRole, "File", ["VersionIndex", "IndexRevision", "IndexMembers", "IndexMetadata", "IndexContent"], true);
        var secret = await MachineAsync(clientId, "Assistant", indexRole);
        var file = fileEnvironment!.Settings;
        var settings = site.Settings;
        var auth = file.GetSection("File:Authorization");
        auth["VersionGrantUser"] = VersionGrantTests.Credential(settings, "user");
        auth["VersionGrantMachine"] = VersionGrantTests.Credential(settings, "machine");
        auth["IndexClientId"] = clientId;
        auth["IndexMachine"] = OnlineDelegationTests.Credential(settings, "index", "machine", "File");
        var executor = settings.GetSection("Authorization:MachineExecutors:index");
        executor["ClientId"] = clientId;
        executor["Operations:0"] = "FileRead.Revision";
        executor["Operations:1"] = "FileRead.Members";
        executor["Operations:2"] = "FileRead.IndexMetadata";
        executor["Operations:3"] = "FileRead.IndexContent";
        sourceSettings = new
        {
            issuer = settings["Issuer"], origin = settings["File:Api"], clientId, secret, scope = attachmentScope
        };
    }

    private async Task SubscribeAttachmentControlAsync()
    {
        var file = fileEnvironment!.Settings;
        var tenant = file["File:Authorization:Attachment:TenantId"]!;
        file["File:Source:Tenant"] = tenant;
        await VersionPublication.SubscribeIndexAsync(file["ConnectionStrings:File"]!, tenant, attachmentScope);
    }

    public async Task AssertAttachmentExcludedAsync(JsonElement upload)
    {
        await using var author = await NewContextAsync();
        var page = await author.NewPageAsync();
        page.SetDefaultTimeout(60000);
        await page.GotoAsync(FileHome);
        await page.GetByLabel("用户名").FillAsync("editor");
        await page.Locator("#password").FillAsync(site.Password);
        var profile = await page.RunAndWaitForResponseAsync(
            () => page.Locator("#password").PressAsync("Enter"), FileHome + "bff/user");
        Assert.Equal(200, profile.Status);
        var control = await page.EvaluateAsync<JsonElement>("""
            async () => {
                const body = new FormData();
                body.append('file', new File(['普通资料'], '校验对照.txt', {type:'text/plain'}));
                const response = await fetch('/api/file/files', {method:'POST', headers:{'X-Nexus-CSRF':'1'}, body});
                return response.json();
            }
            """);
        var id = control.GetProperty("fileId").GetGuid();
        var version = control.GetProperty("versionId").GetGuid();
        attachmentList.Ids = [id, upload.GetProperty("fileId").GetGuid()];
        var directories = new[] { Guid.NewGuid(), Guid.NewGuid() };
        await VersionPublication.LinkDirectoriesAsync(fileApp.Services.CreateScope(), directories, id);
        foreach (var query in new[] { "", "?q=校验" })
        {
            var data = await page.EvaluateAsync<JsonElement>("""
                async query => {
                    const response = await fetch('/api/file/files' + query);
                    if (!response.ok) throw Error('File list ' + response.status);
                    return response.json();
                }
                """, query);
            Assert.Equal(1, data.GetProperty("total").GetInt32());
            Assert.Equal(id, Assert.Single(data.GetProperty("items").EnumerateArray()).GetProperty("fileId").GetGuid());
        }
        Assert.Equal(403, await page.EvaluateAsync<int>("async () => (await fetch('/api/file/files?unfiled=true')).status"));
        var grant = fileEnvironment!.Settings.GetSection("File:Authorization:GrantAdministrators:0");
        grant["RoleId"] = manager.ToString();
        grant["Scope"] = "global";
        grant["FileId"] = id.ToString();
        grant["VersionId"] = version.ToString();
        grant["Purposes:0"] = "index";
        var granted = await page.EvaluateAsync<int>("""
            async ([url, roleId]) => (await fetch(url, {method:'POST', headers:{'X-Nexus-CSRF':'1','Content-Type':'application/json'},
                body: JSON.stringify({roleId, scope:'global', organizationId:null, purpose:'index'})})).status
            """, new[] { $"/api/file/files/{id}/versions/{version}/grants", indexRole.ToString() });
        Assert.Equal(204, granted);
        var result = await WorkerAsync("sources", new
        {
            directories, control = new { fileId = id, versionId = version },
            attachment = new { fileId = upload.GetProperty("fileId"), versionId = upload.GetProperty("versionId") }
        });
        Assert.Equal("ok", result.GetProperty("control").GetString());
        Assert.Equal("denied", result.GetProperty("attachment").GetString());
        Assert.Equal(id, Assert.Single(result.GetProperty("source").EnumerateArray()).GetGuid());
        Assert.Equal(version, Assert.Single(result.GetProperty("members").EnumerateArray()).GetGuid());
        Assert.Equal(directories.Order(), result.GetProperty("directories").EnumerateArray().Select(d => d.GetGuid()).Order());
    }
}
