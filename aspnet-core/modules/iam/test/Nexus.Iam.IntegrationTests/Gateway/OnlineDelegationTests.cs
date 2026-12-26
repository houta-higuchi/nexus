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

public sealed class OnlineDelegationTests
{
    public OnlineDelegationTests()
    {
    }

    internal static async Task PublishAsync(AdminFixture iam, string application, string module, string template,
        string baseline, params string[] enabled)
    {
        var document = JsonNode.Parse(await System.IO.File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "TestData", template + ".json")))!;
        using var publisher = ManifestTests.Publisher(iam, template, module, application);
        document["baseRevision"] = baseline;
        var remaining = enabled.ToHashSet();
        foreach (var item in document["apis"]!.AsArray())
        {
            Assert.False(item!["enabled"]!.GetValue<bool>());
            item["enabled"] = remaining.Remove(item["code"]!.GetValue<string>());
        }
        Assert.Empty(remaining);
        using var response = await publisher.PutAsJsonAsync(
            $"/authorization/v1/applications/{application}/modules/{module}/manifest", document);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Online_user_without_File_site_admission_and_dedicated_service_read_only_their_shared_version()
    {
        await using var site = new FileAuthorizationFixture();
        await site.StartAsync(true, "Workbench", "Upload");
        var admin = site.Admin;
        var iam = site.Identity;
        (await admin.PostAsJsonAsync("/api/iam/applications", new
        {
            code = "Assistant", name = "Assistant", home = "https://assistant.test/", enabled = true
        })).EnsureSuccessStatusCode();
        await PublishAsync(iam, "Assistant", "FileBridge", "file-bridge", "0", "FileQa.DelegateQa");
        await site.PublishCutoverAsync("2.0.0", "r1");
        await PublishAsync(iam, "File", "FileRead", "file-read", "r2",
            "FileRead.Check", "FileRead.Metadata", "FileRead.Content");

        const string clientId = "online-qa";
        const string callback = "https://assistant.test/bff/callback";
        var clientSecret = await MachineIdentityTests.SecretAsync(await admin.PostAsJsonAsync("/api/iam/clients", new
        {
            clientId = "assistant-web", name = "Assistant", application = "Assistant", enabled = true,
            callback, logout = "https://assistant.test/", scope = "openid offline_access"
        }));
        var userRole = await RoleAsync("OnlineReader", "Assistant.Access");
        var onlineRole = await RoleAsync("OnlineService", "File.Access");
        var features = new[] { "QaCheck", "QaMetadata", "QaContent" };
        await AllowAsync(userRole, "File", features);
        await AllowAsync(userRole, "Assistant", ["FileQa.DelegateQa"]);
        await AllowAsync(onlineRole, "File", features, true);
        const string userName = "qareader";
        await SuccessAsync(await admin.PostAsJsonAsync("/api/iam/users", new { userName, name = "读取者", password = iam.Password }));
        var actor = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=" + userName))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        await SuccessAsync(await admin.PutAsJsonAsync($"/api/iam/users/{actor}/roles", new { roles = new[] { "OnlineReader" } }));
        using var user = (await iam.LoginAsync(userName, iam.Password, "assistant-web", clientSecret, callback)).Api;
        var userToken = user.DefaultRequestHeaders.Authorization!.Parameter!;
        var secret = await MachineIdentityTests.SecretAsync(await admin.PostAsJsonAsync("/api/iam/machines", new
        {
            name = "在线问答", clientId, kind = "service", application = "Assistant", enabled = true, roleIds = new[] { onlineRole }
        }));
        using var auth = site.Auth();
        var machine = await MachineIdentityTests.AccessTokenAsync(auth, clientId, secret, "File");
        var issue = Credential(iam.Settings, "issuer", "issue", "Assistant");
        var target = Credential(iam.Settings, "recipient", "target", "File");
        const string key = "Authorization:FileQa:Bindings:online:";
        iam.Settings[key + "Source"] = "issuer";
        iam.Settings[key + "Target"] = "recipient";
        iam.Settings[key + "ClientId"] = clientId;
        iam.Settings[key + "SourceRevision"] = "r1";
        iam.Settings[key + "TargetRevision"] = "r3";
        iam.Settings[key + "Mode"] = "delegated";
        iam.Settings[key + "Purpose"] = "qa";
        iam.Settings[key + "RoleId"] = onlineRole.ToString();
        iam.Settings[key + "LifetimeSeconds"] = "60";
        iam.Settings[key + "Operations:0"] = "FileRead.Check";
        iam.Settings[key + "Operations:1"] = "FileRead.Metadata";
        iam.Settings[key + "Operations:2"] = "FileRead.Content";
        var file = Guid.NewGuid();
        var version = Guid.NewGuid();
        using var api = iam.Api();
        var source = new { application = "Assistant", api = "FileQa.DelegateQa", operation = "FileQa.DelegateQa", revision = "r1" };
        var entry = new { application = "File", api = "FileRead.Content", operation = "FileRead.Content", revision = "r3" };
        var call = new { callId = Guid.NewGuid(), purpose = "qa", fileId = file, versionId = version, requireCurrent = false };
        var request = new { schemaVersion = "1.0", mode = "delegated", source, target = entry, call };
        var response = await SendAsync(api, "delegations", issue, machine, userToken, request);
        await SuccessAsync(response);
        var receipt = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(call.callId, receipt.GetProperty("callId").GetGuid());
        var proof = Assert.Single(response.Headers.GetValues("X-Nexus-Delegation-Proof"));
        var decision = new { schemaVersion = "1.0", mode = "delegated", stage = "service", entry, call,
            capabilities = new[] { "fileQaAssignment" } };
        var verified = await SendAsync(api, "decisions", target, machine, proof, decision);
        await SuccessAsync(verified);
        var body = await verified.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(actor, body.GetProperty("subject").GetProperty("subjectId").GetGuid());
        Assert.Equal(clientId, body.GetProperty("service").GetProperty("clientId").GetString());
        Assert.Equal(receipt.GetProperty("chainId").GetString(), body.GetProperty("chainId").GetString());
        Assert.False((await SendAsync(api, "decisions", target, machine, proof, decision)).IsSuccessStatusCode);
        Assert.False((await SendAsync(api, "delegations", issue, machine, userToken, request)).IsSuccessStatusCode);

        async Task<Guid> RoleAsync(string name, string permission)
        {
            await SuccessAsync(await admin.PostAsJsonAsync("/api/iam/roles", new { name, permissions = new[] { permission } }));
            return (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/roles"))!
                .Single(r => r.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
        }

        async Task AllowAsync(Guid role, string application, string[] enabled, bool service = false)
        {
            var path = $"/api/iam/roles/{role}/features/{application}";
            var data = await admin.GetFromJsonAsync<JsonElement>(path);
            var scopes = data.GetProperty("contributions").EnumerateObject().Where(x => enabled.Contains(x.Value.GetString()))
                .ToDictionary(x => x.Name, _ => "all");
            var reads = data.GetProperty("readOptions").EnumerateObject()
                .Where(x => scopes.Keys.Any(k => x.Name.StartsWith(k + "/", StringComparison.Ordinal)))
                .ToDictionary(x => x.Name, _ => "plain");
            await SuccessAsync(await admin.PutAsJsonAsync(path, new
            {
                revision = data.GetProperty("revision"), features = enabled, scopes, reads,
                machineSubjects = service ? new[] { "service" } : Array.Empty<string>()
            }));
        }
    }

    private static async Task SuccessAsync(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
            Assert.Fail(response.StatusCode + " " + await response.Content.ReadAsStringAsync());
    }

    private static string Credential(IConfiguration config, string name, string profile, string application)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var prefix = $"Authorization:MachineExecutors:{name}:";
        config[prefix + "Application"] = application;
        config[prefix + "Stage"] = "service";
        config[prefix + "FileQaProfile"] = profile;
        config[prefix + "Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        return token;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient api, string endpoint, string executor,
        string machine, string upstream, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/authorization/v1/file-qa-" + endpoint);
        request.Headers.Authorization = new("Bearer", executor);
        request.Headers.Add("X-Nexus-Subject-Proof", machine);
        request.Headers.Add("X-Nexus-Upstream-Proof", upstream);
        request.Content = JsonContent.Create(body);
        return await api.SendAsync(request);
    }
}
