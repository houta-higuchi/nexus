using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Playwright;
using Nexus.File.IntegrationTests.Fixtures;
using Nexus.TestBase.Logging;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal sealed partial class AiBrowserFixture
{
    public const string TemperaturePath = "/api/ai/statistics/knowledge-bases/controlled-csv/temperature";
    private const string StatisticsConfig = "File:Authorization:Statistics:";
    private readonly string[] statisticsEntries =
        ["Statistics.Temperature", "Statistics.Resolve", "Statistics.Compute", "Statistics.Deliver"];
    private readonly string[] fileStatisticsEntries =
        ["FileStatistics.Freeze", "FileStatistics.Page", "FileStatistics.Input", "FileStatistics.Check"];
    private readonly Guid[] directories = [Guid.NewGuid(), Guid.NewGuid()];
    private readonly SortedDictionary<Guid, Guid> originals = new SortedDictionary<Guid, Guid>();
    private readonly FakeTimeProvider statisticsClock = new FakeTimeProvider(DateTimeOffset.UtcNow);
    private Guid replacement;
    private Guid incomplete;
    private int grantIndex;

    public async Task StartStatisticsAsync()
    {
        modelDirectory = Directory.CreateTempSubdirectory("statistics-");
        await StartScopeAsync(statisticsEntries, PrepareStatisticsAsync, statisticsClock);
        await using var author = await site.NewContextAsync();
        var page = await author.NewPageAsync();
        page.SetDefaultTimeout(60000);
        await page.GotoAsync(FileHome);
        await page.GetByLabel("用户名").FillAsync("editor");
        await page.Locator("#password").FillAsync(site.Password);
        var profile = await page.RunAndWaitForResponseAsync(
            () => page.Locator("#password").PressAsync("Enter"), FileHome + "bff/user");
        Assert.Equal(200, profile.Status);

        async Task<(Guid Id, Guid Version)> CsvAsync(string name, string rows)
        {
            var response = await page.EvaluateAsync<JsonElement>("""
                async ([name, rows]) => {
                    const body = new FormData();
                    body.append('file', new File(['设备,温度(℃)\n' + rows], name, {type:'text/csv'}));
                    const reply = await fetch('/api/file/files', {method:'POST', headers:{'X-Nexus-CSRF':'1'}, body});
                    return reply.ok ? reply.json() : {status:reply.status};
                }
                """, new[] { name, rows });
            Assert.True(response.TryGetProperty("fileId", out var id), "Upload " + response);
            return (id.GetGuid(), response.GetProperty("versionId").GetGuid());
        }
        var a = await CsvAsync("A.csv", "E001,76\nE001,75\nE002,90");
        var b = await CsvAsync("B.csv", "E001,80\nE001,74\nE003,86");
        originals.Add(a.Id, a.Version);
        originals.Add(b.Id, b.Version);
        foreach (var (id, version) in originals) GrantTemperature(id, version);
        var name = originals.Last().Key == a.Id ? "A.csv" : "B.csv";
        next = (await CsvAsync(name, "E001,76\nE001,84")).Id;
        incomplete = (await CsvAsync(name, "E001,80\nE001,")).Id;
        await VersionPublication.LinkDirectoriesAsync(fileApp.Services.CreateScope(), directories, originals.First().Key, originals.Last().Key);
    }

    private void GrantTemperature(Guid id, Guid version)
    {
        var settings = fileEnvironment!.Settings;
        foreach (var holder in new[] { member, onlineRole })
        {
            var prefix = $"{StatisticsConfig}Grants:{grantIndex++}:";
            settings[prefix + "RoleId"] = holder.ToString();
            settings[prefix + "Scope"] = "global";
            settings[prefix + "Purposes:0"] = "statistics";
            settings[prefix + "FileId"] = id.ToString();
            settings[prefix + "VersionId"] = version.ToString();
        }
    }

    private async Task<object> PrepareStatisticsAsync(Guid owner, string database)
    {
        member = owner;
        const string clientId = "statistics-online";
        await PublishAsync("FileStatistics", "r2", "file-statistics", fileStatisticsEntries);
        await PermitAsync(owner, "Assistant", statisticsEntries);
        await PermitAsync(owner, "File", fileStatisticsEntries);
        var publisher = await RoleAsync("CsvPublisher", "File.Access");
        await PermitAsync(publisher, "File", ["Workbench", "Upload"]);
        await AdminAsync("users", "POST", new { userName = "editor", name = "editor", password = site.Password });
        var editor = (await AdminAsync("users?userName=editor")).GetProperty("items")[0].GetProperty("id");
        await AdminAsync($"users/{editor}/roles", "PUT", new { roles = new[] { "CsvPublisher" } });
        onlineRole = await RoleAsync("StatisticsOnline", "File.Access");
        await PermitAsync(onlineRole, "File", fileStatisticsEntries, true);
        var secret = await MachineAsync(clientId, "Assistant", onlineRole);
        var settings = site.Settings;
        string Executor(string profile, string app, params string[] operations)
        {
            var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var prefix = $"Authorization:MachineExecutors:statistics-{profile}:";
            settings[prefix + "Application"] = app;
            settings[prefix + "Stage"] = "service";
            settings[prefix + "StatisticsProfile"] = profile;
            settings[prefix + "Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
            for (var i = 0; i < operations.Length; i++) settings[prefix + "Operations:" + i] = operations[i];
            return key;
        }
        const string binding = "Authorization:Statistics:Bindings:online:";
        settings[binding + "Source"] = "statistics-issue";
        settings[binding + "Target"] = "statistics-target";
        settings[binding + "ClientId"] = clientId;
        settings[binding + "RoleId"] = onlineRole.ToString();
        settings[binding + "SourceRevision"] = "r1";
        settings[binding + "TargetRevision"] = ScopeFileRevision;
        settings[binding + "LifetimeSeconds"] = "60";
        settings[binding + "Mode"] = "delegated";
        for (var i = 0; i < fileStatisticsEntries.Length; i++)
            settings[binding + "Operations:" + i] = fileStatisticsEntries[i];

        var file = fileEnvironment!.Settings.GetSection(StatisticsConfig.TrimEnd(':'));
        file["Revision"] = ScopeFileRevision;
        file["TenantId"] = Guid.NewGuid().ToString();
        file["Target"] = Executor("target", "File");
        file["OnlineClientId"] = clientId;
        file["OnlineRoleId"] = onlineRole.ToString();
        file["ScopeId"] = "temperature";
        file["SourceRevision"] = "v1";
        file["DirectoryIds:0"] = directories[0].ToString();
        file["DirectoryIds:1"] = directories[1].ToString();
        file["PageSize"] = "1";
        return new
        {
            actor = (await AdminAsync("users?userName=alice")).GetProperty("items")[0].GetProperty("id"),
            directory = modelDirectory!.FullName,
            config = new { authority = settings["IAM:Api"], issuer = settings["Issuer"], file = settings["File:Api"],
                sourceRevision = "r1", targetRevision = ScopeFileRevision },
            site = Executor("site", "Assistant", statisticsEntries),
            online = new { credential = Executor("issue", "Assistant"), clientId, secret },
            scope = new { scopeId = "temperature", sourceRevision = "v1", directoryIds = directories }
        };
    }

    public async Task PublishTemperatureAsync()
    {
        var id = originals.Last().Key;
        replacement = await VersionPublication.AppendAsync(fileApp.Services.CreateScope(), id, 1, next);
        GrantTemperature(id, replacement);
    }

    private JsonElement[] StatisticsEvents()
    {
        return ReadLines("events").Select(row => JsonSerializer.Deserialize<JsonElement>(row)).ToArray();
    }

    private static string Trace(IEnumerable<JsonElement> events) =>
        string.Join(" ", events.Select(e => (e.TryGetProperty("operation", out var op) ? op.GetString()
            : e.GetProperty("path").GetString()!.Split('/').Last()) + "/" + e.GetProperty("status")));

    public async Task<JsonElement> TemperatureAsync(IPage page, Func<Task>? during = null, string fault = "page",
        int expected = 200, string? body = null)
    {
        var directory = modelDirectory!.FullName;
        var paused = Path.Combine(directory, "paused");
        var resume = Path.Combine(directory, "resume");
        System.IO.File.Delete(paused);
        System.IO.File.Delete(resume);
        System.IO.File.Delete(Path.Combine(directory, "events"));
        InjectModelFault(during == null && fault == "page" ? "" : fault);
        if (DateTimeOffset.UtcNow > statisticsClock.GetUtcNow()) statisticsClock.SetUtcNow(DateTimeOffset.UtcNow);
        var request = page.EvaluateAsync<JsonElement>("""
            async ([path, body]) => {
                const response = await fetch(path, {method:'POST', headers:{'X-Nexus-CSRF':'1'}, body});
                return { status:response.status, cache:response.headers.get('cache-control'),
                    text:await response.text() };
            }
            """, new[] { TemperaturePath, body });
        if (during != null)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(150));
            while (!request.IsCompleted && !System.IO.File.Exists(paused))
                await Task.Delay(20, timeout.Token);
            if (System.IO.File.Exists(paused))
            {
                try { await during(); }
                finally { await System.IO.File.WriteAllTextAsync(resume, ""); }
            }
        }
        var response = await request;
        var events = StatisticsEvents();
        var status = response.GetProperty("status").GetInt32();
        Assert.True(status == expected, $"Expected {expected}, got {status}, calls {Trace(events)}");
        if (during != null) Assert.True(System.IO.File.Exists(paused), Trace(events));
        var content = response.GetProperty("text").GetString()!;
        if (status == 403 && events.Length == 0)
        {
            Assert.Empty(content);
            return default;
        }
        var result = JsonSerializer.Deserialize<JsonElement>(content);
        Assert.Contains("no-store", response.GetProperty("cache").GetString());
        if (status != 200)
        {
            Assert.Equal(new[] { "code", "correlationId" }, result.EnumerateObject().Select(x => x.Name).Order());
            Assert.False(string.IsNullOrEmpty(result.GetProperty("correlationId").GetString()));
        }
        return result;
    }

    public Guid AssertComplete(JsonElement result, bool updated)
    {
        Assert.Equal("complete", result.GetProperty("status").GetString());
        Assert.Equal("E001", result.GetProperty("device").GetString());
        Assert.Equal(4, result.GetProperty("observations").GetInt32());
        Assert.Equal(updated ? 3 : 2, result.GetProperty("observedExceeded").GetInt32());
        var coverage = JsonSerializer.SerializeToElement(new { matched = 3, duplicates = 1,
            total = 2, unique = 2, success = 2, failed = 0, excluded = 0, missing = 0, ratio = 1 });
        Assert.True(JsonElement.DeepEquals(coverage, result.GetProperty("coverage")), result.GetProperty("coverage").ToString());
        var calls = StatisticsEvents();
        var data = calls.Where(e => e.TryGetProperty("data", out _)).Select(e => e.GetProperty("data")).ToArray();
        Assert.Equal(3, data.Length);
        var id = data[0].GetProperty("id").GetGuid();
        var cutoff = data[0].GetProperty("cutoff").GetInt64();
        Assert.Equal(cutoff, result.GetProperty("cutoff").GetInt64());
        Assert.Equal(cutoff + 900000, data[0].GetProperty("expiresAt").GetInt64());
        Assert.Equal(2, data[0].GetProperty("total").GetInt32());
        var inputs = result.GetProperty("inputs");
        Assert.Equal(2, inputs.GetArrayLength());
        for (var i = 0; i < 2; i++)
        {
            var page = data[i + 1];
            Assert.Equal(id, page.GetProperty("id").GetGuid());
            Assert.Equal(i, page.GetProperty("offset").GetInt32());
            Assert.Equal(i == 1, page.GetProperty("end").GetBoolean());
            var item = Assert.Single(page.GetProperty("items").EnumerateArray());
            Assert.Equal(i == 0 ? 2 : 1, item.GetProperty("matches").GetInt32());
            var (file, original) = originals.ElementAt(i);
            var version = updated && i == 1 ? replacement : original;
            Assert.Equal(file, item.GetProperty("fileId").GetGuid());
            Assert.Equal(version, item.GetProperty("versionId").GetGuid());
            Assert.Equal(file, inputs[i].GetProperty("fileId").GetGuid());
            Assert.Equal(version, inputs[i].GetProperty("versionId").GetGuid());
            Assert.Equal("success", inputs[i].GetProperty("status").GetString());
            Assert.Single(calls, e => e.GetProperty("path").GetString() ==
                $"/internal/file/statistics-manifests/{id}/files/{file}/versions/{version}" &&
                e.GetProperty("status").GetInt32() == 200);
        }
        return id;
    }

    public async Task VerifyStatisticsAuditAsync(CapturedLogs log, bool denied = false)
    {
        var events = StatisticsEvents();
        var issue = events.First(e => e.TryGetProperty("chain", out _));
        var chain = issue.GetProperty("chain").GetString();
        var call = issue.GetProperty("call").GetGuid();
        var file = Assert.Single(log.Records, row => row.Any(pair => pair.Key == "CallId" && Equals(pair.Value, call))
            && row.Any(pair => pair.Key == "Operation" && Equals(pair.Value, "FileStatistics.Freeze")));
        Assert.Contains(file, pair => pair.Key == "Status" && Equals(pair.Value, denied ? 403 : 200));
        var decision = Assert.Single(file, pair => pair.Key == "DecisionId").Value;
        var audit = await AdminAsync(denied ? "audit" : "audit?decisionId=" + decision);
        var hops = audit.EnumerateArray().Where(e => e.GetProperty("action").GetString() is
                "DelegatedCallAllowed" or "DelegatedCallDenied")
            .Select(e => (Action: e.GetProperty("action").GetString(),
                Body: JsonSerializer.Deserialize<JsonElement>(e.GetProperty("after").GetString()!)))
            .Where(e => e.Body.GetProperty("chainId").GetString() == chain).ToArray();
        Assert.Equal(2, hops.Length);
        Assert.All(hops, hop => Assert.Equal("FileStatistics.Freeze", hop.Body.GetProperty("operation").GetString()));
        Assert.Contains(hops, hop => hop.Action == "DelegatedCallAllowed");
        if (denied) Assert.Contains(hops, hop => hop.Action == "DelegatedCallDenied");
        else
        {
            Assert.NotNull(decision);
            Assert.Equal(2, hops.Select(h => h.Body.GetProperty("decisionId").GetString()).Distinct().Count());
            Assert.Contains(hops, hop => Equals(hop.Body.GetProperty("decisionId").GetString(), decision));
            Assert.Contains(file, pair => pair.Key == "Target" &&
                Equals(pair.Value, events.First(e => e.TryGetProperty("data", out _)).GetProperty("data").GetProperty("id").GetString()));
        }
        foreach (var value in new[] { "E001,76", "设备,温度", proofs[TemperaturePath].Parameter! })
        {
            Assert.DoesNotContain(value, audit.ToString());
            Assert.DoesNotContain(log.Messages, row => row.Contains(value));
        }
    }

    public async Task PublishMissingMeasurementAsync()
    {
        var last = originals.Last().Key;
        var version = await VersionPublication.AppendAsync(fileApp.Services.CreateScope(), last, 2, incomplete);
        GrantTemperature(last, version);
    }

    public Task ExpireSnapshotAsync()
    {
        statisticsClock.Advance(TimeSpan.FromMinutes(15));
        return Task.CompletedTask;
    }

    public void AssertStatisticsReads(int pages, int inputs)
    {
        var events = StatisticsEvents();
        Assert.Equal(pages, events.Count(e => e.GetProperty("path").GetString()!.EndsWith("/pages", StringComparison.Ordinal)));
        Assert.Equal(inputs, events.Count(e => e.GetProperty("path").GetString()!.Contains("/versions/", StringComparison.Ordinal)));
    }

    public Task RevokeStatisticsMachineAsync() => PermitAsync(onlineRole, "File", [], true);
    public Task RestoreStatisticsMachineAsync() => PermitAsync(onlineRole, "File", fileStatisticsEntries, true);

    public Task RevokeFirstInputAsync()
    {
        fileEnvironment!.Settings[StatisticsConfig + "Grants:0:RoleId"] = Guid.NewGuid().ToString();
        return Task.CompletedTask;
    }

    public void RestoreFirstInput() => fileEnvironment!.Settings[StatisticsConfig + "Grants:0:RoleId"] = member.ToString();

    private string? statisticsTarget;
    public Task DisableStatisticsExecutorAsync()
    {
        statisticsTarget = fileEnvironment!.Settings[StatisticsConfig + "Target"];
        fileEnvironment.Settings[StatisticsConfig + "Target"] = null;
        return Task.CompletedTask;
    }

    public void RestoreStatisticsExecutor() => fileEnvironment!.Settings[StatisticsConfig + "Target"] = statisticsTarget;

    public Task RevokeStatisticsUserAsync() =>
        PermitAsync(member, "Assistant", statisticsEntries.Except(["Statistics.Temperature"]).ToArray());

    public async Task AssertStatisticsDirectDeniedAsync()
    {
        using var client = new HttpClient(BrowserFixture.LocalHandler()) { BaseAddress = new Uri(service) };
        client.DefaultRequestHeaders.Authorization = proofs[TemperaturePath];
        using var reply = await client.PostAsync(TemperaturePath, null);
        Assert.Equal(403, (int)reply.StatusCode);
        var body = JsonSerializer.Deserialize<JsonElement>(await reply.Content.ReadAsStringAsync());
        Assert.Equal(new[] { "code", "correlationId" }, body.EnumerateObject().Select(f => f.Name).Order());
        Assert.Equal("Operation", body.GetProperty("code").GetString());
        using var file = new HttpClient(BrowserFixture.LocalHandler()) { BaseAddress = new Uri(site.Settings["File:Api"]!) };
        using var direct = await file.PostAsync("/internal/file/statistics-manifests", null);
        Assert.Equal(401, (int)direct.StatusCode);
        var denied = JsonSerializer.Deserialize<JsonElement>(await direct.Content.ReadAsStringAsync());
        Assert.Equal(new[] { "code", "correlationId" }, denied.EnumerateObject().Select(f => f.Name).Order());
        Assert.Equal("Subject", denied.GetProperty("code").GetString());
        var actor = (await AdminAsync("users?userName=alice")).GetProperty("items")[0].GetProperty("id").GetString();
        var audit = await AdminAsync("audit");
        var denials = audit.EnumerateArray().Where(row => row.GetProperty("action").GetString() == "ApiDenied" &&
            row.GetProperty("application").GetString() == "Assistant" &&
            row.GetProperty("target").GetString() == actor).ToArray();
        Assert.True(denials.Length >= 2);
        Assert.All(denials, row => Assert.Equal("拒绝", row.GetProperty("result").GetString()));
    }
}
