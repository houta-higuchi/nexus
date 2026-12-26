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

    private static string Credential(IConfiguration config, string mode)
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

    private static async Task PublishAsync(AdminFixture iam, string baseline)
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

    private static async Task PermitAsync(HttpClient admin, Guid role, string[] features,
        string range = "all", bool machine = false)
    {
        var path = $"/api/iam/roles/{role}/features/File";
        var current = await admin.GetFromJsonAsync<JsonElement>(path);
        var scopes = current.GetProperty("contributions").EnumerateObject()
            .Where(p => features.Contains(p.Value.GetString())).ToDictionary(p => p.Name, _ => range);
        var reads = current.GetProperty("readOptions").EnumerateObject()
            .Where(p => scopes.Keys.Any(k => p.Name.StartsWith(k + "/", StringComparison.Ordinal)))
            .ToDictionary(p => p.Name, _ => "plain");
        (await admin.PutAsJsonAsync(path, new
        {
            revision = current.GetProperty("revision"), features, scopes, reads,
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
}
