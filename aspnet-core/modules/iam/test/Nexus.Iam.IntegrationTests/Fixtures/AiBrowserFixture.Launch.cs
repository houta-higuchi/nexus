using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Nexus.File.HttpApi.Host;
using Nexus.File.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Gateway;
using Nexus.Integration.TestBase.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal sealed partial class AiBrowserFixture
{
    private TestEnvironment? fileEnvironment;
    private DirectoryInfo? storage;
    private WebApplication fileApp = null!;
    private Guid document;
    private bool multiple;
    private Guid extra;
    private Guid next;
    private Guid fifth;
    private Guid member;
    private Guid manager;
    private Guid onlineRole;
    private bool published;
    private readonly Dictionary<string, string> releases = new Dictionary<string, string>();
    private string ScopeFileRevision { get { return module == "Attachment" ? "r6" : "r3"; } }
    private const string FileRevision = "r6";

    public bool Published { get { return published; } }
    public string FileHome { get { return site.FileHome; } }

    public void AddDocuments() => multiple = true;

    public Task InvalidateDocumentAsync() =>
        VersionPublication.RecycleAsync(fileApp.Services.CreateScope(), extra, false);

    public Task StartLaunchAsync() => StartAsync();

    private DirectoryInfo? modelDirectory;
    private bool waiting;
    private bool corruptWaitVersion;
    public Task StartWaitAsync(bool corruptNext = false, bool enableLinePreview = false)
    {
        if (enableLinePreview) preview = true;
        corruptWaitVersion = corruptNext;
        waiting = true;
        return StartAnswerAsync();
    }

    private string[] AnswerEntries
    {
        get
        {
            return modelDirectory == null ? [] :
                ["FileQa.Ask", "FileQa.RunRead", "FileQa.Events", "FileQa.Evidence", "FileQa.Parse", "FileQa.Retrieve",
                    "FileQa.Tool", "FileQa.Model", "FileQa.Publish",
                    .. (steering ? new[] { "FileQa.Steer" } : []),
                    .. (verifyRevocation ? new[] { "FileQa.Rerank" } : []),
                    .. (historySearch ? new[] { "FileQa.Search" } : []),
                    .. (derivation ? new[] { "FileQa.Regenerate", "FileQa.Reanalyze" } : []),
                    .. (download ? new[] { "FileQa.Download" } : []),
                    .. (preview ? new[] { "FileQa.Preview" } : []),
                    .. (lexical ? new[] { "FileQa.Expand" } : []),
                    .. (waiting ? new[] { "FileQa.Latest", "FileQa.Cancel", "FileQa.Tasks", "FileQa.Ack" } : Array.Empty<string>()),
                    .. (excerpts ? new[] { "FileQa.Meter", "FileQa.Delete" } : Array.Empty<string>())];
        }
    }

    private string[] FileEntries
    {
        get
        {
            return modelDirectory == null ? ["FileRead.Metadata"] :
                ["FileRead.Metadata", "FileRead.Content", "FileRead.Check"];
        }
    }

    private bool download;

    public Task StartDownloadAsync()
    {
        download = true;
        return StartAnswerAsync();
    }

    private bool preview;

    public Task StartPreviewAsync()
    {
        preview = true;
        return StartAnswerAsync();
    }

    public Task RevokePreviewAsync() => PermitAsync(onlineRole, "File",
        waiting ? ["QaMetadata", "QaCheck", "QaContent", "QaCurrent"] : ["QaMetadata", "QaCheck", "QaContent"], true);

    private string[] OnlineEntries
    {
        get { return waiting ? [.. FileEntries, "FileRead.Current"] : FileEntries; }
    }

    private bool excerpts;

    public Task StartExcerptAsync()
    {
        excerpts = true;
        return StartAnswerAsync();
    }

    public Task RestoreExcerptAsync() => PermitAsync(member, "Assistant", AssistantFeatures);
    public Task RecycleManualAsync(bool restore) => VersionPublication.RecycleAsync(fileApp.Services.CreateScope(), document, restore);

    public Task RevokeMeterAsync() => PermitAsync(member, "Assistant", AssistantFeatures.Except(["FileQa.Meter"]).ToArray());

    public Task StartAnswerAsync()
    {
        modelDirectory = Directory.CreateTempSubdirectory("file-answer-");
        return StartAsync();
    }

    public string ModelInput
    {
        get
        {
            return System.IO.File.ReadAllText(Path.Combine(modelDirectory!.FullName, "input"));
        }
    }

    public void InjectModelFault(string value) =>
        System.IO.File.WriteAllText(Path.Combine(modelDirectory!.FullName, "fault"), value);

    private void PrepareFileGateway()
    {
        var settings = site.Settings;
        settings["File:Api"] = $"https://localhost:{BrowserFixture.Port()}/";
        settings["File:Authorization:Revision"] = configureScope == null ? FileRevision : ScopeFileRevision;
        foreach (var stage in new[] { "gateway", "service" })
        {
            var prefix = $"Authorization:MachineExecutors:file-{stage}:";
            var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            settings[prefix + "Application"] = "File";
            settings[prefix + "Stage"] = stage;
            settings[prefix + "UserHttp"] = "true";
            settings[prefix + "Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
            settings[stage == "gateway" ? "File:GatewayCredential" : "File:Authorization:Service"] = key;
        }
        string[] modules = module == "Attachment" ? ["Batch", "FileCutover", "FileAttachment", "VersionGrants", "FileRead", "FileSource"]
            : configureScope != null ? ["Batch", "FileCutover", "File" + module]
            : ["Batch", "FileCutover", "VersionGrants", "FileGrants", "FileRead", "FileSelection", "FileBridge", "FileJobs"];
        foreach (var name in modules)
        {
            var prefix = $"Authorization:Publishers:launch-{name}:";
            var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            settings[prefix + "Module"] = name;
            settings[prefix + "Application"] = name is "FileBridge" or "FileJobs" ? "Assistant" : "File";
            settings[prefix + "TokenHash"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
            releases[name] = key;
        }
    }

    private static JsonElement Enabled(JsonElement manifest, string baseline, params string[] codes)
    {
        var doc = JsonNode.Parse(manifest.GetRawText())!;
        doc["baseRevision"] = baseline;
        foreach (var api in doc["apis"]!.AsArray())
        {
            Assert.False(api!["enabled"]!.GetValue<bool>());
            api["enabled"] = codes.Contains(api["code"]!.GetValue<string>());
        }
        return JsonSerializer.SerializeToElement(doc);
    }

    private async Task PublishAsync(string name, string version, string? template, params string[] codes)
    {
        var app = name is "FileBridge" or "FileJobs" ? "Assistant" : "File";
        using var client = new HttpClient(BrowserFixture.LocalHandler()) { BaseAddress = new Uri(site.Settings["IAM:Api"]!) };
        client.DefaultRequestHeaders.Authorization = new("Bearer", releases[name]);
        string[] features = name != "Batch" ? [] : module == "Attachment" ? ["Workbench", "Upload", "View"] : ["Workbench", "Upload"];
        var body = template != null ? Enabled(JsonSerializer.Deserialize<JsonElement>(await System.IO.File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "TestData", template + ".json"))), version, codes)
            : JsonSerializer.SerializeToElement(new
            {
                schemaVersion = "1.0", baseRevision = version, moduleVersion = name == "Batch" ? "1.0.0" : "2.0.0",
                resources = Array.Empty<object>(), features = features.Select(code => new { code, name = code }),
                apis = features.Select(f =>
                {
                    var code = f == "Upload" ? "File.Upload.Upload" : f == "View" ? "File.File.List" : "File.Workbench";
                    return new
                    {
                        code, operation = code, name = f, mode = "feature", subjects = new[] { "user" }, enabled = true,
                        linkedFeatures = f, uses = Array.Empty<object>(), routes = new[] { new
                        {
                            method = f == "Upload" ? "POST" : "GET", path = f == "Workbench" ? "/bff/user/workbench" : "/api/file/files"
                        } }
                    };
                })
            });
        var reply = await client.PutAsJsonAsync($"authorization/v1/applications/{app}/modules/{name}/manifest", body);
        Assert.True(reply.IsSuccessStatusCode, name + " " + await reply.Content.ReadAsStringAsync());
    }

    private async Task<Guid> RoleAsync(string name, string permission)
    {
        await AdminAsync("roles", "POST", new { name, permissions = new[] { permission } });
        return (await AdminAsync("roles")).EnumerateArray().Single(x => x.GetProperty("name").GetString() == name)
            .GetProperty("id").GetGuid();
    }

    private async Task PermitAsync(Guid id, string app, string[] features, bool machine = false, bool taskSort = true, bool searchText = true)
    {
        var path = $"roles/{id}/features/{app}";
        var data = await AdminAsync(path);
        var scopes = data.GetProperty("contributions").EnumerateObject().Where(x => features.Contains(x.Value.GetString()))
            .ToDictionary(x => x.Name, _ => machine || app == "File" ? "all" : "self");
        bool Use(string name) => scopes.Keys.Any(k => name.StartsWith(k + "/", StringComparison.Ordinal));
        var reads = data.GetProperty("readOptions").EnumerateObject().Where(x => Use(x.Name)).ToDictionary(x => x.Name, _ => "plain");
        string[] Select(string key) => data.GetProperty(key).EnumerateArray().Select(x => x.GetString()!).Where(Use).ToArray();
        await AdminAsync(path, "PUT", new
        {
            revision = data.GetProperty("revision"), features, scopes, reads, writes = Select("writeOptions"),
            queries = Select("queryOptions").Where(key => taskSort || !key.EndsWith("/tasks/createdAt/sort", StringComparison.Ordinal))
                .Where(key => searchText || !key.EndsWith("/search/text/filter", StringComparison.Ordinal)).ToArray(),
            machineSubjects = machine ? new[] { "service" } : Array.Empty<string>()
        });
    }

    private string[] AssistantFeatures
    {
        get
        {
            return ["FileQa.DelegateQa", .. (download ? new[] { "FileQa.DelegateDownload" } : []), .. (preview ? new[] { "FileQa.DelegatePreview" } : []), "Assistant.FileQa.Issue", "Assistant.FileQa.Redeem",
                "Assistant.FileQa.Read", .. waiting ? new[] { "RunFileQa" } : Array.Empty<string>(), .. AnswerEntries.Select(code =>
                    code is "FileQa.Search" or "FileQa.Latest" or "FileQa.Ask" or "FileQa.Regenerate" or "FileQa.Reanalyze" or "FileQa.RunRead" or "FileQa.Events" or "FileQa.Evidence" or "FileQa.Preview" or "FileQa.Download" or "FileQa.Delete" or "FileQa.Tasks" or "FileQa.Steer" or "FileQa.Cancel" or "FileQa.Ack" ? "Assistant." + code : code)];
        }
    }

    public Task RevokeAskAsync() => PermitAsync(member, "Assistant", AssistantFeatures.Except(["Assistant.FileQa.Ask"]).ToArray());

    public Task RevokeLaunchAsync() => PermitAsync(onlineRole, "File", [], true);

    private async Task<string> MachineAsync(string clientId, string app, Guid role)
    {
        var result = await AdminAsync("machines", "POST", new
        {
            clientId, application = app, name = clientId, kind = "service", enabled = true, roleIds = new[] { role }
        });
        return result.GetProperty("secret").GetString()!;
    }

    private async Task<object> PrepareLaunchAsync(Guid owner, string database)
    {
        member = owner;
        var settings = site.Settings;
        await PublishAsync("FileBridge", "r1", "file-bridge", ["FileQa.DelegateQa",
            .. (download ? new[] { "FileQa.DelegateDownload" } : []),
            .. (preview ? new[] { "FileQa.DelegatePreview" } : [])]);
        if (waiting) await PublishAsync("FileJobs", "r2", "file-jobs", "FileQa.Run");
        await PublishAsync("Batch", "0", null);
        await PublishAsync("FileCutover", "r1", null);
        await PublishAsync("VersionGrants", "r2", "version-grants", ["File.Eligibility.Qa",
            .. (download ? new[] { "File.Eligibility.Download" } : []),
            .. (preview ? new[] { "File.Eligibility.Preview" } : [])]);
        string[] grantEntries = ["File.VersionGrant.GrantAll", "File.VersionGrant.GrantService"];
        if (download || historySearch || verifyRevocation) grantEntries = [.. grantEntries, "File.VersionGrant.Sources", "File.VersionGrant.RevokeAll"];
        await PublishAsync("FileGrants", "r3", "file-grants", grantEntries);
        await PublishAsync("FileRead", "r4", "file-read", [.. OnlineEntries,
            .. (download ? new[] { "FileRead.Download" } : []),
            .. (preview ? new[] { pdf == null ? "FileRead.Lines" : "FileRead.Page" } : [])]);
        await PublishAsync("FileSelection", "r5", "file-selection", "File.Qa.Current", "File.Qa.Versions", "File.Qa.Launch");
        string[] read = modelDirectory == null ? ["QaMetadata"] : ["QaMetadata", "QaCheck", "QaContent"];
        var workerRead = read;
        if (download) read = [.. read, "OriginalDownload"];
        if (preview) read = [.. read, pdf == null ? "PreviewLines" : "PreviewPage"];
        string[] onlineRead = waiting ? [.. read, "QaCurrent"] : read;
        await PermitAsync(owner, "File", ["Workbench", "SelectCurrent", "SelectVersions", "LaunchAssistant", "VersionQa", .. (download ? new[] { "VersionDownload" } : []), .. (preview ? new[] { "VersionPreview" } : []), .. onlineRead]);
        await PermitAsync(owner, "Assistant", AssistantFeatures);
        manager = await RoleAsync("Publisher", "File.Access");
        await PermitAsync(manager, "File", ["Workbench", "Upload", "GrantWhole", "GrantCaller",
            .. (download || historySearch || verifyRevocation ? new[] { "GrantSources", "RevokeWhole" } : [])]);
        await AdminAsync("users", "POST", new { userName = "editor", name = "editor", password = site.Password });
        var editor = (await AdminAsync("users?userName=editor")).GetProperty("items")[0].GetProperty("id");
        await AdminAsync($"users/{editor}/roles", "PUT", new { roles = new[] { "Publisher" } });
        onlineRole = await RoleAsync("Online", "File.Access");
        await PermitAsync(onlineRole, "File", onlineRead, true);
        var callerRole = await RoleAsync("Launch", "Assistant.Access");
        await PermitAsync(callerRole, "Assistant", ["Assistant.FileQa.Issue"], true);
        var onlineSecret = await MachineAsync("online", "Assistant", onlineRole);
        var secret = await MachineAsync("launch", "File", callerRole);
        fileEnvironment = new TestEnvironment();
        await fileEnvironment.StartPostgreSqlAsync();
        var file = fileEnvironment.Settings;
        const string prefix = "File:Authorization:";
        string Executor(string key, string profile, string app, params string[] ops)
        {
            var token = OnlineDelegationTests.Credential(settings, key, profile, app);
            for (var n = 0; n < ops.Length; n++) settings[$"Authorization:MachineExecutors:{key}:Operations:{n}"] = ops[n];
            return token;
        }
        void Bind(string key, Guid roleId, string operation)
        {
            var path = $"Authorization:FileQa:Bindings:{key}:";
            settings[path + "Source"] = key + "-issue";
            settings[path + "Target"] = key + "-target";
            settings[path + "ClientId"] = key;
            settings[path + "RoleId"] = roleId.ToString();
            settings[path + "SourceRevision"] = key == "online" ? AssistantRevision : FileRevision;
            settings[path + "TargetRevision"] = key == "online" ? FileRevision : AssistantRevision;
            settings[path + "LifetimeSeconds"] = "60";
            settings[path + "Mode"] = "delegated";
            settings[path + "Purpose"] = key == "online" ? "qa" : "launch";
            settings[path + "Operations:0"] = operation;
        }
        Bind("online", onlineRole, "FileRead.Metadata");
        for (var i = 1; i < OnlineEntries.Length; i++)
            settings[$"Authorization:FileQa:Bindings:online:Operations:{i}"] = OnlineEntries[i];
        if (download) settings["Authorization:FileQa:Bindings:online:DownloadOperations:0"] = "FileRead.Download";
        if (preview) settings["Authorization:FileQa:Bindings:online:PreviewOperations:0"] = pdf == null ? "FileRead.Lines" : "FileRead.Page";
        Bind("launch", callerRole, "FileQa.Issue");
        settings["Authorization:FileQa:Bindings:launch:AssistantId"] = "manual";
        if (pdf != null) file["File:Preview:PageReader"] = ReaderRoot;
        file[prefix + "Authority"] = settings["IAM:Api"];
        file[prefix + "Revision"] = FileRevision;
        file[prefix + "Service"] = settings[prefix + "Service"];
        file[prefix + "VersionGrantUser"] = VersionGrantTests.Credential(settings, "user");
        file[prefix + "Selection"] = Executor("selection", "site", "File", "File.Qa.Current", "File.Qa.Versions", "File.Qa.Launch");
        file[prefix + "FileQaSite"] = Executor("manage", "site", "File", grantEntries);
        file[prefix + "OnlineClientId"] = "online";
        file[prefix + "OnlineRoleId"] = onlineRole.ToString();
        file[prefix + "OnlineTarget"] = Executor("online-target", "target", "File");
        file[prefix + "Launch:Issue"] = Executor("launch-issue", "issue", "File");
        file[prefix + "Launch:Revision"] = AssistantRevision;
        file[prefix + "Launch:ClientId"] = "launch";
        file[prefix + "Launch:Secret"] = secret;
        file[prefix + "Launch:AssistantId"] = "manual";
        return new
        {
            site = Executor("assistant-site", "site", "Assistant", ["FileQa.Redeem", "FileQa.Read", .. AnswerEntries.Where(code => code != "FileQa.Rerank")]),
            modelDirectory = modelDirectory?.FullName, pageReader = pdf == null ? null : ReaderRoot, excerpts, waiting, port = waiting ? verificationPort : 0,
            jobs = waiting ? await ConfigureJobsAsync(file, workerRead, database) : null,
            target = Executor("launch-target", "target", "Assistant"), caller = "launch", callerRole,
            fileRevision = FileRevision, file = settings["File:Api"],
            online = new { credential = Executor("online-issue", "issue", "Assistant"), clientId = "online", secret = onlineSecret }
        };
    }

    public volatile string? LaunchFault;
    public volatile string? LaunchStage;

    private sealed class Tamper : DelegatingHandler
    {
        private readonly AiBrowserFixture fixture;

        public Tamper(AiBrowserFixture fixture)
        {
            this.fixture = fixture;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (fixture.DownloadFault == "authorization" && request.RequestUri?.AbsolutePath == "/authorization/v1/file-qa-decisions" &&
                JsonSerializer.Deserialize<JsonElement>(await request.Content!.ReadAsStringAsync(ct)).GetProperty("entry").GetProperty("api").GetString() == "FileRead.Download")
                throw new HttpRequestException();
            var fault = fixture.LaunchFault;
            if (fault is "changeVersion" or "injectFile" && request.RequestUri!.AbsolutePath == "/internal/ai/file-launches")
            {
                using var original = request.Content!;
                var launch = (await original.ReadFromJsonAsync<JsonObject>(ct))!;
                var items = launch["items"]!.AsArray();
                if (fault == "changeVersion") items[1]!["versionId"] = Guid.NewGuid();
                else items.Add(new JsonObject { ["fileId"] = Guid.NewGuid(), ["versionId"] = Guid.NewGuid() });
                request.Content = JsonContent.Create(launch);
            }
            else if (fault is "source" or "target" or "assistantId" &&
                request.RequestUri!.AbsolutePath == "/authorization/v1/file-qa-delegations")
            {
                using var original = request.Content!;
                var body = (await original.ReadFromJsonAsync<JsonObject>(ct))!;
                if (fault == "assistantId") body["call"]!["launch"]![fault] = "other";
                else body[fault]!["application"] = "Other";
                request.Content = JsonContent.Create(body);
            }
            var response = await base.SendAsync(request, ct);
            if (fault == "unconfirmed" && request.RequestUri!.AbsolutePath == "/authorization/v1/file-qa-decisions" &&
                response.IsSuccessStatusCode)
            {
                using var content = response.Content;
                var result = (await content.ReadFromJsonAsync<JsonObject>(ct))!;
                result.Remove("resolvedVersionId");
                response.Content = JsonContent.Create(result);
            }
            if (request.RequestUri?.AbsolutePath is { } path && path is "/connect/token" or
                "/internal/ai/file-launches" or "/authorization/v1/file-qa-delegations")
                fixture.LaunchStage = path + " " + (int)response.StatusCode;
            return response;
        }
    }

    private async Task StartFileAsync()
    {
        var settings = fileEnvironment!.Settings;
        storage = Directory.CreateTempSubdirectory("launch-");
        storage.CreateSubdirectory(".nexus-file-cutover");
        settings["ConnectionStrings:File"] = settings["ConnectionStrings:Default"];
        settings["File:DiskRoot"] = storage.FullName;
        settings["Nacos:Enabled"] = "false";
        settings["Issuer"] = site.Settings["Issuer"];
        settings["File:Authorization:Launch:Api"] = service;
        await DbMigrator.Bootstrap.RunAsync(settings, "file");
        fileApp = await FileHost.CreateAsync(["--environment=Testing", "--urls=" + site.Settings["File:Api"]], settings,
            web => web.ConfigureServices(s =>
            {
                if (scopeClock != null) s.AddSingleton(scopeClock);
                if (module == "Attachment")
                {
                    s.AddSingleton<Nexus.File.Permissions.IFileReadGrants>(attachmentList);
                    s.AddHttpClient("ExpiryIssuer").ConfigurePrimaryHttpMessageHandler(BrowserFixture.LocalHandler);
                }
                if (preview || download) s.AddSingleton<IStartupFilter>(new PreviewFilter(this));
                foreach (var name in new[] { "Issuer", "FileAuthorization", "FileLauncher" })
                    s.AddHttpClient(name).ConfigurePrimaryHttpMessageHandler(BrowserFixture.LocalHandler);
                foreach (var name in new[] { "FileAuthorization", "FileLauncher" })
                    s.AddHttpClient(name).AddHttpMessageHandler(() => new Tamper(this));
            }));
        await fileEnvironment.StartHostAsync(fileApp);
        if (configureScope != null) return;
        await using var author = await site.NewContextAsync();
        var page = await author.NewPageAsync();
        page.SetDefaultTimeout(60000);
        await page.GotoAsync(FileHome);
        await page.GetByLabel("用户名").FillAsync("editor");
        await page.Locator("#password").FillAsync(site.Password);
        var profile = await page.RunAndWaitForResponseAsync(
            () => page.Locator("#password").PressAsync("Enter"), FileHome + "bff/user");
        Assert.Equal(200, profile.Status);
        var includeMarkdown = preview && !waiting;
        async Task<Guid> UploadAsync(int n)
        {
            var key = n switch
            {
                1 => "pdf/v1", 2 => "pdf/v2", 3 => "pdf/v3", 4 => "pdf/v4", 5 => "pdf/v5", 10 => "private/v3",
                6 => "photo/v3", 7 => "partial/v3", 8 => "drawing/v3", _ => "scan/v3"
            };
            var response = await page.EvaluateAsync<JsonElement>("""
                async ([n, lexical, excerpts, preview, comparison, corrupt, pdf, key]) => {
                    const body = new FormData();
                    const source = comparison ? ({
                        2: '手册\r\nP017 冷却泵 适用于一厂，压力上限为 1.25MPa。',
                        3: '手册\nP0170 冷却泵压力上限为 9MPa。\n\nP017 冷却泵 适用于二厂，压力上限为 1.5MPa。',
                        5: '维修记录\n\nP017 冷却泵压力上限为 1.3MPa。'
                    }[n] || 'P017 冷却泵压力上限为 8MPa。') :
                    n === 5 && preview ? '# 隔离手册\n~~~\nE001 上限为 99℃。\n~~~\n## 泵组\r\n\r\nE001 上限为 73℃。\n尾注' : lexical
                        ? n === 3
                            ? 'BS-90 E003 冷却泵轴承\nE003 上限为 90℃。\nBS-9 E002 冷却泵轴承\nE002 上限为 85℃。\n\nBS-9 E003 轴承 冷却泵\nE003 上限为 73℃。'
                            : 'BS-9 E003 冷却泵轴承温度上限\nE003 上限为 ' + (n === 5 ? 99 : 67) + '℃。'
                        : '内部手册 '+ n +'\r\nE002 上限为 85℃。\r\n\r\nE001 上限为 ' + (n === 3 ? 75 : n === 5 ? 55 : 65) + '℃。' + (excerpts ? '\r\n' + '甲'.repeat(100) : '');
                    if (pdf) body.append('file', new File([Uint8Array.from(atob(pdf), x => x.charCodeAt(0))],
                        n <= 5 ? 'sample.pdf' : key.split('/')[0] + '.pdf', {type:'application/pdf'}));
                    else if (n === 5 && preview) body.append('file', new File([source], 'pump.md', {type:'text/markdown'}));
                    else body.append('file', new File([corrupt ? new Uint8Array([0xff, 0xfe, 0]) : source], n === 5 && comparison ? '维修记录.txt' : n <= 4 ? 'sample.txt' : 'guide-' + n + '.txt', {type:'text/plain'}));
                    body.append('metadata', '{}');
                    const result = await fetch('/api/file/files', {
                        method:'POST', headers:{'X-Nexus-CSRF':'1'}, body
                    });
                    return result.ok ? { fileId: (await result.json()).fileId } : { status: result.status };
                }
                """, new object?[] { n, lexical, excerpts, includeMarkdown, comparison, corruptWaitVersion && n == 4, pdf?[key], key });
            Assert.True(response.TryGetProperty("fileId", out var id), "Upload " + response);
            return id.GetGuid();
        }
        document = await UploadAsync(1);
        for (var n = 1; n < 3; n++)
            await VersionPublication.AppendAsync(fileApp.Services.CreateScope(), document, n, await UploadAsync(n + 1));
        next = await UploadAsync(4);
        if (waiting && !corruptWaitVersion) fifth = await UploadAsync(5);
        await AuthorizeAsync(document, 0);
        if (verifyRevocation) await AuthorizeAsync(fifth, 1, await CreateGuideReaderAsync());
        if (pdf != null)
        {
            await UploadAsync(10);
            // Only the coverage test needs the additional mixed and scanned PDFs.
            if (!download)
                for (var n = 6; n <= 9; n++) await AuthorizeAsync(await UploadAsync(n), n);
        }
        else if (includeMarkdown) await AuthorizeAsync(await UploadAsync(5), 1);
        if (comparison)
        {
            extra = await UploadAsync(5);
            await AuthorizeAsync(extra, 1);
        }
        if (lexical) await UploadAsync(5); // 另一份更相似的手册，未授权给问答角色
        if (multiple)
        {
            for (var index = 1; index <= 8; index++)
            {
                var id = await UploadAsync(index + 4);
                if (index == 1) extra = id;
                await AuthorizeAsync(id, index);
            }
        }

        async Task AuthorizeAsync(Guid file, int index, Guid? reader = null)
        {
            foreach (var group in new[] { "WholeGrantAdministrators", "ServiceGrantAdministrators" })
            {
                var path = $"File:Authorization:{group}:{index}:";
                settings[path + "RoleId"] = manager.ToString();
                settings[path + "Scope"] = "global";
                settings[path + "FileId"] = file.ToString();
                settings[path + "Purposes:0"] = "qa";
                if (download) settings[path + "Purposes:1"] = "download";
                if (preview) settings[path + (download ? "Purposes:2" : "Purposes:1")] = "preview";
                if (group == "ServiceGrantAdministrators")
                {
                    settings[path + "Principal"] = "online";
                    settings[path + "VersionScope"] = "wholeFile";
                }
            }
            async Task GrantAsync(string route, object body)
            {
                var status = await page.EvaluateAsync<int>("""
                    async ([url, body]) => (await fetch(url, {
                        method:'POST', headers:{'X-Nexus-CSRF':'1', 'Content-Type':'application/json'},
                        body
                    })).status
                    """, new object[] { "/api/file/files/" + file + "/" + route, JsonSerializer.Serialize(body) });
                Assert.True(status is >= 200 and < 300, route + " " + status);
            }
            if (waiting)
            {
                var first = $"File:Authorization:ServiceGrantAdministrators:{index}:";
                var worker = $"File:Authorization:ServiceGrantAdministrators:{index + 100}:";
                foreach (var suffix in new[] { "RoleId", "Scope", "FileId", "VersionScope", "Purposes:0" })
                    settings[worker + suffix] = settings[first + suffix];
                settings[worker + "Principal"] = "worker";
                await GrantAsync("delegate-grants", new { roleId = workerRole, principal = "worker", purpose = "qa", versionScope = "wholeFile" });
            }
            if (download)
            {
                await GrantAsync("grants", new { roleId = member, scope = "global", organizationId = (Guid?)null, purpose = "download", versionScope = "wholeFile" });
                await GrantAsync("delegate-grants", new { roleId = onlineRole, principal = "online", purpose = "download", versionScope = "wholeFile" });
            }
            if (preview)
            {
                await GrantAsync("grants", new { roleId = member, scope = "global", organizationId = (Guid?)null, purpose = "preview", versionScope = "wholeFile" });
                await GrantAsync("delegate-grants", new { roleId = onlineRole, principal = "online", purpose = "preview", versionScope = "wholeFile" });
            }
            await GrantAsync("grants", new { roleId = reader ?? member, scope = "global", organizationId = (Guid?)null, purpose = "qa", versionScope = "wholeFile" });
            await GrantAsync("delegate-grants", new { roleId = onlineRole, principal = "online", purpose = "qa", versionScope = "wholeFile" });
        }
    }

    public async Task PublishNextAsync()
    {
        await VersionPublication.AppendAsync(fileApp.Services.CreateScope(), document, 3, next);
        published = true;
    }
}
