using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.TestBase.Logging;
using Xunit;
using static Nexus.Iam.IntegrationTests.Gateway.OnlineDelegationTests;

namespace Nexus.Iam.IntegrationTests.Gateway;

internal sealed class SameVersionReads
{
    private readonly HttpClient authority;
    private readonly HttpClient fileApi;
    private readonly Guid file;
    private readonly Guid version;
    private readonly string onlineIssue;
    private readonly string liveToken;
    private readonly string indexToken;
    private readonly CapturedLogs log;

    internal SameVersionReads(HttpClient authority, HttpClient fileApi, Guid file, Guid version,
        string onlineIssue, string liveToken, string indexToken, CapturedLogs log)
    {
        this.authority = authority;
        this.fileApi = fileApi;
        this.file = file;
        this.version = version;
        this.onlineIssue = onlineIssue;
        this.liveToken = liveToken;
        this.indexToken = indexToken;
        this.log = log;
    }

    internal async Task OnlineReadAsync(string login, int expected, string? replacement = null)
    {
        var source = new { application = "Assistant", api = "FileQa.DelegateQa", operation = "FileQa.DelegateQa", revision = "r3" };
        var entry = new { application = "File", api = "FileRead.Content", operation = "FileRead.Content", revision = "r5" };
        var call = new { callId = Guid.NewGuid(), purpose = "qa", fileId = file, versionId = version, requireCurrent = false };
        using var issued = await SendAsync(authority, "delegations", onlineIssue, liveToken, login,
            new { schemaVersion = "1.0", mode = "delegated", source, target = entry, call });
        await SuccessAsync(issued);
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"/internal/file/files/{file}/versions/{version}/qa/content?requireCurrent=false");
        request.Headers.Authorization = new("Bearer", replacement ?? liveToken);
        request.Headers.Add("X-Nexus-Call-Id", call.callId.ToString());
        request.Headers.Add("X-Nexus-Upstream-Proof", issued.Headers.GetValues("X-Nexus-Delegation-Proof").Single());
        using var reply = await fileApi.SendAsync(request);
        if (expected == 200)
            Assert.Equal("manual 2", await reply.EnsureSuccessStatusCode().Content.ReadAsStringAsync());
        else
        {
            await IndexReadTests.ClosedAsync(reply, expected);
            CheckDeniedCall(log, call.callId, expected);
        }
    }

    internal async Task IndexReadAsync(HttpClient client, int expected, string? replacement = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/file/files/{file}/versions/{version}/index/content");
        request.Headers.Authorization = new("Bearer", replacement ?? indexToken);
        using var reply = await client.SendAsync(request);
        if (expected == 200)
            Assert.Equal("manual 2", await reply.EnsureSuccessStatusCode().Content.ReadAsStringAsync());
        else await IndexReadTests.ClosedAsync(reply, expected);
    }

    internal async Task RejectJobAsync(FileJobNode node, JsonElement pending, int status)
    {
        var before = node.Reads;
        node.CheckRead = response => IndexReadTests.ClosedAsync(response, status);
        var failed = await node.CommandAsync("run", pending);
        node.CheckRead = null;
        if (status == 503) Assert.Equal("unavailable", failed.GetString());
        else Assert.False(failed.GetBoolean());
        Assert.Equal(before + 1, node.Reads);
        CheckDeniedCall(log, node.Calls.Last(), status);
    }

    private static void CheckDeniedCall(CapturedLogs log, Guid callId, int status)
    {
        var code = status switch { 401 => "Subject", 404 => "NotFound", 503 => "Unavailable", _ => throw new ArgumentException() };
        var denied = Assert.Single(log.Records, row => row.Any(x => x.Key == "CallId" && Equals(x.Value, callId)) &&
            row.Any(x => x.Key == "Operation" && Equals(x.Value, "FileRead.Content")));
        Assert.Contains(denied, x => x.Key == "Code" && Equals(x.Value, code));
        if (status == 404)
            Assert.Contains(denied, x => x.Key == "DecisionId" && !string.IsNullOrWhiteSpace(x.Value?.ToString()));
    }

    internal async Task CheckAccessAuditAsync(HttpClient admin, Dictionary<string, Guid> grants,
        Guid actor, Guid taskCall, Guid onlineCall)
    {
        var machines = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/machines"))
            .GetProperty("items").EnumerateArray().ToDictionary(row => row.GetProperty("clientId").GetString()!,
                row => row.GetProperty("id").GetGuid());
        var audit = (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit"))!;
        var reads = log.Records.Where(row => row.Any(x => x.Key == "FileId" && Equals(x.Value, file)) &&
            row.Any(x => x.Key == "VersionId" && Equals(x.Value, version)))
            .Select(row => row.ToDictionary(x => x.Key, x => x.Value)).ToArray();
        foreach (var (callId, clientId, source) in new[]
        {
            (onlineCall, "online-reader", "FileQa.DelegateQa"), (taskCall, "worker-qa", "FileQa.Run")
        })
        {
            var read = Assert.Single(reads, row => Equals(row.GetValueOrDefault("CallId"), callId));
            Assert.Equal(actor, read["Actor"]);
            Assert.Equal(machines[clientId], read["Machine"]);
            Assert.Equal("FileRead.Content", read["Operation"]);
            var principal = callId == taskCall ? "worker" : "online";
            Assert.Equal(new[] { grants["user"], grants[principal] }.Order(),
                ((string)read["GrantIds"]!).Split(',').Select(Guid.Parse).Order());
            var events = await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit?decisionId=" + read["DecisionId"]);
            var hops = events!.Where(e => e.GetProperty("action").GetString() == "DelegatedCallAllowed" &&
                e.GetProperty("actor").GetGuid() == actor)
                .Select(e => JsonSerializer.Deserialize<JsonElement>(e.GetProperty("after").GetString()!))
                .Where(e => Equals(e.GetProperty("chainId").GetString(), read["ChainId"])).ToArray();
            Assert.Equal(2, hops.Select(h => h.GetProperty("decisionId").GetString()).Distinct().Count());
            Assert.Contains(hops, h => Equals(h.GetProperty("decisionId").GetString(), read["DecisionId"]));
            Assert.All(hops, hop =>
            {
                Assert.Equal(source, hop.GetProperty("sourceApi").GetString());
                Assert.Equal(clientId, hop.GetProperty("clientId").GetString());
                Assert.Equal("qa", hop.GetProperty("purpose").GetString());
                Assert.Equal("FileRead.Content", hop.GetProperty("operation").GetString());
            });
        }
        var machine = machines["version-index"];
        var index = Assert.Single(reads, row => Equals(row.GetValueOrDefault("Operation"), "FileRead.IndexContent") &&
            row.ContainsKey("GrantId"));
        Assert.Equal(machine, index["Actor"]);
        Assert.Equal(grants["index"], index["GrantId"]);
        Assert.Contains(audit, e => e.GetProperty("action").GetString() == "MachineAllowed" &&
            e.GetProperty("actor").GetString() == $"machine:{machine:D}" &&
            e.GetProperty("target").GetString() == "FileRead.IndexContent" &&
            e.GetProperty("after").GetString()!.Contains((string)index["DecisionId"]!, StringComparison.Ordinal));
    }
}
