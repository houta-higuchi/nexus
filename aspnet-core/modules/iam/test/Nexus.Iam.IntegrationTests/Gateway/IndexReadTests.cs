using Microsoft.Extensions.DependencyInjection;
using Nexus.File.FileReads;
using Volo.Abp.Authorization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Machines;
using Nexus.Iam.IntegrationTests.Manifests;
using Xunit;
using static Nexus.Iam.IntegrationTests.Gateway.VersionGrantTests;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class IndexReadTests
{
    public IndexReadTests()
    {
    }

    [Fact]
    public async Task Index_machine_reads_only_the_authorized_version()
    {
        await using var site = new FileAuthorizationFixture();
        await site.StartAsync(true, "Workbench", "Upload");
        var (file, _) = await UploadAsync(site.Gateway);
        await UploadAsync(site.Gateway, file, 1);
        var (_, version) = await UploadAsync(site.Gateway, file, 2);
        var (_, v4) = await UploadAsync(site.Gateway, file, 3);
        var iam = site.Identity;
        var admin = site.Admin;
        (await admin.PostAsJsonAsync("/api/iam/applications", new
        {
            code = "Assistant", name = "Assistant", home = "https://assistant.test/", enabled = true
        })).EnsureSuccessStatusCode();
        await site.PublishCutoverAsync("2.0.0", "r1");
        await PublishAsync(iam, "r2");
        var template = JsonNode.Parse(await System.IO.File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "TestData", "file-read.json")))!;
        template["baseRevision"] = "r3";
        foreach (var api in template["apis"]!.AsArray())
        {
            Assert.False(api!["enabled"]!.GetValue<bool>());
            api["enabled"] = api["code"]!.GetValue<string>() is "FileRead.IndexMetadata" or "FileRead.IndexContent";
        }
        using var publisher = ManifestTests.Publisher(iam, "index-read", "FileRead", "File");
        (await publisher.PutAsJsonAsync("/authorization/v1/applications/File/modules/FileRead/manifest",
            template)).EnsureSuccessStatusCode();
        var manager = await MachineIdentityTests.ReaderAsync(admin);
        (await admin.PostAsJsonAsync("/api/iam/roles", new
        {
            name = "IndexOnly", permissions = new[] { "File.Access", "IAM.Access" }
        })).EnsureSuccessStatusCode();
        var role = (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/roles"))!
            .Single(r => r.GetProperty("name").GetString() == "IndexOnly").GetProperty("id").GetGuid();
        await PermitAsync(admin, manager, ["GrantList", "GrantCreate", "GrantRevoke", "Workbench"]);
        await MachineIdentityTests.PermitAsync(admin, role, "IAM");
        await PermitAsync(admin, role, ["VersionIndex", "IndexMetadata", "IndexContent"], machine: true);
        var secret = await MachineIdentityTests.SecretAsync(await admin.PostAsJsonAsync("/api/iam/machines", new
        {
            name = "索引测试", clientId = "version-index", kind = "service", application = "Assistant",
            enabled = true, roleIds = new[] { role }
        }));
        using var auth = site.Auth();
        var token = await MachineIdentityTests.AccessTokenAsync(auth, "version-index", secret, "File");
        site.Settings["File:Authorization:VersionGrantUser"] = Credential(iam.Settings, "user");
        site.Settings["File:Authorization:VersionGrantMachine"] = Credential(iam.Settings, "machine");
        site.Settings["File:Authorization:IndexClientId"] = "version-index";
        var credential = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        const string executor = "Authorization:MachineExecutors:index:";
        iam.Settings[executor + "Application"] = "File";
        iam.Settings[executor + "Stage"] = "service";
        iam.Settings[executor + "FileQaProfile"] = "machine";
        iam.Settings[executor + "ClientId"] = "version-index";
        iam.Settings[executor + "Operations:0"] = "FileRead.IndexMetadata";
        iam.Settings[executor + "Operations:1"] = "FileRead.IndexContent";
        iam.Settings[executor + "Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(credential)));
        site.Settings["File:Authorization:IndexMachine"] = credential;
        const string key = "File:Authorization:GrantAdministrators:0:";
        site.Settings[key + "RoleId"] = manager.ToString();
        site.Settings[key + "Scope"] = "global";
        site.Settings[key + "FileId"] = file.ToString();
        site.Settings[key + "VersionId"] = version.ToString();
        site.Settings[key + "Purposes:0"] = "index";
        site.Settings[key + "Purposes:1"] = "qa";
        await site.DeployAsync("r4");
        using var machine = await site.MachineGatewayAsync("r4");
        machine.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var direct = site.Anonymous();
        direct.DefaultRequestHeaders.Authorization = new("Bearer", token);
        var prefix = $"/api/file/files/{file}/versions/{version}";
        var grants = prefix + "/grants";
        var target = new { roleId = role, scope = "global", organizationId = (Guid?)null, purpose = "index" };
        Assert.Equal(HttpStatusCode.NoContent, (await site.Gateway.PostAsJsonAsync(grants, target)).StatusCode);
        using (var scope = site.FileScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IIndexReadAppService>();
            await Assert.ThrowsAsync<AbpAuthorizationException>(() => service.MetadataAsync(file, version, default));
            await Assert.ThrowsAsync<AbpAuthorizationException>(() => service.ContentAsync(file, version, default));
        }
        var metadata = prefix + "/index/metadata";
        var data = await machine.GetFromJsonAsync<JsonElement>(metadata);
        Assert.Equal(file, data.GetProperty("fileId").GetGuid());
        Assert.Equal(version, data.GetProperty("versionId").GetGuid());
        Assert.Equal("sample.txt", data.GetProperty("fileName").GetString());
        Assert.Equal(3, data.GetProperty("version").GetInt32());
        Assert.Equal(5, data.EnumerateObject().Count());
        var content = prefix + "/index/content";
        using var stream = await machine.GetAsync(content);
        Assert.Equal("manual 2", await stream.EnsureSuccessStatusCode().Content.ReadAsStringAsync());
        Assert.Equal("application/octet-stream", stream.Content.Headers.ContentType?.MediaType);
        Assert.Null(stream.Content.Headers.ContentDisposition);
        Assert.Null(stream.Headers.Location);
        Assert.True(stream.Headers.CacheControl?.NoStore);
        Assert.Equal("manual 2", await direct.GetStringAsync(content));
        if (Environment.GetEnvironmentVariable("NEXUS_NODE_FILE_ACCESS") == "1")
        {
            var result = await NodeIndexReader.ReadAsync(auth, machine, secret, file, version);
            Assert.Equal("ok", result.GetProperty("status").GetString());
            Assert.Equal("manual 2", result.GetProperty("content").GetString());
            Assert.Equal(version, result.GetProperty("metadata").GetProperty("versionId").GetGuid());
        }

        var machineId = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/machines"))
            .GetProperty("items").EnumerateArray().Single().GetProperty("id").GetGuid();
        var audit = await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        Assert.Contains(audit!, row => row.GetProperty("action").GetString() == "MachineAllowed" &&
            row.GetProperty("target").GetString() == "FileRead.IndexContent" &&
            row.GetProperty("actor").GetString() == $"machine:{machineId:D}");

        foreach (var path in new[] { metadata, content })
        {
            var newer = path.Replace(version.ToString(), v4.ToString());
            await ClosedAsync(await machine.GetAsync(newer), 404);
            await ClosedAsync(await direct.GetAsync(newer), 404);
            await ClosedAsync(await direct.GetAsync(path + "?purpose=qa"), 400);
            await ClosedAsync(await site.Gateway.GetAsync(path), 403);
        }
        await ClosedAsync(await direct.GetAsync(prefix + "/download"), 401);
        foreach (var purpose in new[] { "qa", "preview", "download" })
        {
            await ClosedAsync(await direct.PostAsync(prefix + "/eligibility/" + purpose, null), 401);
            await ClosedAsync(await machine.PostAsync(prefix + "/eligibility/" + purpose, null), 403);
        }
        var wrong = await MachineIdentityTests.SecretAsync(await admin.PostAsJsonAsync("/api/iam/machines", new
        {
            name = "其他客户端", clientId = "other-service", kind = "service", application = "IAM",
            enabled = true, roleIds = new[] { role }
        }));
        foreach (var (proof, status) in new[]
        {
            (await MachineIdentityTests.AccessTokenAsync(auth, "version-index", secret, "IAM"), 401),
            (await MachineIdentityTests.AccessTokenAsync(auth, "other-service", wrong, "File"), 403)
        })
        {
            var arrivals = site.Arrivals;
            foreach (var client in new[] { machine, direct })
            {
                client.DefaultRequestHeaders.Authorization = new("Bearer", proof);
                await ClosedAsync(await client.GetAsync(content), status);
                client.DefaultRequestHeaders.Authorization = new("Bearer", token);
            }
            Assert.Equal(arrivals, site.Arrivals);
        }

        // The original machine must also lose access if its role is shared with another client.
        await ClosedAsync(await direct.GetAsync(content), 403);
        var other = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/machines"))
            .GetProperty("items").EnumerateArray().Single(x => x.GetProperty("clientId").GetString() == "other-service");
        (await admin.PutAsJsonAsync("/api/iam/machines/" + other.GetProperty("id").GetGuid(), new
        {
            version = other.GetProperty("version").GetInt64(), enabled = false, roleIds = Array.Empty<Guid>()
        })).EnsureSuccessStatusCode();
        direct.DefaultRequestHeaders.Add("X-Nexus-Upstream-Proof", "untrusted");
        await ClosedAsync(await direct.GetAsync(content), 403);
        direct.DefaultRequestHeaders.Remove("X-Nexus-Upstream-Proof");
        await PermitAsync(admin, role, ["VersionIndex", "IndexMetadata"], machine: true);
        var before = site.Arrivals;
        await ClosedAsync(await machine.GetAsync(content), 403);
        Assert.Equal(before, site.Arrivals);
        await ClosedAsync(await direct.GetAsync(content), 403);
        Assert.Equal(HttpStatusCode.OK, (await direct.GetAsync(metadata)).StatusCode);
        await PermitAsync(admin, role, ["VersionIndex", "IndexMetadata", "IndexContent"], machine: true);
        foreach (var damage in new Action<JsonNode>[]
        {
            body => body["subject"]!["assignments"]![0]!["fields"] = new JsonObject(),
            body => body["subject"]!["clientId"] = "other-service",
            body => body["entry"]!["revision"] = "stale",
            body => body["subject"]!["assignments"]![0]!["purpose"] = "qa",
            _ => throw new HttpRequestException("IAM unavailable")
        })
        {
            site.DamageDecision = damage;
            await ClosedAsync(await direct.GetAsync(metadata), 503);
            await ClosedAsync(await direct.GetAsync(content), 503);
        }
        site.DamageDecision = null;
        Assert.Equal("manual 2", await direct.GetStringAsync(content));
        var item = Assert.Single((await site.Gateway.GetFromJsonAsync<JsonElement>(grants)).GetProperty("items").EnumerateArray());
        async Task RevokeAsync() => Assert.Equal(HttpStatusCode.NoContent,
            (await site.Gateway.DeleteAsync(grants + "/" + item.GetProperty("grantId").GetGuid())).StatusCode);
        if (Environment.GetEnvironmentVariable("NEXUS_NODE_FILE_ACCESS") == "1")
        {
            var result = await NodeIndexReader.ReadAsync(auth, machine, secret, file, version, RevokeAsync);
            Assert.Equal("denied", result.GetProperty("status").GetString());
            Assert.Single(result.EnumerateObject());
        }
        else await RevokeAsync();
        var qa = await CreateRoleAsync(admin, "QaOnly");
        await PermitAsync(admin, qa, ["VersionQa"]);
        Assert.Equal(HttpStatusCode.NoContent,
            (await site.Gateway.PostAsJsonAsync(grants, target with { roleId = qa, purpose = "qa" })).StatusCode);
        foreach (var client in new[] { machine, direct })
        {
            await ClosedAsync(await client.GetAsync(metadata), 404);
            await ClosedAsync(await client.GetAsync(content), 404);
        }
    }

    internal static async Task ClosedAsync(HttpResponseMessage response, int expected)
    {
        Assert.Equal(expected, (int)response.StatusCode);
        Assert.Null(response.Content.Headers.ContentDisposition);
        Assert.Null(response.Headers.Location);
        Assert.Null(response.Content.Headers.ContentLocation);
        Assert.False(response.Headers.Contains("Link"));
        Assert.False(response.Headers.Contains("Refresh"));
        Assert.False(response.Headers.Contains("X-Accel-Redirect"));
        var text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("manual", text);
        Assert.DoesNotContain("sample.txt", text);
        Assert.DoesNotContain("/download", text);
        Assert.DoesNotContain("://", text);
        if (text.Length != 0)
        {
            var body = JsonSerializer.Deserialize<JsonElement>(text);
            Assert.Equal(2, body.EnumerateObject().Count());
            Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("code").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("correlationId").GetString()));
        }
    }
}
