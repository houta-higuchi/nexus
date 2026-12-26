using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.File.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Machines;
using Xunit;
using static Nexus.Iam.IntegrationTests.Gateway.VersionGrantTests;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class DisclosureRetirementTests
{
    public DisclosureRetirementTests()
    {
    }

    [NodeFileAccessFact]
    public async Task Only_committed_irrecoverable_versions_authorize_cleanup()
    {
        await using var site = new FileAuthorizationFixture();
        await site.StartAsync(true, "Workbench", "Upload");
        var (file, version) = await UploadAsync(site.Gateway);
        var (other, second) = await UploadAsync(site.Gateway);
        var iam = site.Identity;
        var admin = site.Admin;
        (await admin.PostAsJsonAsync("/api/iam/applications", new
        {
            code = "Assistant", name = "Assistant", home = "https://assistant.test/", enabled = true
        })).EnsureSuccessStatusCode();
        await site.PublishCutoverAsync("2.0.0", "r1");
        await OnlineDelegationTests.PublishAsync(iam, "File", "FileRead", "file-read", "r2", "FileRead.Retirement");
        await OnlineDelegationTests.PublishAsync(iam, "Assistant", "FileJobs", "file-jobs", "0", "FileQa.Cleanup");
        await OnlineDelegationTests.PublishAsync(iam, "Assistant", "FileQa", "file-qa", "r1", "FileQa.Retire");
        (await admin.PostAsJsonAsync("/api/iam/roles", new
        {
            name = "Retirement", permissions = new[] { "Assistant.Access", "File.Access" }
        })).EnsureSuccessStatusCode();
        var role = (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/roles"))!
            .Single(r => r.GetProperty("name").GetString() == "Retirement").GetProperty("id").GetGuid();
        await PermitAsync(admin, role, ["ConfirmRetirement"], machine: true);
        await PermitAsync(admin, role, ["FileQa.Cleanup", "FileQa.Retire"], machine: true, application: "Assistant");
        const string clientId = "retire-only";
        var secret = await MachineIdentityTests.SecretAsync(await admin.PostAsJsonAsync("/api/iam/machines", new
        {
            name = "清理测试", clientId, kind = "service", application = "Assistant", enabled = true, roleIds = new[] { role }
        }));
        var settings = iam.Settings;
        var config = new
        {
            issuer = "https://issuer.test", authority = "https://authority.test", origin = "https://file.test",
            tenant = "isolated", revision = "r2", clientId, secret,
            admission = SourceEventTests.TaskCredential(settings, "Assistant", clientId, "FileQa.Cleanup", null),
            data = SourceEventTests.TaskCredential(settings, "Assistant", clientId, "FileQa.Cleanup", "FileQa.Retire")
        };
        const string executor = "Authorization:MachineExecutors:retire:";
        const string scope = "File:Authorization:Retirement:";
        site.Settings[scope + "Machine"] = OnlineDelegationTests.Credential(settings, "retire", "machine", "File");
        settings[executor + "ClientId"] = clientId;
        settings[executor + "Operations:0"] = "FileRead.Retirement";
        settings["Authorization:FileQa:Retirement:ClientId"] = clientId;
        site.Settings["File:Source:Tenant"] = config.tenant;
        site.Settings[scope + "ClientId"] = clientId;
        site.Settings[scope + "Tenant"] = config.tenant;
        site.Settings[scope + "Files:0"] = file.ToString();
        await site.DeployAsync("r3");

        using var auth = site.Auth();
        using var api = site.Anonymous();
        api.BaseAddress = new Uri(config.origin);
        const string path = "/internal/file/version-retirements/check";
        var item = new { fileId = file, versionId = version };
        async Task<bool> ConfirmAsync(Guid id, Guid target)
        {
            var reply = await api.PostAsJsonAsync(path, new { fileId = id, versionId = target });
            var value = await reply.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(id, value.GetProperty("fileId").GetGuid());
            Assert.Equal(target, value.GetProperty("versionId").GetGuid());
            return value.GetProperty("retired").GetBoolean();
        }
        var token = await MachineIdentityTests.AccessTokenAsync(auth, clientId, secret, "File");
        api.DefaultRequestHeaders.Authorization = new("Bearer", token);
        Assert.False(await ConfirmAsync(file, version));
        Assert.Equal(HttpStatusCode.BadRequest, (await api.PostAsJsonAsync(path, new { fileId = file, versionId = version, retired = true })).StatusCode);
        await VersionPublication.RecycleAsync(site.FileScope(), file, false);
        Assert.False(await ConfirmAsync(file, version));
        await VersionPublication.PurgeAsync(site.FileScope(), file, false);
        Assert.False(await ConfirmAsync(file, version));
        await VersionPublication.RecycleAsync(site.FileScope(), file, true);
        Assert.False(await ConfirmAsync(file, version));

        var connection = new Npgsql.NpgsqlConnectionStringBuilder(site.Settings["ConnectionStrings:File"]);
        await using var db = new Npgsql.NpgsqlConnection(connection.ConnectionString);
        await db.OpenAsync();
        await using var create = new Npgsql.NpgsqlCommand("CREATE DATABASE retirement_test", db);
        await create.ExecuteNonQueryAsync();
        var database = new UriBuilder("postgres", connection.Host!, connection.Port, "retirement_test")
        {
            UserName = connection.Username, Password = connection.Password
        }.Uri.AbsoluteUri;
        async Task<int> CleanupAsync(bool seed = false, string? error = null)
        {
            var result = await NodeSourceConsumer.ConsumeAsync(site,
                new { config, seed, item, other = new { fileId = other, versionId = second } }, database, "cleanup", error);
            return error == null ? result.GetProperty("removed").GetInt32() : -1;
        }
        Assert.Equal(0, await CleanupAsync(true));
        foreach (var id in new[] { file, other })
        {
            await VersionPublication.RecycleAsync(site.FileScope(), id, false);
            await VersionPublication.PurgeAsync(site.FileScope(), id, true);
        }
        Assert.False(await ConfirmAsync(file, version));
        Assert.Equal(0, await CleanupAsync());
        site.Settings[scope + "RestoreExcluded"] = "true";
        site.Settings[scope + "BackupExcluded"] = "true";
        await site.DeployAsync("r3");
        using var current = site.Anonymous();
        current.BaseAddress = api.BaseAddress;
        current.DefaultRequestHeaders.Authorization = api.DefaultRequestHeaders.Authorization;
        var confirmed = await current.PostAsJsonAsync(path, item);
        Assert.True((await confirmed.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>()).GetProperty("retired").GetBoolean());
        var mismatch = await current.PostAsJsonAsync(path, new { fileId = file, versionId = second });
        Assert.False((await mismatch.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>()).GetProperty("retired").GetBoolean());
        var outside = await current.PostAsJsonAsync(path, new { fileId = other, versionId = second });
        Assert.False((await outside.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>()).GetProperty("retired").GetBoolean());
        await PermitAsync(admin, role, ["ConfirmRetirement"], machine: true, hide: "retired");
        Assert.False((await current.PostAsJsonAsync(path, item)).IsSuccessStatusCode);
        await CleanupAsync(error: path + " 403");
        await PermitAsync(admin, role, ["ConfirmRetirement"], machine: true);
        await PermitAsync(admin, role, ["FileQa.Cleanup"], machine: true, application: "Assistant");
        await CleanupAsync(error: "/authorization/v1/file-qa-decisions 403");
        await PermitAsync(admin, role, ["FileQa.Cleanup", "FileQa.Retire"], machine: true, application: "Assistant");
        Assert.Equal(1, await CleanupAsync());
        Assert.Equal(0, await CleanupAsync());
        current.DefaultRequestHeaders.Authorization = new("Bearer",
            await MachineIdentityTests.AccessTokenAsync(auth, clientId, secret, "Assistant"));
        Assert.False((await current.PostAsJsonAsync(path, item)).IsSuccessStatusCode);
    }
}
