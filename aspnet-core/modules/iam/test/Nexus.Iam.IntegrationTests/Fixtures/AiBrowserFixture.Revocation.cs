using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;
using Nexus.TestBase.Logging;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal sealed partial class AiBrowserFixture
{
    private bool verifyRevocation;

    public async Task StartRevocationAsync(CapturedLogs log)
    {
        verifyRevocation = true;
        await StartWaitAsync();
        CaptureFileAudit(log);
    }

    private async Task<Guid> CreateGuideReaderAsync()
    {
        var role = await RoleAsync("GuideReader", "File.Access");
        await PermitAsync(role, "File", ["SelectCurrent", "LaunchAssistant", "VersionQa", "QaMetadata", "QaCheck", "QaContent"]);
        var alice = (await AdminAsync("users?userName=alice")).GetProperty("items")[0].GetProperty("id");
        await AdminAsync($"users/{alice}/roles", "PUT", new { roles = new[] { "Member", "GuideReader" } });
        return role;
    }

    public void CaptureFileAudit(CapturedLogs log) =>
        fileApp.Services.GetRequiredService<ILoggerFactory>().AddProvider(log);

    public JsonElement[] WorkerCalls
    {
        get { return ReadLines("worker-calls").Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray(); }
    }

    public string[] RerankCalls { get { return ReadLines("rerank"); } }

    public Task AllowRerankAsync(bool enabled) => PermitAsync(member, "Assistant",
        enabled ? AssistantFeatures : AssistantFeatures.Except(["FileQa.Rerank"]).ToArray());

    public async Task VerifyRerankDecisionAsync(bool allowed)
    {
        var request = ReadLines("operations").Select(line => JsonSerializer.Deserialize<JsonElement>(line))
            .Last(row => row.GetProperty("operation").GetString() == "FileQa.Rerank");
        Assert.Equal(allowed ? 200 : 403, request.GetProperty("status").GetInt32());
        var requestId = request.GetProperty("requestId").GetString();
        Assert.False(string.IsNullOrEmpty(requestId));
        var audit = await AdminAsync("audit?requestId=" + requestId);
        Assert.Contains(audit.EnumerateArray(), row => row.GetProperty("requestId").GetString() == requestId &&
            row.GetProperty("action").GetString() == (allowed ? "ApiAllowed" : "ApiDenied") &&
            row.GetProperty("application").GetString() == "Assistant");
    }

    public async Task RestoreManualGrantAsync(IPage editor, string purpose)
    {
        var body = JsonSerializer.Serialize(new
        {
            roleId = member, scope = "global", organizationId = (Guid?)null, purpose, versionScope = "wholeFile"
        });
        var status = await editor.EvaluateAsync<int>("""
            async ([file, body]) => (await fetch('/api/file/files/' + file + '/grants', {
                method:'POST', headers:{'X-Nexus-CSRF':'1', 'Content-Type':'application/json'}, body
            })).status
            """, new[] { document.ToString(), body });
        Assert.Equal(204, status);
    }

    public async Task RevokeDuringWorkerAsync(string operation, JsonElement task, IPage editor, Guid version)
    {
        var action = "probe:" + operation;
        InjectModelFault("pause");
        var wake = WorkerAsync(action, new[] { task });
        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            while (!ExecutionSteps.Contains(action))
            {
                Assert.False(wake.IsCompleted, action + " " + string.Join(" ", ExecutionSteps.TakeLast(10)));
                await Task.Delay(100, deadline.Token);
            }
            await RevokeManualGrantAsync(editor, version, "qa");
        }
        finally
        {
            InjectModelFault("continue");
            await wake;
        }
    }

    public Task VerifyWorkerCheckAsync(CapturedLogs log, JsonElement task, bool allowed, Guid? actor = null) =>
        VerifyWorkerCallAsync(log, task, "FileRead.Check", allowed ? 204 : 404, actor: actor);

    public Task VerifyWorkerContentAsync(CapturedLogs log, JsonElement task, int count = 1, Guid? actor = null) =>
        VerifyWorkerCallAsync(log, task, "FileRead.Content", 200, count, actor);

    private async Task VerifyWorkerCallAsync(CapturedLogs log, JsonElement task, string operation, int status, int count = 1, Guid? actor = null)
    {
        var content = operation == "FileRead.Content";
        var calls = WorkerCalls.Where(row => row.GetProperty("taskId").GetGuid() == task.GetProperty("taskId").GetGuid());
        var matching = content ? calls.Where(row =>
            row.GetProperty("path").GetString()!.EndsWith("/qa/content", StringComparison.Ordinal)).ToArray() : [calls.Last()];
        Assert.Equal(count, matching.Length);
        Assert.Equal(count, matching.Select(row => row.GetProperty("callId").GetGuid()).Distinct().Count());
        foreach (var call in matching)
            await VerifyWorkerAuditAsync(log, operation, status, content, call, actor);
    }

    private async Task VerifyWorkerAuditAsync(CapturedLogs log, string operation, int status, bool content, JsonElement call, Guid? actor)
    {
        Assert.EndsWith(content ? "/qa/content" : "/qa/check", call.GetProperty("path").GetString());
        Assert.Equal(content ? "GET" : "POST", call.GetProperty("method").GetString());
        Assert.Equal(status, call.GetProperty("status").GetInt32());
        var id = call.GetProperty("callId").GetGuid();
        var file = Assert.Single(log.Records, row => row.Any(pair => pair.Key == "CallId" && Equals(pair.Value, id))
            && row.Any(pair => pair.Key == "Operation" && Equals(pair.Value, operation)));
        if (status < 300) Assert.Contains(file, pair => pair.Key == "GrantIds");
        else Assert.Contains(file, pair => pair.Key == "Code" && Equals(pair.Value, "NotFound"));
        var decision = Assert.Single(file, pair => pair.Key == "DecisionId").Value;
        Assert.NotNull(decision);
        var audit = await AdminAsync("audit?decisionId=" + decision);
        var delegated = audit.EnumerateArray().Where(e => e.GetProperty("action").GetString() == "DelegatedCallAllowed");
        if (actor.HasValue) Assert.All(delegated, row => Assert.Equal(actor.Value, row.GetProperty("actor").GetGuid()));
        var events = delegated
            .Select(e => JsonSerializer.Deserialize<JsonElement>(e.GetProperty("after").GetString()!))
            .ToArray();
        Assert.Equal(2, events.Select(e => e.GetProperty("decisionId").GetString()).Distinct().Count());
        Assert.Contains(events, e => Equals(e.GetProperty("decisionId").GetString(), decision));
        Assert.Single(events.Select(e => e.GetProperty("chainId").GetString()).Distinct());
        Assert.All(events, e =>
        {
            Assert.Equal("FileQa.Run", e.GetProperty("sourceApi").GetString());
            Assert.Equal("worker-qa", e.GetProperty("clientId").GetString());
            Assert.Equal(operation, e.GetProperty("operation").GetString());
            Assert.Equal("qa", e.GetProperty("purpose").GetString());
        });
    }

    public async Task<string> CheckedDirectAsync(string path, int expected, string? command = null)
    {
        using var client = new HttpClient(BrowserFixture.LocalHandler()) { BaseAddress = new Uri(service) };
        client.DefaultRequestHeaders.Authorization = proofs[path.Split('?')[0]];
        using var request = new HttpRequestMessage(command == null ? HttpMethod.Get : HttpMethod.Post, path);
        if (command != null) request.Content = new StringContent(command, System.Text.Encoding.UTF8, "application/json");
        if (path.EndsWith("/events", StringComparison.Ordinal)) request.Headers.Add("Last-Event-ID", "0");
        using var response = await client.SendAsync(request);
        Assert.Equal(expected, (int)response.StatusCode);
        Assert.Null(response.Headers.Location);
        Assert.Null(response.Content.Headers.ContentDisposition);
        var text = await response.Content.ReadAsStringAsync();
        if (expected >= 400)
        {
            Assert.DoesNotContain("://", text);
            Assert.All(JsonSerializer.Deserialize<JsonElement>(text).EnumerateObject(),
                field => Assert.Contains(field.Name, new[] { "code", "correlationId" }));
        }
        return text;
    }
}
