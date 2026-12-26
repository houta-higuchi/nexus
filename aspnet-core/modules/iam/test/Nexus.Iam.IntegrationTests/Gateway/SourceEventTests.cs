using DotNet.Testcontainers.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using RabbitMQ.Client;
using Nexus.File.IntegrationTests.Fixtures;
using Nexus.File.Worker;
using Nexus.File.Worker.BackgroundServices;
using Microsoft.Extensions.Hosting;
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
using Volo.Abp.Identity;
using static Nexus.Iam.IntegrationTests.Gateway.VersionGrantTests;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class SourceEventTests
{
    public SourceEventTests()
    {
    }

    [Fact]
    public async Task Committed_changes_reach_only_the_approved_scope()
    {
        await using var site = new FileAuthorizationFixture();
        await site.StartAsync(true, "Workbench", "Upload");
        var scope = Guid.NewGuid();
        await using var db = new Npgsql.NpgsqlConnection(site.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        await using var subscribe = new Npgsql.NpgsqlCommand(
            "INSERT INTO source_subscription(scope,tenant,client,enabled) VALUES ($1,'isolated','version-index',true)", db);
        subscribe.Parameters.Add(new Npgsql.NpgsqlParameter<Guid> { TypedValue = scope });
        await subscribe.ExecuteNonQueryAsync();
        var (file, _) = await UploadAsync(site.Gateway);
        var (_, version) = await UploadAsync(site.Gateway, file, 1);

        var (sample, _) = await UploadAsync(site.Gateway);
        using var writer = await site.DirectAsync();
        var filePath = $"/api/file/files/{file}";
        (await writer.PatchAsJsonAsync(filePath, new { name = "manual.txt" })).EnsureSuccessStatusCode();
        var folder = await CreateAsync(writer, "/api/file/directories", new { name = "Child" });
        var parent = await CreateAsync(writer, "/api/file/directories", new { name = "Root" });
        (await writer.PutAsync($"{filePath}/directories/{folder}", null)).EnsureSuccessStatusCode();
        (await writer.PutAsJsonAsync($"/api/file/directories/{folder}", new { name = "Child", parentId = parent })).EnsureSuccessStatusCode();
        var tag = await CreateAsync(writer, "/api/file/tags", new { name = "Guide", type = "Normal" });
        var detail = await writer.GetFromJsonAsync<JsonElement>(filePath);
        (await writer.PutAsJsonAsync(filePath + "/tags", new
        {
            tagRevision = detail.GetProperty("tagRevision"), tags = new[] { new { name = "Guide" } }
        })).EnsureSuccessStatusCode();
        (await writer.DeleteAsync(filePath)).EnsureSuccessStatusCode();
        (await writer.PostAsync($"/api/file/recycle-bin/{file}/restore", null)).EnsureSuccessStatusCode();
        var iam = site.Identity;
        var admin = site.Admin;
        (await admin.PostAsJsonAsync("/api/iam/applications", new
        {
            code = "Assistant", name = "Assistant", home = "https://assistant.test/", enabled = true
        })).EnsureSuccessStatusCode();
        await site.PublishCutoverAsync("2.0.0", "r1");
        await PublishAsync(iam, "r2");
        site.Settings["File:Source:Tenant"] = "isolated";
        await PublishModuleAsync(iam, "File", "FileSource", "file-source", "r3");
        await PublishModuleAsync(iam, "File", "FileSourceJobs", "file-source-jobs", "r4");
        await PublishModuleAsync(iam, "File", "FileRead", "file-read", "r5");
        var sender = await CreateRoleAsync(admin, "SourcePublisher");
        await PermitAsync(admin, sender, ["FileSource.Dispatch", "FileSource.Send"], machine: true);
        var sendSecret = await MachineIdentityTests.SecretAsync(await admin.PostAsJsonAsync("/api/iam/machines", new
        {
            name = "通知测试", clientId = "source-dispatch", kind = "service", application = "File",
            enabled = true, roleIds = new[] { sender }
        }));
        var manager = await MachineIdentityTests.ReaderAsync(admin);
        (await admin.PostAsJsonAsync("/api/iam/roles", new
        {
            name = "IndexOnly", permissions = new[] { "File.Access", "IAM.Access" }
        })).EnsureSuccessStatusCode();
        var role = (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/roles"))!
            .Single(r => r.GetProperty("name").GetString() == "IndexOnly").GetProperty("id").GetGuid();
        await PermitAsync(admin, manager, ["GrantList", "GrantCreate", "GrantRevoke", "Workbench"]);
        await MachineIdentityTests.PermitAsync(admin, role, "IAM");
        await PermitAsync(admin, role, ["VersionIndex", "IndexRevision", "IndexMembers", "IndexMetadata", "IndexContent"], machine: true);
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
        iam.Settings[executor + "Operations:0"] = "FileRead.Revision";
        iam.Settings[executor + "Operations:1"] = "FileRead.Members";
        iam.Settings[executor + "Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(credential)));
        iam.Settings[executor + "Operations:2"] = "FileRead.IndexMetadata";
        iam.Settings[executor + "Operations:3"] = "FileRead.IndexContent";
        site.Settings["File:Authorization:IndexMachine"] = credential;
        const string key = "File:Authorization:GrantAdministrators:0:";
        site.Settings[key + "RoleId"] = manager.ToString();
        site.Settings[key + "Scope"] = "global";
        site.Settings[key + "FileId"] = file.ToString();
        site.Settings[key + "VersionId"] = version.ToString();
        site.Settings[key + "Purposes:0"] = "index";
        site.Settings[key + "Purposes:1"] = "qa";
        await site.DeployAsync("r6");

        using var direct = site.Anonymous();
        direct.BaseAddress = new Uri("https://file.test");
        direct.DefaultRequestHeaders.Authorization = new("Bearer", token);
        var path = $"/internal/file/index-scopes/{scope}";
        var grants = $"/api/file/files/{file}/versions/{version}/grants";
        var target = new { roleId = role, scope = "global", organizationId = (Guid?)null, purpose = "index" };
        Assert.Equal(HttpStatusCode.NoContent, (await site.Gateway.PostAsJsonAsync(grants, target)).StatusCode);
        var expected = await direct.GetFromJsonAsync<JsonElement>(path + "/revision");
        Assert.True(expected.GetProperty("revision").GetInt64() > 0);
        Assert.False(string.IsNullOrWhiteSpace(expected.GetProperty("authorizationVersion").GetString()));
        await using (var transaction = await db.BeginTransactionAsync())
        {
            await using var change = new Npgsql.NpgsqlCommand(
                """UPDATE "Files" SET "Name"='rolled-back.txt' WHERE "Id"=$1""", db);
            change.Parameters.Add(new Npgsql.NpgsqlParameter<Guid> { TypedValue = file });
            Assert.Equal(1, await change.ExecuteNonQueryAsync());
            await transaction.RollbackAsync();
        }
        var page = await (await direct.PostAsJsonAsync(path + "/members", new { expected }))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(HttpStatusCode.BadRequest, (await direct.PostAsJsonAsync(path + "/members", new { expected, tenant = "other" })).StatusCode);
        var member = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal(file, member.GetProperty("fileId").GetGuid());
        Assert.Equal(version, member.GetProperty("current").GetGuid());
        Assert.Equal("manual.txt", member.GetProperty("name").GetString());
        Assert.Equal(tag, Assert.Single(member.GetProperty("tags").EnumerateArray()).GetGuid());
        Assert.Equal(new[] { parent, folder }, Assert.Single(member.GetProperty("directories").EnumerateArray())
            .EnumerateArray().Select(d => d.GetGuid()));
        Assert.True(page.GetProperty("complete").GetBoolean());
        Assert.True(JsonElement.DeepEquals(expected, page.GetProperty("actual")));
        Assert.Equal(HttpStatusCode.Conflict, (await direct.PostAsJsonAsync(path + "/members", new { expected, cursor = "forged" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await direct.GetAsync($"/internal/file/index-scopes/{Guid.NewGuid()}/revision")).StatusCode);
        await PermitAsync(admin, role, ["VersionIndex", "IndexRevision", "IndexMembers", "IndexMetadata", "IndexContent"], machine: true, hide: "name");
        var masked = await direct.GetFromJsonAsync<JsonElement>(path + "/revision");
        Assert.Equal(expected.GetProperty("revision").GetInt64(), masked.GetProperty("revision").GetInt64());
        Assert.NotEqual(expected.GetProperty("authorizationVersion").GetString(), masked.GetProperty("authorizationVersion").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await direct.PostAsJsonAsync(path + "/members", new { expected })).StatusCode);
        var restricted = await (await direct.PostAsJsonAsync(path + "/members", new { expected = masked }))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(Assert.Single(restricted.GetProperty("items").EnumerateArray()).TryGetProperty("name", out _));
        await PermitAsync(admin, role, ["VersionIndex", "IndexRevision", "IndexMembers", "IndexMetadata", "IndexContent"], machine: true);
        var source = site.Settings.GetSection("File:Source");
        source["ScopeId"] = scope.ToString();
        source["ClientId"] = "source-dispatch";
        source["Secret"] = sendSecret;
        source["Admission"] = TaskCredential(iam.Settings, "File", "source-dispatch", "FileSource.Dispatch", null);
        source["Data"] = TaskCredential(iam.Settings, "File", "source-dispatch", "FileSource.Dispatch", "FileSource.Send");
        site.Settings["File:Authorization:Revision"] = "r6";
        source["Enabled"] = "true";
        var password = Guid.NewGuid().ToString("N");
        await using var broker = new ContainerBuilder().WithImage("rabbitmq:4.2.9-management")
            .WithEnvironment("RABBITMQ_DEFAULT_USER", "admin")
            .WithEnvironment("RABBITMQ_DEFAULT_PASS", password)
            .WithEnvironment("RABBITMQ_SERVER_ADDITIONAL_ERL_ARGS", "+S 2:2")
            .WithPortBinding(15672, true)
            .WithCreateParameterModifier(p => p.HostConfig.PortBindings["15672/tcp"].Single().HostIP = "127.0.0.1")
            .WithPortBinding(5672, true)
            .WithCreateParameterModifier(p => p.HostConfig.PortBindings["5672/tcp"].Single().HostIP = "127.0.0.1")
            .WithWaitStrategy(Wait.ForUnixContainer().UntilPortIsAvailable(5672).UntilPortIsAvailable(15672)).Build();
        await broker.StartAsync();
        var exchange = "File.SourceChanged.v1." + scope.ToString("N");
        var uri = $"amqp://admin:{password}@127.0.0.1:{broker.GetMappedPublicPort(5672)}";
        await using var connection = await new ConnectionFactory { Uri = new Uri(uri) }.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();
        await channel.ExchangeDeclareAsync(exchange, ExchangeType.Direct, durable: true);
        await channel.QueueDeclareAsync("knowledge", true, false, false);
        await channel.QueueBindAsync("knowledge", exchange, "File.SourceChanged.v1");
        using var management = new HttpClient(new HttpClientHandler { UseProxy = false })
        {
            BaseAddress = new Uri($"http://127.0.0.1:{broker.GetMappedPublicPort(15672)}")
        };
        management.DefaultRequestHeaders.Authorization = new("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes("admin:" + password)));
        async Task<string> BrokerUserAsync(string login, string write, string read)
        {
            var pass = Guid.NewGuid().ToString("N");
            (await management.PutAsJsonAsync("/api/users/" + login, new { password = pass, tags = "" })).EnsureSuccessStatusCode();
            (await management.PutAsJsonAsync("/api/permissions/%2F/" + login, new { configure = "^$", write, read }))
                .EnsureSuccessStatusCode();
            return $"amqp://{login}:{pass}@127.0.0.1:{broker.GetMappedPublicPort(5672)}";
        }
        var senderUri = await BrokerUserAsync("publisher", "^" + System.Text.RegularExpressions.Regex.Escape(exchange) + "$", "^$");
        var readerUri = await BrokerUserAsync("consumer", "^$", "^knowledge$");
        async Task<IHost> StartPublisherAsync(string address)
        {
            source["Broker"] = address;
            return await FileWorker.CreateAsync([], site.Settings, configure: services =>
            {
                services.AddHttpClient("FileAuthorization").ConfigurePrimaryHttpMessageHandler(iam.ApiHandler);
                services.AddHttpClient("SourceIssuer").ConfigurePrimaryHttpMessageHandler(() => iam.IssuerHandler());
            });
        }
        static async Task DispatchAsync(IHost host)
        {
            using var job = host.Services.CreateScope();
            await job.ServiceProvider.GetRequiredService<SourceDispatchJob>().RunAsync(DateTimeOffset.UtcNow, default);
        }
        using (var offline = await StartPublisherAsync($"amqp://admin:{password}@127.0.0.1:1"))
            await Assert.ThrowsAsync<RabbitMQ.Client.Exceptions.BrokerUnreachableException>(() => DispatchAsync(offline));
        using var worker = await StartPublisherAsync(senderUri);
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var kinds = new HashSet<string>();
        var events = new List<byte[]>();
        for (long revision = 1; revision <= expected.GetProperty("revision").GetInt64(); revision++)
        {
            await DispatchAsync(worker);
            BasicGetResult? delivery;
            while ((delivery = await channel.BasicGetAsync("knowledge", true, timeout.Token)) == null)
                await Task.Delay(200, timeout.Token);
            events.Add(delivery.Body.ToArray());
            var notice = JsonSerializer.Deserialize<JsonElement>(delivery.Body.Span);
            Assert.Equal(5, notice.EnumerateObject().Count());
            Assert.Equal("isolated", notice.GetProperty("tenant").GetString());
            Assert.Equal(scope, notice.GetProperty("scopeId").GetGuid());
            Assert.NotEqual(Guid.Empty, notice.GetProperty("id").GetGuid());
            Assert.Equal(revision, notice.GetProperty("revision").GetInt64());
            kinds.Add(notice.GetProperty("kind").GetString()!);
        }

        Assert.True(kinds.SetEquals(["create", "version", "rename", "tags", "directory", "subtree", "delete", "restore", "permission"]));
        var prefix = $"/api/file/files/{file}/versions/{version}/eligibility/";
        Assert.Equal(HttpStatusCode.NoContent, (await direct.PostAsync(prefix + "index", null)).StatusCode);
        Assert.False((await direct.PostAsync(prefix + "qa", null)).IsSuccessStatusCode);
        Assert.False((await site.Gateway.PostAsync(prefix + "qa", null)).IsSuccessStatusCode);
        if (Environment.GetEnvironmentVariable("NEXUS_NODE_FILE_ACCESS") != "1") return;

        await PublishModuleAsync(iam, "Assistant", "KnowledgeJobs", "knowledge-jobs", "0");
        await PublishModuleAsync(iam, "Assistant", "KnowledgeSync", "knowledge-sync", "r1");
        (await admin.PostAsJsonAsync("/api/iam/roles", new
        {
            name = "SourceConsumer", permissions = new[] { "Assistant.Access" }
        })).EnsureSuccessStatusCode();
        var sync = (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/roles"))!
            .Single(r => r.GetProperty("name").GetString() == "SourceConsumer").GetProperty("id").GetGuid();
        await PermitAsync(admin, sync, ["Knowledge.Sync", "Knowledge.Consume"], machine: true, application: "Assistant");
        var consumeSecret = await MachineIdentityTests.SecretAsync(await admin.PostAsJsonAsync("/api/iam/machines", new
        {
            name = "同步测试", clientId = "source-sync", kind = "service", application = "Assistant",
            enabled = true, roleIds = new[] { sync }
        }));
        var config = new
        {
            issuer = "https://issuer.test", authority = "https://authority.test", origin = "https://file.test",
            tenant = "isolated", scopeId = scope, revision = "r2", queue = "knowledge", broker = readerUri,
            admission = TaskCredential(iam.Settings, "Assistant", "source-sync", "Knowledge.Sync", null),
            data = TaskCredential(iam.Settings, "Assistant", "source-sync", "Knowledge.Sync", "Knowledge.Consume"),
            reconcileData = TaskCredential(iam.Settings, "Assistant", "source-sync", "Knowledge.Sync", "Knowledge.Reconcile"),
            worker = new { clientId = "source-sync", secret = consumeSecret },
            index = new { clientId = "version-index", secret },
            bases = new object[] { new
            {
                id = "manuals", name = "手册", policy = "current", include = Array.Empty<string>(), exclude = Array.Empty<string>(),
                rules = new object[] {
                    new { id = "folder", revision = 1, directory = new { id = parent, subtree = true } },
                    new { id = "tag", revision = 1, tags = new { match = "all", ids = new[] { tag } } }
                }
            }, new
            {
                id = "history", name = "原版",
                policy = new { @fixed = new Dictionary<Guid, Guid> { [file] = version } },
                include = new[] { file }, exclude = Array.Empty<string>(), rules = Array.Empty<object>()
            }}
        };
        var connectionString = new Npgsql.NpgsqlConnectionStringBuilder(site.Settings["ConnectionStrings:File"]);
        await using var create = new Npgsql.NpgsqlCommand("CREATE DATABASE source_knowledge", db);
        await create.ExecuteNonQueryAsync();
        var database = new UriBuilder("postgres", connectionString.Host!, connectionString.Port, "source_knowledge")
        {
            UserName = connectionString.Username, Password = connectionString.Password
        }.Uri.AbsoluteUri;
        Task<JsonElement> ConsumeAsync() => NodeSourceConsumer.ConsumeAsync(site, config, database);
        Task ReplayAsync(byte[] bytes, string? via = null) => channel.BasicPublishAsync(
            via ?? exchange, via == "" ? "knowledge" : "File.SourceChanged.v1", false,
            new BasicProperties { ContentType = "application/json" }, bytes).AsTask();

        await NodeSourceConsumer.ConsumeAsync(site, config, database, "start", "/file-qa-decisions 403");
        await PermitAsync(admin, sync, ["Knowledge.Sync", "Knowledge.Consume", "Knowledge.Reconcile"],
            machine: true, application: "Assistant");
        var first = await NodeSourceConsumer.ConsumeAsync(site, config, database, "start");
        Assert.Equal("applied", first.GetProperty("status").GetString());
        Assert.Equal(version, Assert.Single(first.GetProperty("members")[0].GetProperty("members")
            .EnumerateArray()).GetProperty("versionId").GetGuid());

        await ReplayAsync(events[0], "");
        Assert.Equal("rejected", (await ConsumeAsync()).GetProperty("status").GetString());
        Assert.Equal(0u, await channel.MessageCountAsync("knowledge"));
        var forged = JsonNode.Parse(events[0])!;
        forged["tenant"] = "other";
        await ReplayAsync(JsonSerializer.SerializeToUtf8Bytes(forged));
        Assert.Equal("rejected", (await ConsumeAsync()).GetProperty("status").GetString());
        Assert.Equal(0u, await channel.MessageCountAsync("knowledge"));
        await ReplayAsync(events[^1]);
        await PermitAsync(admin, role, ["VersionIndex", "IndexRevision"], machine: true);
        Assert.Equal(HttpStatusCode.Forbidden, (await direct.GetAsync(path + "/revision")).StatusCode);
        await NodeSourceConsumer.ConsumeAsync(site, config, database, expectedError: "/revision 403");
        await PermitAsync(admin, role, ["VersionIndex", "IndexRevision", "IndexMembers", "IndexMetadata", "IndexContent"], machine: true);
        var result = await ConsumeAsync();
        Assert.Equal("applied", result.GetProperty("status").GetString());
        var match = Assert.Single(result.GetProperty("members")[0].GetProperty("members").EnumerateArray());
        Assert.Equal(2, match.GetProperty("sources").GetArrayLength());
        Assert.Equal(version, match.GetProperty("versionId").GetGuid());
        await ReplayAsync(events[^1]);
        var repeated = await ConsumeAsync();
        Assert.Equal("unchanged", repeated.GetProperty("status").GetString());
        Assert.True(JsonElement.DeepEquals(result.GetProperty("members"), repeated.GetProperty("members")));
        await ReplayAsync(events[0]);
        Assert.Equal("unchanged", (await ConsumeAsync()).GetProperty("status").GetString());

        // No events are dispatched during these changes.
        Task<JsonElement> PeriodicAsync() => NodeSourceConsumer.ConsumeAsync(site, config, database, "periodic");
        static JsonElement.ArrayEnumerator Members(JsonElement state) =>
            state.GetProperty("members")[0].GetProperty("members").EnumerateArray();
        await VersionPublication.RecycleAsync(site.FileScope(), file, restore: false);
        Assert.Empty(Members(await PeriodicAsync()));
        await VersionPublication.RecycleAsync(site.FileScope(), file, restore: true);
        Assert.Equal(version, Assert.Single(Members(await PeriodicAsync())).GetProperty("versionId").GetGuid());
        var newVersion = await VersionPublication.AppendAsync(site.FileScope(), file, 2, sample);
        var newer = await direct.GetFromJsonAsync<JsonElement>(path + "/revision");
        var now = await (await direct.PostAsJsonAsync(path + "/members", new { expected = newer }))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();
        var old = Assert.Single(now.GetProperty("items").EnumerateArray());
        Assert.False(old.TryGetProperty("current", out _));
        Assert.DoesNotContain(newVersion.ToString(), now.ToString());
        await DispatchAsync(worker);
        Assert.Empty((await ConsumeAsync()).GetProperty("members")[0].GetProperty("members").EnumerateArray());

        var item = Assert.Single((await site.Gateway.GetFromJsonAsync<JsonElement>(grants)).GetProperty("items").EnumerateArray());
        Assert.Equal(HttpStatusCode.NoContent,
            (await site.Gateway.DeleteAsync(grants + "/" + item.GetProperty("grantId").GetGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await direct.PostAsync(prefix + "index", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await direct.PostAsJsonAsync(path + "/members", new { expected })).StatusCode);
        await DispatchAsync(worker);
        result = await ConsumeAsync();
        Assert.Equal("applied", result.GetProperty("status").GetString());
        Assert.Empty(result.GetProperty("members")[0].GetProperty("members").EnumerateArray());
        Assert.Empty(result.GetProperty("members")[1].GetProperty("members").EnumerateArray());

        // Exit is not permanent deletion. Regrant the historical version without granting the newer one.
        var quality = await CreateRoleAsync(admin, "Quality");
        await PermitAsync(admin, quality, ["VersionQa"]);
        await Inspection.RunAsync<IdentityFixture>(iam.Settings, async services =>
        {
            var user = new IdentityUser(Guid.NewGuid(), "engineer", "engineer@example.org");
            Assert.True((await services.Users.CreateAsync(user, iam.Password)).Succeeded);
            Assert.True((await services.Users.AddToRoleAsync(user, "Quality")).Succeeded);
        });
        using var engineer = await site.SignInAsync("engineer");
        Task<JsonElement> ResolveAsync() => NodeSourceConsumer.ConsumeAsync(site, config, database, "resolve", user: engineer);
        async Task PausedAsync() => Assert.Equal("paused", (await ResolveAsync()).GetProperty("status").GetString());
        (await site.Gateway.PostAsJsonAsync(grants, target)).EnsureSuccessStatusCode();
        await PausedAsync();
        await VersionPublication.CopyPageAsync(site.FileScope(), sample, role);
        await DispatchAsync(worker);
        var gap = await ConsumeAsync();
        Assert.True(gap.GetProperty("reconciled").GetBoolean());
        Assert.Empty(Members(gap));
        Assert.Equal(version, Assert.Single(gap.GetProperty("members")[1].GetProperty("members").EnumerateArray())
            .GetProperty("versionId").GetGuid());
        Assert.Empty((await ResolveAsync()).GetProperty("versions").EnumerateArray());
        (await site.Gateway.PostAsJsonAsync(grants, target with { roleId = quality, purpose = "qa" })).EnsureSuccessStatusCode();
        var stable = await PeriodicAsync();
        async Task VisibleAsync() => Assert.Equal(version, Assert.Single((await ResolveAsync())
            .GetProperty("versions").EnumerateArray()).GetProperty("versionId").GetGuid());
        await VisibleAsync();
        var pages = 0;
        await NodeSourceConsumer.ConsumeAsync(site, config, database, "start", "/members 503", async response =>
        {
            if (response.RequestMessage!.Method != HttpMethod.Post) return;
            var current = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(++pages, current.GetProperty("page").GetInt32());
            if (pages == 1)
            {
                Assert.False(current.GetProperty("complete").GetBoolean());
                Assert.Equal(100, current.GetProperty("items").GetArrayLength());
                Assert.Equal("manual 1", await direct.GetStringAsync($"{filePath}/versions/{version}/index/content"));
                Assert.Equal(HttpStatusCode.NotFound,
                    (await direct.GetAsync($"{filePath}/versions/{newVersion}/index/content")).StatusCode);
                Assert.Equal(HttpStatusCode.NoContent, (await engineer.PostAsync(prefix + "qa", null)).StatusCode);
                return;
            }
            Assert.True(current.GetProperty("complete").GetBoolean());
            response.StatusCode = HttpStatusCode.ServiceUnavailable;
        });
        Assert.Equal(2, pages);
        await PausedAsync();
        var recovered = await PeriodicAsync();
        Assert.Equal(stable.GetProperty("revision").GetInt64(), recovered.GetProperty("previousRevision").GetInt64());
        Assert.True(JsonElement.DeepEquals(stable.GetProperty("members"), recovered.GetProperty("members")));
        await VisibleAsync();

        // Change the real current version between the two pages. The existing cursor must fail.
        Guid replacement = Guid.Empty;
        await NodeSourceConsumer.ConsumeAsync(site, config, database, "start", "/members 409", async response =>
        {
            if (response.RequestMessage!.Method == HttpMethod.Post && response.IsSuccessStatusCode)
                replacement = await VersionPublication.AppendAsync(site.FileScope(), file, 3, sample);
        });
        Assert.NotEqual(Guid.Empty, replacement);
        await PausedAsync();
        var corrected = await PeriodicAsync();
        Assert.Empty(Members(corrected));
        Assert.DoesNotContain(replacement.ToString(), corrected.ToString());
        await VisibleAsync();

        // No File change: a role change after the terminal page must still invalidate that page.
        await NodeSourceConsumer.ConsumeAsync(site, config, database, "start", "/revision 200", async response =>
        {
            if (response.RequestMessage!.Method == HttpMethod.Post &&
                (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("complete").GetBoolean())
                await PermitAsync(admin, role, ["VersionIndex", "IndexRevision", "IndexMembers", "IndexMetadata", "IndexContent"],
                    machine: true, hide: "name");
        });
        await PausedAsync();
        var hidden = await PeriodicAsync();
        Assert.Equal(corrected.GetProperty("revision").GetInt64(), hidden.GetProperty("revision").GetInt64());
        Assert.NotEqual(corrected.GetProperty("authorizationVersion").GetString(),
            hidden.GetProperty("authorizationVersion").GetString());
        Assert.False(Assert.Single(hidden.GetProperty("members")[1].GetProperty("members").EnumerateArray())
            .TryGetProperty("name", out _));
        await VisibleAsync();
        await PermitAsync(admin, quality, ["VersionPreview"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await engineer.PostAsync(prefix + "qa", null)).StatusCode);
        Assert.Empty((await ResolveAsync()).GetProperty("versions").EnumerateArray());
        var audit = await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        Assert.Contains(audit!, row => row.GetProperty("action").GetString() == "MachineAllowed");
    }

    private static async Task<Guid> CreateAsync(HttpClient writer, string path, object input) =>
        (await (await writer.PostAsJsonAsync(path, input)).EnsureSuccessStatusCode().Content
            .ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

    internal static string TaskCredential(IConfiguration settings, string app, string client, string task, string? operation)
    {
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var executor = settings.GetSection("Authorization:MachineExecutors:" + (operation ?? task));
        executor["Stage"] = "task";
        executor["Application"] = app;
        executor["ClientId"] = client;
        executor["Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
        if (operation == null) executor["TaskApi"] = task;
        else
        {
            executor["FileQaProfile"] = "taskData";
            executor["Admission"] = task;
            executor["Operations:0"] = operation;
        }
        return secret;
    }

    private static async Task PublishModuleAsync(AdminFixture iam, string app, string module, string file, string baseline)
    {
        var template = JsonNode.Parse(await System.IO.File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "TestData", file + ".json")))!;
        template["baseRevision"] = baseline;
        foreach (var api in template["apis"]!.AsArray())
        {
            Assert.False(api!["enabled"]!.GetValue<bool>());
            api["enabled"] = module != "FileRead" ||
                api["code"]!.GetValue<string>() is "FileRead.IndexMetadata" or "FileRead.IndexContent";
        }
        using var publisher = ManifestTests.Publisher(iam, file, module, app);
        var result = await publisher.PutAsJsonAsync($"/authorization/v1/applications/{app}/modules/{module}/manifest", template);
        Assert.True(result.IsSuccessStatusCode, await result.Content.ReadAsStringAsync());
    }
}
