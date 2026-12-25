using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Authorization;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Manifests;
using static Nexus.Iam.IntegrationTests.Machines.MachineIdentityTests;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Machines;

public sealed class DelegatedCallTests : IAsyncLifetime
{
    private readonly AdminFixture fixture = new AdminFixture();
    private readonly Guid report = Guid.NewGuid();
    private readonly Guid other = Guid.NewGuid();
    private HttpClient admin = null!;
    private HttpClient iam = null!;
    private HttpClient user = null!;
    private HttpClient file = null!;
    private WebApplication target = null!;
    private Guid reader;
    private Guid actor;
    private Guid service;
    private string machine = null!;
    private string independent = null!;
    private DelegatedRead quality = null!;

    public DelegatedCallTests()
    {
    }

    [Fact]
    public async Task A_report_reader_downloads_only_their_attachment_and_cannot_enter_File()
    {
        Assert.Equal("质量合格", await (await DownloadAsync(report)).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await DownloadAsync(other)).StatusCode);

        using var auth = fixture.Auth();
        var denied = await Assert.ThrowsAsync<HttpRequestException>(() => fixture.LoginSessionAsync(auth, "reader",
            clientId: "file-web", callback: "https://file.example.org/bff/callback"));
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task Revoking_any_grant_between_hops_prevents_access_even_with_a_valid_machine_token()
    {
        var proof = await IssueAsync(report);
        await PermitAsync(admin, reader, "IAM");
        Assert.Equal(HttpStatusCode.Forbidden, (await ReceiveAsync(report, proof)).StatusCode);
        Assert.Equal(403, await Nexus.HttpClients.Authorization.MachineAuthorization.AuthorizeAsync(iam, independent,
            machine, "File", "Attachment.Download", "Attachment.Read", "r1", default));

        await PermitAsync(admin, reader, "IAM", "Report.View");
        proof = await IssueAsync(report);
        await ScopeAsync(service, null);
        Assert.Equal(HttpStatusCode.Forbidden, (await ReceiveAsync(report, proof)).StatusCode);

        await ScopeAsync(service, "all");
        proof = await IssueAsync(report);
        await ScopeAsync(reader, null);
        Assert.Equal(HttpStatusCode.Forbidden, (await ReceiveAsync(report, proof)).StatusCode);

        await ScopeAsync(reader, "self");
        proof = await IssueAsync(report);
        fixture.Settings["Authorization:MachineExecutors:quality:Delegation"] = null;
        Assert.Equal(HttpStatusCode.Forbidden, (await ReceiveAsync(report, proof)).StatusCode);
    }

    [Fact]
    public async Task Proof_requires_the_exact_upstream_target_and_purpose_and_audits_both_identities()
    {
        var proof = await IssueAsync(report);
        file.DefaultRequestHeaders.Add("X-Nexus-User", actor.ToString("D"));
        file.DefaultRequestHeaders.Add("X-Nexus-Caller", "quality-service");
        file.DefaultRequestHeaders.Add("X-Nexus-Subject-Proof", user.DefaultRequestHeaders.Authorization!.Parameter!);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ReceiveAsync(report, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ReceiveAsync(report, actor.ToString("D"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ReceiveAsync(report, user.DefaultRequestHeaders.Authorization!.Parameter)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ReceiveAsync(other, proof)).StatusCode);
        const string binding = "Authorization:Delegations:reports:";
        fixture.Settings[binding + "Purpose"] = "Export";
        Assert.Equal(HttpStatusCode.Unauthorized, (await ReceiveAsync(report, proof)).StatusCode);
        fixture.Settings[binding + "Purpose"] = "Report";
        fixture.Settings[binding + "Target"] = "other";
        Assert.Equal(HttpStatusCode.Forbidden, (await ReceiveAsync(report, proof)).StatusCode);
        fixture.Settings[binding + "Target"] = "attachments";
        Assert.Equal(HttpStatusCode.OK, (await ReceiveAsync(report, proof)).StatusCode);
        await ScopeAsync(reader, null);
        Assert.Equal(HttpStatusCode.Forbidden, (await ReceiveAsync(report, proof)).StatusCode);

        var machineId = Assert.Single((await admin.GetFromJsonAsync<JsonElement>("/api/iam/machines"))
            .GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();
        var events = await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        var hops = events!.Where(e => e.GetProperty("action").GetString() is "DelegatedCallAllowed" or "DelegatedCallDenied")
            .ToArray();
        Assert.Equal(3, hops.Length);
        var details = hops.Select(e =>
        {
            Assert.Equal(actor.ToString("D"), e.GetProperty("actor").GetString());
            Assert.Equal("Attachment.Download", e.GetProperty("target").GetString());
            var detail = JsonSerializer.Deserialize<JsonElement>(e.GetProperty("after").GetString()!);
            Assert.Equal(machineId, detail.GetProperty("machine").GetGuid());
            Assert.Equal("quality-service", detail.GetProperty("clientId").GetString());
            return detail;
        }).ToArray();
        Assert.Single(details.Select(d => d.GetProperty("chainId").GetString()).Distinct());
        Assert.Equal(3, details.Select(d => d.GetProperty("decisionId").GetString()).Distinct().Count());
        Assert.Single(hops, e => e.GetProperty("result").GetString() == "拒绝");
        var json = JsonSerializer.Serialize(events);
        foreach (var value in new[] { proof, machine, user.DefaultRequestHeaders.Authorization!.Parameter!, "质量合格" })
            Assert.DoesNotContain(value, json);
    }

    [Fact]
    public async Task An_unsupported_mandatory_policy_cannot_be_bypassed_at_the_target()
    {
        const string role = "报告强制策略管理";
        (await admin.PostAsJsonAsync("/api/iam/roles", new
        {
            name = role, permissions = new[] { "IAM.Access", "IAM.MandatoryPolicies" }
        })).EnsureSuccessStatusCode();
        const string userName = "reports-operator";
        var password = "New!" + Guid.NewGuid();
        (await admin.PostAsJsonAsync("/api/iam/users", new { userName, name = role, password })).EnsureSuccessStatusCode();
        var id = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=" + userName))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        (await admin.PutAsJsonAsync($"/api/iam/users/{id}/roles", new { roles = new[] { role } }))
            .EnsureSuccessStatusCode();
        using var policyAdmin = (await fixture.LoginAsync(userName, password)).Api;
        var proof = await IssueAsync(report);
        const string endpoint = "/api/iam/applications/File/modules/Attachments/mandatory-policies/Attachment";
        (await policyAdmin.PutAsJsonAsync(endpoint, new
        {
            version = 0, executor = "Clearance", companyId = Guid.NewGuid(), maximumLevel = 1
        })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await ReceiveAsync(report, proof)).StatusCode);
    }

    private Task<string> IssueAsync(Guid id) =>
        quality.IssueAsync(id, user.DefaultRequestHeaders.Authorization!.Parameter!, machine, default);

    private async Task<HttpResponseMessage> DownloadAsync(Guid id) =>
        await ReceiveAsync(id, await IssueAsync(id));

    private async Task<HttpResponseMessage> ReceiveAsync(Guid id, string? proof)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/reports/" + id);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", machine);
        if (proof != null) request.Headers.Add("X-Nexus-Upstream-Proof", proof);
        return await file.SendAsync(request);
    }

    private string Executor(string key)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var prefix = $"Authorization:MachineExecutors:{key}:";
        fixture.Settings[prefix + "Application"] = "File";
        fixture.Settings[prefix + "Stage"] = "service";
        fixture.Settings[prefix + "Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        fixture.Settings[prefix + "Delegation"] = "reports";
        return token;
    }

    public async Task InitializeAsync()
    {
        independent = Executor("independent");
        fixture.Settings["Authorization:MachineExecutors:independent:Delegation"] = null;
        var source = Executor("quality");
        var destination = Executor("attachments");
        const string binding = "Authorization:Delegations:reports:";
        fixture.Settings[binding + "Source"] = "quality";
        fixture.Settings[binding + "Target"] = "attachments";
        fixture.Settings[binding + "ClientId"] = "quality-service";
        fixture.Settings[binding + "SourceApplication"] = "IAM";
        fixture.Settings[binding + "SourceApi"] = "Quality.Download";
        fixture.Settings[binding + "SourceOperation"] = "Quality.Read";
        fixture.Settings[binding + "SourceRevision"] = "r1";
        fixture.Settings[binding + "Api"] = "Attachment.Download";
        fixture.Settings[binding + "Operation"] = "Attachment.Read";
        fixture.Settings[binding + "Resource"] = "Attachment";
        fixture.Settings[binding + "Purpose"] = "Report";
        await fixture.StartAsync(configureApi: services => services.AddSingleton(
            new MandatoryExecutor("File", "Attachments", "Attachment", "Clearance", ["Read"], (_, level) => level >= 0)));
        iam = fixture.Api();
        iam.BaseAddress = new Uri("https://iam.example.org/");
        admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        user = (await fixture.LoginAsync()).Api;
        actor = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=reader"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        await PublishAsync("IAM", "Quality", """
            {"schemaVersion":"1.0","moduleVersion":"1.0.0","baseRevision":"0",
             "features":[{"code":"Report.View","name":"查看质检报告"}],"resources":[],
             "apis":[{"code":"Quality.Download","name":"下载质检报告","operation":"Quality.Read",
               "entryKind":"internal","mode":"feature","subjects":["user"],"enabled":true,"uses":[],
               "linkedFeatures":"Report.View","routes":[]}]}
            """);
        await PublishAsync("File", "Attachments", """
            {"schemaVersion":"1.0","moduleVersion":"1.0.0","baseRevision":"0",
             "executors":["Clearance"],
             "features":[{"code":"Attachment.View","name":"查看报告附件"}],
             "resources":[{"code":"Attachment","name":"附件","classification":"controlled",
               "fields":[{"code":"id","type":"id","classification":"protected"},
                 {"code":"owner","type":"id","classification":"protected"},
                 {"code":"content","type":"string","classification":"ordinary"}]}],
             "apis":[{"code":"Attachment.Download","name":"下载附件","operation":"Attachment.Read",
               "entryKind":"internal","mode":"delegated","subjects":["user","service"],"enabled":true,
               "uses":[{"resource":"Attachment","purpose":"Report","action":"Read",
                 "contributingFeatures":["Attachment.View"],"fieldCeiling":{"content":{"read":"plain","permissions":[]}}}],
               "linkedFeatures":"Attachment.View","routes":[]}]}
            """);
        reader = await ReaderAsync(admin);
        await PermitAsync(admin, reader, "IAM", "Report.View");
        (await admin.PostAsJsonAsync("/api/iam/roles", new { name = "Reports", permissions = new[] { "File.Access" } }))
            .EnsureSuccessStatusCode();
        service = (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/roles"))!
            .Single(r => r.GetProperty("name").GetString() == "Reports").GetProperty("id").GetGuid();
        await ScopeAsync(reader, "self");
        await ScopeAsync(service, "all");
        var secret = await SecretAsync(await admin.PostAsJsonAsync("/api/iam/machines", new
        {
            name = "质检服务", clientId = "quality-service", kind = "service", application = "IAM", enabled = true,
            roleIds = new[] { service }
        }));
        using var auth = fixture.Auth();
        machine = await AccessTokenAsync(auth, "quality-service", secret, "File");
        DelegatedRead For(string credential) => new DelegatedRead(iam, credential, "File", "Attachment.Download",
            "Attachment.Read", "r1", "Attachment", "Report", "content");
        quality = For(source);
        var attachments = For(destination);
        var records = new[] { new { Id = report, Owner = actor, Content = "质量合格" },
            new { Id = other, Owner = Guid.NewGuid(), Content = "其他用户附件" } };
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        target = builder.Build();
        target.MapGet("/reports/{id:guid}", async (Guid id, HttpContext context) =>
        {
            var headers = context.Request.Headers;
            if (!AuthenticationHeaderValue.TryParse(headers.Authorization, out var token) ||
                token.Scheme != "Bearer" || token.Parameter == null) return Results.Unauthorized();
            try
            {
                var grant = await attachments.AuthorizeAsync(id, headers["X-Nexus-Upstream-Proof"].ToString(),
                    token.Parameter, context.RequestAborted);
                var data = records.SingleOrDefault(row => grant.Allows(row.Id, row.Owner));
                return data == null ? Results.NotFound() : Results.Text(data.Content);
            }
            catch (HttpRequestException error)
            {
                return Results.StatusCode((int)(error.StatusCode ?? HttpStatusCode.ServiceUnavailable));
            }
        });
        await target.StartAsync();
        file = target.GetTestClient();
    }

    private async Task ScopeAsync(Guid role, string? scope)
    {
        var path = $"/api/iam/roles/{role}/features/File";
        var revision = (await admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("revision").GetString();
        var scopes = new Dictionary<string, string>();
        if (scope != null) scopes.Add("Attachment.View/Attachment.Read/Attachment/Read/Report", scope);
        (await admin.PutAsJsonAsync(path, new
        {
            revision, features = new[] { "Attachment.View" }, scopes,
            machineSubjects = role == service ? new[] { "service" } : Array.Empty<string>()
        })).EnsureSuccessStatusCode();
    }

    private async Task PublishAsync(string application, string module, string body)
    {
        using var publisher = ManifestTests.Publisher(fixture, module, module, application);
        (await publisher.PutAsJsonAsync($"/authorization/v1/applications/{application}/modules/{module}/manifest",
            JsonSerializer.Deserialize<JsonElement>(body))).EnsureSuccessStatusCode();
    }

    public async Task DisposeAsync()
    {
        file?.Dispose();
        if (target != null) await target.DisposeAsync();
        admin?.Dispose();
        iam?.Dispose();
        user?.Dispose();
        await fixture.DisposeAsync();
    }
}
