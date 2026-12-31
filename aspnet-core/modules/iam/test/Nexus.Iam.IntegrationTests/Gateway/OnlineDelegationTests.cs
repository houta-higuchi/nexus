using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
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
        var (file, _) = await VersionGrantTests.UploadAsync(site.Gateway);
        var (_, prior) = await VersionGrantTests.UploadAsync(site.Gateway, file, 1);
        var (_, version) = await VersionGrantTests.UploadAsync(site.Gateway, file, 2);
        await VersionGrantTests.UploadAsync(site.Gateway, file, 3);
        var admin = site.Admin;
        var iam = site.Identity;
        (await admin.PostAsJsonAsync("/api/iam/applications", new
        {
            code = "Assistant", name = "Assistant", home = "https://assistant.test/", enabled = true
        })).EnsureSuccessStatusCode();
        await PublishAsync(iam, "Assistant", "FileBridge", "file-bridge", "0", "FileQa.DelegateQa");
        await site.PublishCutoverAsync("2.0.0", "r1");
        await VersionGrantTests.PublishAsync(iam, "r2");
        await PublishAsync(iam, "File", "FileGrants", "file-grants", "r3",
            "File.VersionGrant.GrantService", "File.VersionGrant.RevokeService", "File.VersionGrant.Sources");
        await PublishAsync(iam, "File", "FileRead", "file-read", "r4",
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
        await AllowAsync(userRole, "File", [.. features, "VersionQa"]);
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
        iam.Settings[key + "TargetRevision"] = "r5";
        iam.Settings[key + "Mode"] = "delegated";
        iam.Settings[key + "Purpose"] = "qa";
        iam.Settings[key + "RoleId"] = onlineRole.ToString();
        iam.Settings[key + "LifetimeSeconds"] = "60";
        iam.Settings[key + "Operations:0"] = "FileRead.Check";
        iam.Settings[key + "Operations:1"] = "FileRead.Metadata";
        iam.Settings[key + "Operations:2"] = "FileRead.Content";

        using var api = iam.Api();
        var source = new { application = "Assistant", api = "FileQa.DelegateQa", operation = "FileQa.DelegateQa", revision = "r1" };
        var entry = new { application = "File", api = "FileRead.Content", operation = "FileRead.Content", revision = "r5" };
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

        var manager = await MachineIdentityTests.ReaderAsync(admin);
        await AllowAsync(manager, "File", ["Workbench", "GrantList", "GrantCreate", "GrantRevoke", "GrantCaller",
            "RevokeCaller", "GrantSources"]);
        site.Settings["File:Authorization:VersionGrantUser"] = VersionGrantTests.Credential(iam.Settings, "user");
        site.Settings["File:Authorization:FileQaSite"] = Credential(iam.Settings, "manager", "site", "File");
        site.Settings["File:Authorization:OnlineTarget"] = target;
        site.Settings["File:Authorization:OnlineClientId"] = clientId;
        site.Settings["File:Authorization:OnlineRoleId"] = onlineRole.ToString();
        var actions = new[] { "GrantService", "RevokeService", "Sources" };
        for (var n = 0; n < actions.Length; n++)
            iam.Settings["Authorization:MachineExecutors:manager:Operations:" + n] = "File.VersionGrant." + actions[n];
        foreach (var group in new[] { "GrantAdministrators", "ServiceGrantAdministrators" })
        {
            var path = "File:Authorization:" + group + ":0:";
            site.Settings[path + "RoleId"] = manager.ToString();
            site.Settings[path + "Scope"] = "global";
            site.Settings[path + "FileId"] = file.ToString();
            site.Settings[path + "VersionId"] = version.ToString();
            site.Settings[path + "VersionScope"] = "fixed";
            site.Settings[path + "Principal"] = "online";
            site.Settings[path + "Purposes:0"] = "qa";
        }
        const string all = "File:Authorization:ServiceGrantAdministrators:1:";
        site.Settings[all + "RoleId"] = manager.ToString();
        site.Settings[all + "Scope"] = "global";
        site.Settings[all + "FileId"] = file.ToString();
        site.Settings[all + "VersionScope"] = "wholeFile";
        site.Settings[all + "Principal"] = "online";
        site.Settings[all + "Purposes:0"] = "qa";
        await site.DeployAsync("r5");
        var root = $"/api/file/files/{file}";
        var prefix = root + $"/versions/{version}";
        var grants = root + "/delegate-grants";
        var userGrant = new { roleId = userRole, scope = "global", organizationId = (Guid?)null, purpose = "qa" };
        var callerGrant = new { principal = "online", versionScope = "fixed", versionId = version, roleId = onlineRole, purpose = "qa" };
        await SuccessAsync(await site.Gateway.PostAsJsonAsync(prefix + "/grants", userGrant));
        using var direct = site.Anonymous();
        direct.BaseAddress = new Uri("https://api.file.example.org/");
        var location = $"/internal/file/files/{file}/versions/{version}/qa/";
        async Task<(Guid Call, string Proof)> IssueAsync(string kind = "Content")
        {
            var id = Guid.NewGuid();
            var op = "FileRead." + kind;
            using var issued = await SendAsync(api, "delegations", issue, machine, userToken,
                request with { call = call with { callId = id }, target = entry with { api = op, operation = op } });
            await SuccessAsync(issued);
            return (id, Assert.Single(issued.Headers.GetValues("X-Nexus-Delegation-Proof")));
        }
        async Task<HttpResponseMessage> ReadAsync((Guid Call, string Proof) receipt, string kind = "content",
            string? path = null, string? bearer = null)
        {
            using var message = new HttpRequestMessage(kind == "check" ? HttpMethod.Post : HttpMethod.Get,
                (path ?? location) + kind + "?requireCurrent=false");
            message.Headers.Authorization = new("Bearer", bearer ?? machine);
            message.Headers.Add("X-Nexus-Call-Id", receipt.Call.ToString("D"));
            message.Headers.Add("X-Nexus-Upstream-Proof", receipt.Proof);
            return await direct.SendAsync(message);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await ReadAsync(await IssueAsync())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await site.Gateway.PostAsJsonAsync(grants, callerGrant with { roleId = userRole })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await site.Gateway.PostAsJsonAsync(grants, callerGrant with { versionId = prior })).StatusCode);
        await SuccessAsync(await site.Gateway.PostAsJsonAsync(grants, callerGrant));
        await SuccessAsync(await site.Gateway.PostAsJsonAsync(grants, callerGrant));
        using var check = await ReadAsync(await IssueAsync("Check"), "check");
        Assert.Equal(HttpStatusCode.NoContent, check.StatusCode);
        Assert.Empty(await check.Content.ReadAsByteArrayAsync());
        using var metadata = await ReadAsync(await IssueAsync("Metadata"), "metadata");
        await SuccessAsync(metadata);
        var details = await metadata.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(5, details.EnumerateObject().Count());
        Assert.Equal(version, details.GetProperty("versionId").GetGuid());
        Assert.Equal(3, details.GetProperty("version").GetInt32());
        Assert.DoesNotContain("manual 2", details.ToString());
        using var content = await ReadAsync(await IssueAsync());
        await SuccessAsync(content);
        Assert.Equal("manual 2", await content.Content.ReadAsStringAsync());
        Assert.Null(content.Content.Headers.ContentDisposition);
        Assert.True(content.Headers.CacheControl?.NoStore);

        if (Environment.GetEnvironmentVariable("NEXUS_NODE_FILE_ACCESS") == "1")
        {
            using var authority = iam.Api();
            authority.BaseAddress = new Uri("https://iam.example.org/");
            var result = await NodeFileAccess.CallAsync(authority, "onlineContent",
                new { file = "https://api.file.example.org/", credential = issue, sourceRevision = "r1", targetRevision = "r5" },
                new { machine, userToken, version = new { fileId = file, versionId = version } }, file: direct);
            Assert.Equal("manual 2", result.GetProperty("content").GetString());
            var events = await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
            var chain = result.GetProperty("chainId").GetString();
            var hops = events!.Where(row => row.GetProperty("action").GetString() == "DelegatedCallAllowed")
                .Select(row => JsonSerializer.Deserialize<JsonElement>(row.GetProperty("after").GetString()!))
                .Where(row => row.GetProperty("chainId").GetString() == chain).ToArray();
            Assert.Equal(2, hops.Select(h => h.GetProperty("decisionId").GetString()).Distinct().Count());
            Assert.All(hops, h => Assert.Equal("FileRead.Content", h.GetProperty("operation").GetString()));
            Assert.All(events!.Where(row => row.TryGetProperty("after", out var after) &&
                after.GetString()!.Contains(chain!, StringComparison.Ordinal)), row => Assert.Equal(actor, row.GetProperty("actor").GetGuid()));
            var json = JsonSerializer.Serialize(events);
            foreach (var sensitive in new[] { userToken, machine, proof, "manual 2" })
                Assert.False(json.Contains(sensitive, StringComparison.Ordinal));
        }

        async Task DeniedAsync(Task<HttpResponseMessage> action)
        {
            using var denied = await action;
            Assert.False(denied.IsSuccessStatusCode);
            Assert.Null(denied.Content.Headers.ContentDisposition);
            Assert.Null(denied.Headers.Location);
            var message = await denied.Content.ReadAsStringAsync();
            Assert.DoesNotContain("manual", message);
            Assert.DoesNotContain("sample.txt", message);
        }

        var alternate = await RoleAsync("AnotherService", "File.Access");
        await AllowAsync(alternate, "File", features, true);
        var alternateSecret = await MachineIdentityTests.SecretAsync(await admin.PostAsJsonAsync("/api/iam/machines", new
        {
            name = "其他服务", clientId = "other-qa", kind = "service", application = "Assistant", enabled = true, roleIds = new[] { alternate }
        }));
        var another = await MachineIdentityTests.AccessTokenAsync(auth, "other-qa", alternateSecret, "File");
        await DeniedAsync(SendAsync(api, "delegations", issue, another, userToken,
            request with { call = call with { callId = Guid.NewGuid() } }));
        var sources = await site.Gateway.GetFromJsonAsync<JsonElement>(prefix + "/grant-sources");
        Assert.Contains("GrantServiceFixed", sources.GetProperty("allowedActions").ToString());
        Assert.Contains("GrantServiceAll", sources.GetProperty("allowedActions").ToString());
        var caller = Assert.Single(sources.GetProperty("items").EnumerateArray(),
            row => row.GetProperty("principal").GetString() == "online");
        Assert.True(caller.GetProperty("canRevoke").GetBoolean());
        var grantPath = grants + "/" + caller.GetProperty("grantId").GetGuid();
        var losingGrant = await IssueAsync();
        await SuccessAsync(await site.Gateway.DeleteAsync(grantPath));
        Assert.Equal(HttpStatusCode.NotFound, (await ReadAsync(losingGrant)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ReadAsync(await IssueAsync())).StatusCode);
        await SuccessAsync(await site.Gateway.PostAsJsonAsync(grants,
            new { principal = "online", versionScope = "wholeFile", roleId = onlineRole, purpose = "qa" }));
        await SuccessAsync(await ReadAsync(await IssueAsync()));
        var allSources = await site.Gateway.GetFromJsonAsync<JsonElement>(prefix + "/grant-sources");
        var whole = Assert.Single(allSources.GetProperty("items").EnumerateArray(),
            row => row.GetProperty("principal").GetString() == "online");
        Assert.Equal("wholeFile", whole.GetProperty("versionScope").GetString());
        await SuccessAsync(await site.Gateway.DeleteAsync(grants + "/" + whole.GetProperty("grantId").GetGuid()));
        await SuccessAsync(await site.Gateway.PostAsJsonAsync(grants, callerGrant));
        var fixedSources = await site.Gateway.GetFromJsonAsync<JsonElement>(prefix + "/grant-sources");
        var restored = Assert.Single(fixedSources.GetProperty("items").EnumerateArray(),
            row => row.GetProperty("principal").GetString() == "online");
        Assert.NotEqual(caller.GetProperty("grantId").GetGuid(), restored.GetProperty("grantId").GetGuid());
        var userGrantId = Assert.Single(sources.GetProperty("items").EnumerateArray(),
            row => row.GetProperty("principal").GetString() == "user").GetProperty("grantId").GetGuid();
        losingGrant = await IssueAsync();
        await SuccessAsync(await site.Gateway.DeleteAsync(prefix + "/grants/" + userGrantId));
        Assert.Equal(HttpStatusCode.NotFound, (await ReadAsync(losingGrant)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ReadAsync(await IssueAsync())).StatusCode);
        await SuccessAsync(await site.Gateway.PostAsJsonAsync(prefix + "/grants", userGrant));

        site.DamageDecision = reply =>
        {
            var assignment = reply["subject"]!["assignments"]![0]!;
            assignment["organizationId"] = Guid.NewGuid();
            assignment["source"] = "assignment";
            assignment["boundary"] = "organization";
        };
        Assert.Equal(HttpStatusCode.NotFound, (await ReadAsync(await IssueAsync())).StatusCode);
        site.DamageDecision = null;
        var substituted = await IssueAsync();
        await DeniedAsync(ReadAsync(substituted, bearer: another));
        await DeniedAsync(site.Gateway.GetAsync(location + "content?requireCurrent=false"));
        await DeniedAsync(ReadAsync(substituted, "metadata"));
        await DeniedAsync(ReadAsync(substituted, path: location.Replace(file.ToString(), Guid.NewGuid().ToString())));
        await DeniedAsync(ReadAsync(substituted, path: location.Replace(version.ToString(), prior.ToString())));
        await DeniedAsync(ReadAsync(substituted, bearer: userToken));
        await DeniedAsync(ReadAsync(substituted, bearer: await MachineIdentityTests.AccessTokenAsync(auth, clientId, secret, "File")));
        await DeniedAsync(ReadAsync((Guid.NewGuid(), substituted.Proof)));
        direct.DefaultRequestHeaders.Add("X-Nexus-User", actor.ToString());
        await DeniedAsync(ReadAsync(substituted));
        direct.DefaultRequestHeaders.Remove("X-Nexus-User");
        await SuccessAsync(await ReadAsync(substituted));
        await DeniedAsync(ReadAsync(substituted));
        var nextCall = call with { callId = Guid.NewGuid() };
        foreach (var mismatch in new[]
        {
            request with { call = nextCall, source = source with { application = "File" } },
            request with { call = nextCall, target = entry with { application = "Assistant" } },
            request with { call = nextCall with { purpose = "download" } }
        }) await DeniedAsync(SendAsync(api, "delegations", issue, machine, userToken, mismatch));

        var keys = new EphemeralDataProtectionProvider();
        using var first = await iam.ReplicaAsync(api, services => services.AddSingleton<IDataProtectionProvider>(keys));
        using var second = await iam.ReplicaAsync(api, services => services.AddSingleton<IDataProtectionProvider>(keys));
        var across = call with { callId = Guid.NewGuid() };
        var transfer = await SendAsync(first, "delegations", issue, machine, userToken, request with { call = across });
        await SuccessAsync(transfer);
        await SuccessAsync(await SendAsync(second, "decisions", target, machine,
            Assert.Single(transfer.Headers.GetValues("X-Nexus-Delegation-Proof")), decision with { call = across }));
        var concurrent = request with { call = nextCall };
        var signed = await SendAsync(first, "delegations", issue, machine, userToken, concurrent);
        await SuccessAsync(signed);
        var oneTime = Assert.Single(signed.Headers.GetValues("X-Nexus-Delegation-Proof"));
        var both = await Task.WhenAll(new[] { first, second }.Select(instance =>
            SendAsync(instance, "decisions", target, machine, oneTime, decision with { call = nextCall })));
        Assert.Single(both, item => item.IsSuccessStatusCode);

        foreach (var damage in new Action<JsonNode>[]
        {
            r => r["service"]!["subjectId"] = Guid.NewGuid(),
            r => r["service"]!["assignments"]![0]!["roleId"] = userRole,
            r => r["subject"]!["assignments"]![0]!["mandatory"]!["type"] = "unknown",
            r => r["subject"]!["assignments"]![0]!["fields"]!.AsObject().Remove("content"),
            r => r["call"]!["versionId"] = prior,
            _ => throw new HttpRequestException("IAM unavailable")
        })
        {
            site.DamageDecision = damage;
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await ReadAsync(await IssueAsync())).StatusCode);
        }
        site.DamageDecision = null;
        await SuccessAsync(await ReadAsync(await IssueAsync()));

        foreach (var role in new[] { onlineRole, userRole })
        {
            var pending = await IssueAsync();
            await AllowAsync(role, "File", ["QaCheck"], role == onlineRole);
            await DeniedAsync(ReadAsync(pending));
            await DeniedAsync(SendAsync(api, "delegations", issue, machine, userToken,
                request with { call = call with { callId = Guid.NewGuid() } }));
            await AllowAsync(role, "File", role == onlineRole ? features : [.. features, "VersionQa"], role == onlineRole);
            await DeniedAsync(ReadAsync(pending));
            await SuccessAsync(await ReadAsync(await IssueAsync()));
        }
        var beforeLogout = await IssueAsync();
        using var logout = new HttpRequestMessage(HttpMethod.Post, "/auth/session?application=Assistant");
        logout.Headers.Authorization = user.DefaultRequestHeaders.Authorization;
        logout.Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["action"] = "logout" });
        await SuccessAsync(await auth.SendAsync(logout));
        await DeniedAsync(ReadAsync(beforeLogout));
        await DeniedAsync(SendAsync(api, "delegations", issue, machine, userToken,
            request with { call = call with { callId = Guid.NewGuid() } }));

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
            var writes = data.GetProperty("writeOptions").EnumerateArray().Select(x => x.GetString()!)
                .Where(x => scopes.Keys.Any(k => x.StartsWith(k + "/", StringComparison.Ordinal))).ToArray();
            await SuccessAsync(await admin.PutAsJsonAsync(path, new
            {
                revision = data.GetProperty("revision"), features = enabled, scopes, reads, writes,
                machineSubjects = service ? new[] { "service" } : Array.Empty<string>()
            }));
        }
    }

    internal static async Task SuccessAsync(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
            Assert.Fail(response.StatusCode + " " + await response.Content.ReadAsStringAsync());
    }

    internal static string Credential(IConfiguration config, string name, string profile, string application)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var prefix = $"Authorization:MachineExecutors:{name}:";
        config[prefix + "Application"] = application;
        config[prefix + "Stage"] = "service";
        config[prefix + "FileQaProfile"] = profile;
        config[prefix + "Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        return token;
    }

    internal static async Task<HttpResponseMessage> SendAsync(HttpClient api, string endpoint, string executor,
        string machine, string upstream, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://iam.example.org/authorization/v1/file-qa-" + endpoint);
        request.Headers.Authorization = new("Bearer", executor);
        request.Headers.Add("X-Nexus-Subject-Proof", machine);
        request.Headers.Add("X-Nexus-Upstream-Proof", upstream);
        request.Content = JsonContent.Create(body);
        return await api.SendAsync(request);
    }
}
