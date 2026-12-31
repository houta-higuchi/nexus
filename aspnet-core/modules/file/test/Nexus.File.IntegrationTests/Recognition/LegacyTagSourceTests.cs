using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nexus.File.EntityFrameworkCore;
using Nexus.File.IntegrationTests.Fixtures;
using Nexus.File.Permissions;
using Nexus.File.Recognition.Authorization;
using Nexus.File.Recognition;
using Nexus.File.Tags;
using Nexus.File.Tasks;
using Nexus.File.Worker;
using Npgsql;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using Xunit;

namespace Nexus.File.IntegrationTests.Recognition;

public sealed class LegacyTagSourceTests : FileApiTestBase
{
    private const string Tags = "/api/file/tags";
    private const string Files = "/api/file/files";
    private static readonly Guid Alice = Guid.Parse("fb891192-04ca-4529-95bb-917c5ffc2094");

    public LegacyTagSourceTests()
    {
    }

    protected override async Task MigrateAsync()
    {
        await using var db = new FileDbContextFactory().CreateDbContext([]);
        db.Database.SetConnectionString(_environment.Settings["ConnectionStrings:File"]);
        var previous = db.Database.GetMigrations()
            .TakeWhile(id => !id.EndsWith("_LegacyTagSources", StringComparison.Ordinal)).Last();
        await db.Database.MigrateAsync(previous);
    }

    private async Task<JsonElement> GetAsync(string path) => await ReadAsync(await _client.GetAsync(path));

    private async Task<Guid> PostAsync(string path, object body) =>
        (await ReadAsync(await _client.PostAsJsonAsync(path, body))).GetProperty("id").GetGuid();

    private async Task<object?> SqlAsync(string sql)
    {
        await using var db = new NpgsqlConnection(_environment.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        await using var query = new NpgsqlCommand(sql, db);
        return await query.ExecuteScalarAsync();
    }

    [Fact]
    public async Task Protected_source_keeps_the_conflict_list_before_any_merge_reservation()
    {
        Login("alice");
        var root = await PostAsync("/api/file/directories", new { name = "历史" });
        var source = await PostAsync(Tags, new { name = "Old", type = "Normal" });
        var target = await PostAsync(Tags, new { name = "New", type = "Normal" });
        await UploadAsync("old", new { tags = new[] { new { name = "Old" } } });
        var rule = await PostAsync("/api/file/archive-rules", new
            { name = "冲突", rootDirectoryId = root, tagIds = new[] { source, target }, isEnabled = false });
        await base.MigrateAsync();

        var response = await ReadAsync(await _client.PostAsync($"{Tags}/{source}/merge/{target}", null),
            HttpStatusCode.Conflict);
        var error = response.GetProperty("error");
        Assert.Equal("Nexus.File:TagMergeConflict", error.GetProperty("code").GetString());
        var conflict = Assert.Single(error.GetProperty("data").GetProperty("conflicts").EnumerateArray());
        Assert.Equal(rule, conflict.GetProperty("id").GetGuid());
        Assert.False(conflict.GetProperty("isEnabled").GetBoolean());
    }

    [Fact]
    public async Task Migration_preserves_tags_search_archive_sources_revision_and_history_including_disabled_values()
    {
        Login("alice");
        var root = await PostAsync("/api/file/directories", new { name = "历史" });
        var tag = await PostAsync(Tags, new { name = "Report", type = "Normal" });
        var category = await PostAsync(Tags, new { name = "Work", type = "Category" });
        var value = await PostAsync($"{Tags}/{category}/values", new { value = "WO1" });
        await PostAsync("/api/file/archive-rules", new { name = "报告", rootDirectoryId = root, tagIds = new[] { tag }, isEnabled = true });
        object[] tags = [new { name = "Report" }, new { name = "Work", value = "WO1" }, new { name = "Work", value = "wo1" }];
        var file = (await UploadAsync("report", new { tags, directoryId = root })).GetProperty("fileId").GetGuid();
        var path = $"{Files}/{file}";
        await ReadAsync(await _client.PatchAsJsonAsync($"{Tags}/{category}/values/{value}", new { isEnabled = false }));

        var settings = _environment.Settings;
        settings["File:Worker:Groups:Archive"] = "1";
        settings["File:Worker:PollMilliseconds"] = "100";
        using var worker = await FileWorker.CreateAsync([], settings);
        await worker.StartAsync();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            while ((await GetAsync(path + "/sources")).GetProperty("total").GetInt32() != 2)
                await Task.Delay(100, timeout.Token);
        }
        finally
        {
            await worker.StopAsync();
        }

        var detail = await GetAsync(path);
        var sources = await GetAsync(path + "/sources");
        var search = await GetAsync(Files + "?tag=Report&tag=Work:WO1");
        Assert.Equal(1, search.GetProperty("total").GetInt32());
        Assert.Equal(1, detail.GetProperty("tagRevision").GetInt64());
        Assert.Single(detail.GetProperty("tags").EnumerateArray(), t => !t.GetProperty("isEnabled").GetBoolean());
        var logCount = await SqlAsync("""SELECT count(*) FROM "FileOperationLogs" """);
        var tasks = await SqlAsync("""SELECT count(*) FROM "FileTasks" """);

        await base.MigrateAsync();

        Assert.Equal(3L, await SqlAsync("""
            SELECT count(*) FROM "LegacyTagSources" s JOIN "FileTags" t ON t."Id" = s."FileTagId"
            WHERE t."FileId" = s."FileId" AND t."TagId" = s."TagId" AND t."TagValueId" IS NOT DISTINCT FROM s."TagValueId"
                AND s."TagRevision" = 1 AND s."WithdrawnAt" IS NULL
            """));
        Assert.Equal(2L, await SqlAsync("""
            SELECT count(*) FROM "LegacyTagSources" s JOIN "TagValues" v ON v."Id" = s."TagValueId"
            WHERE v."ScopeId" IS NULL AND v."Value" IN ('WO1', 'wo1')
            """));
        Assert.True(JsonElement.DeepEquals(detail, await GetAsync(path)));
        Assert.True(JsonElement.DeepEquals(sources, await GetAsync(path + "/sources")));
        Assert.True(JsonElement.DeepEquals(search, await GetAsync(Files + "?tag=Report&tag=Work:WO1")));
        Assert.Equal(logCount, await SqlAsync("""SELECT count(*) FROM "FileOperationLogs" """));
        Assert.Equal(tasks, await SqlAsync("""SELECT count(*) FROM "FileTasks" """));
    }

    [Fact]
    public async Task Retry_does_not_relabel_new_links_and_only_explicit_edits_withdraw_old_protection()
    {
        Login("alice");
        var first = await PostAsync(Tags, new { name = "First", type = "Normal" });
        var second = await PostAsync(Tags, new { name = "Second", type = "Normal" });
        var tags = new[] { new { name = "First" } };
        var file = (await UploadAsync("old", new { tags })).GetProperty("fileId").GetGuid();
        var path = $"{Files}/{file}";
        await base.MigrateAsync();
        await UploadAsync("new", new { tags });
        await base.MigrateAsync();
        Assert.Equal(1L, await SqlAsync("""SELECT count(*) FROM "LegacyTagSources" """));

        var same = await ReadAsync(await _client.PutAsJsonAsync(path + "/tags", new { tagRevision = 1, tags }));
        Assert.Equal(1, same.GetProperty("tagRevision").GetInt64());
        Assert.Equal(1L, await SqlAsync("""SELECT count(*) FROM "LegacyTagSources" WHERE "WithdrawnAt" IS NULL"""));

        foreach (var sql in new[]
        {
            $"""UPDATE "FileTags" SET "TagId" = '{second}' WHERE "FileId" = '{file}'""",
            $"""DELETE FROM "FileTags" WHERE "FileId" = '{file}'"""
        })
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => SqlAsync(sql));
            Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
        }
        var edit = new { tagRevision = 1, tags = new[] { new { name = "Second" } } };
        var changed = await ReadAsync(await _client.PutAsJsonAsync(path + "/tags", edit));
        Assert.Equal(2, changed.GetProperty("tagRevision").GetInt64());
        Assert.Equal(second, Assert.Single(changed.GetProperty("tags").EnumerateArray()).GetProperty("tagId").GetGuid());
        await ReadAsync(await _client.PutAsJsonAsync(path + "/tags", edit), HttpStatusCode.Conflict);
        await ReadAsync(await _client.PutAsJsonAsync(path + "/tags", new { tagRevision = 2, tags }));
        await base.MigrateAsync();
        Assert.Equal(1L, await SqlAsync("""SELECT count(*) FROM "LegacyTagSources" """));
        Assert.Equal(Alice, await SqlAsync($"""
            SELECT "WithdrawnBy" FROM "LegacyTagSources" WHERE "FileId" = '{file}' AND "TagId" = '{first}'
                AND "WithdrawnAt" IS NOT NULL
            """));
    }

    private SourceGrant? _grant;
    private RemovalDecisions? _decisions;

    protected override void ConfigureApi(IServiceCollection services)
    {
        if (_grant != null) services.AddSingleton<ILegacyTagSourceGrant>(_grant);
        if (_decisions != null)
            services.AddHttpClient("FileAuthorization").ConfigurePrimaryHttpMessageHandler(() => _decisions);
    }

    private sealed class SourceGrant : ILegacyTagSourceGrant
    {
        public (Guid Actor, Guid File, Guid Version, Guid Tag, Guid? Value)? Allowed;
        public bool Offline;

        public SourceGrant()
        {
        }

        public Task<bool> CanReadAsync(Guid actor, Guid fileId, Guid versionId, Guid tagId, Guid? tagValueId, CancellationToken ct)
        {
            if (Offline) throw new HttpRequestException();
            return Task.FromResult(Allowed == (actor, fileId, versionId, tagId, tagValueId));
        }
    }

    [Fact]
    public async Task Local_read_checks_current_grant_per_value_and_cannot_follow_stale_or_deleted_files()
    {
        Login("alice");
        var tag = await PostAsync(Tags, new { name = "Work", type = "Category" });
        var value = await PostAsync($"{Tags}/{tag}/values", new { value = "X" });
        var other = await PostAsync($"{Tags}/{tag}/values", new { value = "Y" });
        var tags = new[] { new { name = "Work", value = "X" }, new { name = "Work", value = "Y" } };
        var upload = await UploadAsync("original", new { tags });
        var file = upload.GetProperty("fileId").GetGuid();
        var version = upload.GetProperty("versionId").GetGuid();
        await base.MigrateAsync();

        var endpoints = _services.GetRequiredService<EndpointDataSource>().Endpoints;
        var controllers = endpoints.Select(e => e.Metadata.GetMetadata<ControllerActionDescriptor>()?.ControllerTypeInfo)
            .OfType<Type>().ToArray();
        Assert.NotEmpty(controllers);
        Assert.DoesNotContain(controllers, typeof(ILegacyTagSourceAppService).IsAssignableFrom);

        var user = Guid.NewGuid();
        var identity = new ClaimsIdentity([new Claim(AbpClaimTypes.UserId, user.ToString())], "InProcess");
        using (var closed = _services.CreateScope())
        {
            var verified = new ClaimsIdentity(identity);
            verified.AddClaim(FileAccessGrant.Verified(user));
            using var actor = closed.ServiceProvider.GetRequiredService<ICurrentPrincipalAccessor>()
                .Change(new ClaimsPrincipal(verified));
            var denied = closed.ServiceProvider.GetRequiredService<ILegacyTagSourceAppService>();
            await Assert.ThrowsAsync<AbpAuthorizationException>(() => denied.GetAsync(file, version, 1, tag, value, default));
        }

        _grant = new SourceGrant();
        var permitted = await StartApiAsync();
        using var scope = permitted.Services.CreateScope();
        var audit = new AuditCapture();
        scope.ServiceProvider.GetRequiredService<ILoggerFactory>().AddProvider(audit);
        var service = scope.ServiceProvider.GetRequiredService<ILegacyTagSourceAppService>();
        var principal = scope.ServiceProvider.GetRequiredService<ICurrentPrincipalAccessor>();
        using var current = principal.Change(new ClaimsPrincipal(identity));
        Task<LegacyTagSourceDto?> ReadAsync(Guid id) => service.GetAsync(file, version, 1, tag, id, default);

        _grant.Allowed = (user, file, version, tag, value);
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => ReadAsync(value));
        identity.AddClaim(FileAccessGrant.Verified(user));
        var source = Assert.IsType<LegacyTagSourceDto>(await ReadAsync(value));
        Assert.Equal("Legacy", source.Kind);
        Assert.True(source.IsProtected);
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => ReadAsync(other));
        _grant.Allowed = null;
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => ReadAsync(value));
        _grant.Offline = true;
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => ReadAsync(value));

        Assert.Contains(audit.Entries, line => line.Contains("Legacy tag source read Allowed"));
        Assert.Contains(audit.Entries, line => line.Contains("Legacy tag source read Denied"));
        Assert.Contains(audit.Entries, line => line.Contains("Legacy tag source read Unavailable"));
        _grant.Offline = false;
        _grant.Allowed = (user, file, version, tag, value);
        Assert.Null(await service.GetAsync(file, version, 2, tag, value, default));
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{Files}/{file}")).StatusCode);
        Assert.Null(await ReadAsync(value));
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync($"/api/file/recycle-bin/{file}/restore", null)).StatusCode);
        Assert.NotNull(await ReadAsync(value));
        await UploadAsync("revision", new { fileId = file, baseVersion = 1 });
        Assert.Null(await ReadAsync(value));
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{Files}/{file}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"/api/file/recycle-bin/{file}")).StatusCode);
        Assert.Equal(0L, await SqlAsync("""SELECT count(*) FROM "LegacyTagSources" """));
    }

    [Theory]
    [InlineData(FileTaskGroup.BatchFiles)]
    [InlineData(FileTaskGroup.MergeTags)]
    public async Task Background_work_with_an_actor_cannot_replace_an_unrelated_protected_value(FileTaskGroup group)
    {
        Login("alice");
        await PostAsync(Tags, new { name = "Old", type = "Normal" });
        await PostAsync(Tags, new { name = "New", type = "Normal" });
        var file = (await UploadAsync("old", new { tags = new[] { new { name = "Old" } } })).GetProperty("fileId").GetGuid();
        await base.MigrateAsync();
        if (group == FileTaskGroup.MergeTags)
        {
            var source = await PostAsync(Tags, new { name = "Source", type = "Normal" });
            var target = await PostAsync(Tags, new { name = "Target", type = "Normal" });
            await ReadAsync(await _client.PostAsync($"{Tags}/{source}/merge/{target}", null), HttpStatusCode.Accepted);
        }
        else
        {
            var input = new { operation = "AddTags", fileIds = new[] { file }, tags = new[] { new { name = "New" } } };
            await ReadAsync(await _client.PostAsJsonAsync("/api/file/tasks/batch", input), HttpStatusCode.Accepted);
        }
        using var scope = _services.CreateScope();
        var queue = scope.ServiceProvider.GetRequiredService<FileTaskQueue>();
        var tags = scope.ServiceProvider.GetRequiredService<FileTagManager>();
        var task = Assert.Single(await queue.ClaimAsync(group, 1, TimeSpan.FromMinutes(1), default));
        Assert.NotNull(task.CreatorId);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => queue.CommitAsync(task,
            ct => tags.ReplaceAsync(file, 1, [("New", null)], ct), default));
        Assert.Equal(PostgresErrorCodes.CheckViolation, Assert.IsType<PostgresException>(error.GetBaseException()).SqlState);
        var detail = await GetAsync($"{Files}/{file}");
        Assert.Equal(1, detail.GetProperty("tagRevision").GetInt64());
        Assert.Equal("Old", Assert.Single(detail.GetProperty("tags").EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal(0L, await SqlAsync("""SELECT count(*) FROM "LegacyTagSources" WHERE "WithdrawnAt" IS NOT NULL"""));
        Assert.Equal(0L, await SqlAsync("""SELECT count(*) FROM "FileOperationLogs" WHERE "Operation" = 'TagRemoved' """));
    }

    private async Task<JsonElement> WaitForTaskAsync(string path, string expected)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        while (true)
        {
            var task = await GetAsync(path);
            var status = task.GetProperty("status").GetString();
            if (status is "Completed" or "Failed")
            {
                Assert.True(status == expected, task.ToString());
                return task;
            }
            await Task.Delay(100, timeout.Token);
        }
    }

    [Theory]
    [InlineData("MergeTags")]
    [InlineData("RemoveTags")]
    public async Task Unverified_tasks_cannot_withdraw_protection_or_reserve_an_active_source(string operation)
    {
        Login("alice");
        var source = await PostAsync(Tags, new { name = "Old", type = "Normal" });
        var target = await PostAsync(Tags, new { name = "New", type = "Normal" });
        var tags = new[] { new { name = "Old" } };
        var file = (await UploadAsync("old", new { tags })).GetProperty("fileId").GetGuid();
        await base.MigrateAsync();
        var before = await GetAsync($"{Files}/{file}");
        if (operation == "MergeTags")
        {
            var count = await SqlAsync("""SELECT count(*) FROM "FileTasks" """);
            var error = await ReadAsync(await _client.PostAsync($"{Tags}/{source}/merge/{target}", null), HttpStatusCode.Conflict);
            Assert.Equal("Nexus.File:TagInUse", error.GetProperty("error").GetProperty("code").GetString());
            Assert.Equal(count, await SqlAsync("""SELECT count(*) FROM "FileTasks" """));
            await UploadAsync("still available", new { tags });
        }
        else
        {
            var receipt = await ReadAsync(await _client.PostAsJsonAsync("/api/file/tasks/batch",
                new { operation, fileIds = new[] { file }, tags }), HttpStatusCode.Accepted);
            var path = $"/api/file/tasks/{receipt.GetProperty("taskId").GetGuid()}";
            var settings = _environment.Settings;
            settings["File:Worker:Groups:BatchFiles"] = "1";
            settings["File:Worker:PollMilliseconds"] = "100";
            using var worker = await FileWorker.CreateAsync([], settings);
            await worker.StartAsync();
            try
            {
                var failed = await WaitForTaskAsync(path, "Failed");
                Assert.Equal(1, failed.GetProperty("failed").GetInt32());
                var failure = Assert.Single((await GetAsync(path + "/failures")).GetProperty("items").EnumerateArray());
                Assert.Equal("Nexus.File:BatchDenied", failure.GetProperty("error").GetString());
                Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync(path + "/retry", null)).StatusCode);
                Assert.Equal(1, (await WaitForTaskAsync(path, "Failed")).GetProperty("retryCount").GetInt32());
            }
            finally
            {
                await worker.StopAsync();
            }
        }
        Assert.True(JsonElement.DeepEquals(before, await GetAsync($"{Files}/{file}")));
        Assert.Equal(1L, await SqlAsync("""SELECT count(*) FROM "LegacyTagSources" WHERE "WithdrawnAt" IS NULL"""));
        Assert.Equal(0L, await SqlAsync("""SELECT count(*) FROM "FileOperationLogs" WHERE "Operation" = 'TagRemoved' """));
    }

    private sealed class RemovalDecisions : HttpMessageHandler, IFileBatchGrants
    {
        private readonly Guid _file;
        public bool Revoked;

        public RemovalDecisions(Guid file)
        {
            _file = file;
        }

        public Task<IReadOnlyCollection<Guid>?> ResolveAsync(Guid actor, BatchFilesInput request, CancellationToken ct)
        {
            Assert.Equal(Alice, actor);
            Assert.Equal("RemoveTags", request.Operation);
            Assert.Equal(_file, Assert.Single(request.FileIds!));
            Assert.Equal("Old", Assert.Single(request.Tags!).Name);
            return Task.FromResult<IReadOnlyCollection<Guid>?>([_file]);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var input = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
            var api = input.GetProperty("api").GetString();
            var stage = input.GetProperty("stage").GetString();
            Assert.True(api is "Batch.RemoveTags" or "Run.RemoveTags");
            if (stage == "task" && Revoked) return new HttpResponseMessage(HttpStatusCode.Forbidden);
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { schemaVersion = "1.0", stage, api, operation = api,
                    revision = "r1", decisionId = "test", snapshot = "current", plans = Array.Empty<object>() })
            };
            if (api == "Run.RemoveTags")
            {
                response.Headers.Add("X-Nexus-Task-Id", request.Headers.GetValues("X-Nexus-Task-Id").Single());
                response.Headers.Add("X-Nexus-Task-Actor", Alice.ToString());
                if (stage == "service") response.Headers.Add("X-Nexus-Task-Proof", "isolated-delegation");
            }
            return response;
        }
    }

    [Fact]
    public async Task Controlled_removal_rechecks_delegation_on_execution_and_retry_and_audits_the_selected_value()
    {
        Login("alice");
        await PostAsync(Tags, new { name = "Old", type = "Normal" });
        var keep = await PostAsync(Tags, new { name = "Keep", type = "Normal" });
        var tags = new[] { new { name = "Old" }, new { name = "Keep" } };
        var file = (await UploadAsync("old", new { tags })).GetProperty("fileId").GetGuid();
        await base.MigrateAsync();
        var settings = _environment.Settings;
        settings["File:Authorization:Authority"] = "https://iam.example.test/";
        settings["File:Authorization:Revision"] = "r1";
        foreach (var key in new[] { "Service", "Submit:RemoveTags", "Worker:RemoveTags" })
            settings["File:Authorization:" + key] = Guid.NewGuid().ToString("N");
        _decisions = new RemovalDecisions(file);
        var api = await StartApiAsync();
        _client.Dispose();
        _client = api.GetTestClient();
        Login("alice");
        var receipt = await ReadAsync(await _client.PostAsJsonAsync("/api/file/tasks/batch",
            new { operation = "RemoveTags", fileIds = new[] { file }, tags = new[] { new { name = "Old" } } }),
            HttpStatusCode.Accepted);
        var path = $"/api/file/tasks/{receipt.GetProperty("taskId").GetGuid()}";
        settings["File:Worker:Groups:BatchFiles"] = "1";
        settings["File:Worker:PollMilliseconds"] = "100";
        _decisions.Revoked = true;
        using var worker = await FileWorker.CreateAsync([], settings, configure: services =>
        {
            services.AddSingleton<IFileBatchGrants>(_decisions);
            services.AddHttpClient("FileAuthorization").ConfigurePrimaryHttpMessageHandler(() => _decisions);
        });
        await worker.StartAsync();
        try
        {
            Assert.Equal("Nexus.File:BatchDenied", (await WaitForTaskAsync(path, "Failed")).GetProperty("lastError").GetString());
            Assert.Equal(1, (await GetAsync($"{Files}/{file}")).GetProperty("tagRevision").GetInt64());
            Assert.Equal(2L, await SqlAsync("""SELECT count(*) FROM "LegacyTagSources" WHERE "WithdrawnAt" IS NULL"""));
            Assert.Equal(0L, await SqlAsync("""SELECT count(*) FROM "FileOperationLogs" WHERE "Operation" = 'TagRemoved' """));
            _decisions.Revoked = false;
            Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync(path + "/retry", null)).StatusCode);
            Assert.Equal(1, (await WaitForTaskAsync(path, "Completed")).GetProperty("retryCount").GetInt32());
        }
        finally
        {
            await worker.StopAsync();
        }

        var detail = await GetAsync($"{Files}/{file}");
        Assert.Equal(2, detail.GetProperty("tagRevision").GetInt64());
        Assert.Equal("Keep", Assert.Single(detail.GetProperty("tags").EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal(keep, await SqlAsync("""SELECT "TagId" FROM "LegacyTagSources" WHERE "WithdrawnAt" IS NULL"""));
        Assert.Equal(1L, await SqlAsync($"""
            SELECT count(*) FROM "LegacyTagSources" s JOIN "FileOperationLogs" l
              ON l."FileId" = s."FileId" AND l."RelatedId" = s."TagId" AND l."ActorId" = s."WithdrawnBy"
            WHERE s."WithdrawnBy" = '{Alice}' AND s."WithdrawnAt" IS NOT NULL AND l."Operation" = 'TagRemoved'
            """));
    }

    [Fact]
    public async Task Migration_waits_only_for_merges_with_remaining_source_links_and_retries_without_data_loss()
    {
        Login("alice");
        var source = await PostAsync(Tags, new { name = "Old", type = "Normal" });
        var target = await PostAsync(Tags, new { name = "New", type = "Normal" });
        var file = (await UploadAsync("old", new { tags = new[] { new { name = "Old" } } })).GetProperty("fileId").GetGuid();
        var merge = Guid.NewGuid();
        using (var scope = _services.CreateScope())
        {
            var services = scope.ServiceProvider;
            using var unit = services.GetRequiredService<IUnitOfWorkManager>().Begin(true, true);
            var tags = services.GetRequiredService<ITagRepository>();
            (await tags.LockAsync(source, default)).Reserve(merge, true);
            (await tags.LockAsync(target, default)).Reserve(merge, false);
            await services.GetRequiredService<IRepository<FileTask, Guid>>().InsertAsync(FileTask.MergeTags(merge, source, target));
            await unit.CompleteAsync();
        }
        var before = await GetAsync($"{Files}/{file}");
        var tasks = await SqlAsync("""SELECT count(*) FROM "FileTasks" """);
        var history = await SqlAsync("""SELECT count(*) FROM "FileOperationLogs" """);
        var error = await Assert.ThrowsAsync<PostgresException>(() => base.MigrateAsync());
        Assert.Equal(PostgresErrorCodes.RaiseException, error.SqlState);
        Assert.Equal("Drain pending tag transfers before migration", error.MessageText);
        Assert.True(JsonElement.DeepEquals(before, await GetAsync($"{Files}/{file}")));
        Assert.Equal(tasks, await SqlAsync("""SELECT count(*) FROM "FileTasks" """));
        Assert.Equal(history, await SqlAsync("""SELECT count(*) FROM "FileOperationLogs" """));
        Assert.True((bool)(await SqlAsync("""SELECT to_regclass('"LegacyTagSources"') IS NULL"""))!);

        var settings = _environment.Settings;
        settings["File:Worker:Groups:MergeTags"] = "1";
        settings["File:Worker:PollMilliseconds"] = "100";
        using var worker = await FileWorker.CreateAsync([], settings);
        await worker.StartAsync();
        try
        {
            await WaitForTaskAsync($"/api/file/tasks/{merge}", "Completed");
        }
        finally
        {
            await worker.StopAsync();
        }

        await base.MigrateAsync();
        Assert.Equal(target, await SqlAsync("""SELECT "TagId" FROM "LegacyTagSources" """));
        Assert.Equal(2L, await SqlAsync("""SELECT "TagRevision" FROM "LegacyTagSources" """));
    }
}
