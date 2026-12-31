using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.IntegrationTests.Fixtures;
using Nexus.File.Tasks;
using Nexus.File.Worker;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using Xunit;

namespace Nexus.File.IntegrationTests.Archives;

public sealed class ArchiveTests : FileApiTestBase
{
    protected override Task ConfigureStorageAsync() => TransferStorage.ConfigureAsync(_environment.Settings);

    private const string Rules = "/api/file/archive-rules";
    private const string Tags = "/api/file/tags";
    private const string Directories = "/api/file/directories";
    private const string Files = "/api/file/files";

    public ArchiveTests()
    {
    }

    private static Guid Id(JsonElement item) => item.GetProperty("id").GetGuid();

    private async Task<Guid> FolderAsync(string name, Guid? parentId = null) =>
        Id(await ReadAsync(await _client.PostAsJsonAsync(Directories, new { name, parentId })));

    private async Task<Guid> TagAsync(string name, string type = "Normal") =>
        Id(await ReadAsync(await _client.PostAsJsonAsync(Tags, new { name, type })));

    private async Task<Guid> RuleAsync(Guid rootDirectoryId, Guid[] tagIds, bool isEnabled = true) =>
        Id(await ReadAsync(await _client.PostAsJsonAsync(Rules, new { name = "规则", rootDirectoryId, tagIds, isEnabled })));

    private async Task<JsonElement[]> ListAsync(string url) =>
        (await ReadAsync(await _client.GetAsync(url))).GetProperty("items").EnumerateArray().ToArray();

    private async Task<List<FileTask>> TasksAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        using var unit = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin(true, false);
        return await scope.ServiceProvider.GetRequiredService<IRepository<FileTask, Guid>>().GetListAsync();
    }

    [Fact]
    public async Task Blocked_recalculation_defers_one_file_and_continues_the_page()
    {
        Login("alice");
        var root = await FolderAsync("文件");
        var tag = await TagAsync("条码", "Category");
        var first = await UploadTaggedAsync(new { name = "条码", value = "A" });
        var second = await UploadTaggedAsync(new { name = "条码", value = "B" });
        await RunWorkerAsync();
        var deleting = await FolderAsync("A", root);
        await using var db = new Npgsql.NpgsqlConnection(_environment.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        await using var seed = new Npgsql.NpgsqlCommand($"""
            INSERT INTO "Directories" ("Id","ParentId","Name","CreationSource","CreationTime")
            SELECT gen_random_uuid(), '{deleting}', n::text, 'Manual', now() FROM generate_series(1,501) n
            """, db);
        await seed.ExecuteNonQueryAsync();
        await ReadAsync(await _client.DeleteAsync($"{Directories}/{deleting}?confirm=true"));
        var deletion = (await TasksAsync()).Single(t => t.TargetId == deleting);
        const string jobs = "/api/file/tasks";
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync($"{jobs}/{deletion.Id}/pause", null)).StatusCode);
        var rule = await RuleAsync(root, [tag]);
        _environment.Settings["File:Worker:Groups:Recalculate"] = "1";
        _environment.Settings["File:Worker:Groups:Archive"] = "0";
        using var worker = await FileWorker.CreateAsync([], _environment.Settings);
        await worker.StartAsync();
        try
        {
            await WaitAsync(ts => ts.Any(t => t.TargetId == rule && (t.RetryCount > 0 || t.Status == "Completed")));
            Assert.Single(await SourcesAsync(second));
            Assert.Empty(await SourcesAsync(first));
            var recalc = (await TasksAsync()).Single(t => t.TargetId == rule);
            var failure = Assert.Single(await ListAsync($"{jobs}/{recalc.Id}/failures"));
            Assert.Equal(first, failure.GetProperty("fileId").GetGuid());
            Assert.Single(await TasksAsync(), t => t.TargetId == first && t.Status == "Pending");
        }
        finally
        {
            await worker.StopAsync();
        }
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync($"{jobs}/{deletion.Id}/resume", null)).StatusCode);
        _environment.Settings["File:Worker:Groups:BatchFiles"] = "1";
        _environment.Settings["File:Worker:Groups:Archive"] = "1";
        await RunWorkerAsync();
        Assert.Single(await SourcesAsync(first));
        Assert.Single(await SourcesAsync(second));
    }

    [Fact]
    public async Task Empty_candidate_page_does_not_finish_recalculation()
    {
        Login("alice");
        var root = await FolderAsync("报告");
        var tag = await TagAsync("已确认");
        var ids = new List<Guid>();
        for (var i = 0; i < 2; i++) ids.Add(await UploadTaggedAsync(new { name = "已确认" }));
        ids.Sort();
        await RunWorkerAsync();
        var rule = await RuleAsync(root, [tag]);
        // 固定首个候选已进回收站、但候选快照仍含其 ID 的场景。
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{Files}/{ids[0]}")).StatusCode);
        await using var db = new Npgsql.NpgsqlConnection(_environment.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        await using var seed = new Npgsql.NpgsqlCommand($"""
            INSERT INTO "ArchiveExceptions" ("RuleId","FileId","Revision","TagRevision","Error","TaskId")
            VALUES ('{rule}','{ids[0]}',1,1,'stale',gen_random_uuid())
            """, db);
        await seed.ExecuteNonQueryAsync();
        _environment.Settings["File:Worker:Archive:BatchSize"] = "1";
        _environment.Settings["File:Worker:Groups:Recalculate"] = "1";
        await RunWorkerAsync();
        Assert.Single(await SourcesAsync(ids[1]));
    }

    [Fact]
    public async Task Rename_revises_all_references_and_schedules_only_enabled_rules()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync(Rules)).StatusCode);
        Login("alice");
        var root = await FolderAsync("文件");
        var tag = await TagAsync("生产文件");
        var barcode = await TagAsync("条码", "Category");
        var enabled = await RuleAsync(root, [tag, barcode]);
        var frozen = await RuleAsync(root, [tag], false);
        await ReadAsync(await _client.DeleteAsync($"{Tags}/{tag}"), HttpStatusCode.Conflict);
        await ReadAsync(await _client.PatchAsJsonAsync($"{Tags}/{tag}", new { name = "报告" }));
        var rules = await ListAsync(Rules);
        Assert.Equal(2, rules.Length);
        Assert.All(rules, r => Assert.Equal(2, r.GetProperty("revision").GetInt64()));
        var ids = rules.Single(r => Id(r) == enabled).GetProperty("tagIds");
        Assert.Equal([tag, barcode], ids.EnumerateArray().Select(x => x.GetGuid()));
        Assert.False(rules.Single(r => Id(r) == frozen).GetProperty("isEnabled").GetBoolean());
        await ReadAsync(await _client.PutAsJsonAsync($"{Rules}/{enabled}", new
            { name = "旧", rootDirectoryId = root, tagIds = new[] { tag }, isEnabled = true, revision = 1 }), HttpStatusCode.Conflict);
        var tasks = await TasksAsync();
        Assert.Equal(2, tasks.Count);
        Assert.All(tasks, t => Assert.Equal(enabled, t.TargetId));
        Assert.Equal([1, 2], tasks.Select(t => JsonDocument.Parse(t.Progress!).RootElement.GetProperty("Revision").GetInt32()).Order());
    }

    private async Task WaitAsync(Func<List<FileTask>, bool> ready)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            var tasks = await TasksAsync();
            Assert.All(tasks, t => Assert.False(t.Status == "Failed", $"{t.Type}: {t.LastError}"));
            if (ready(tasks)) return;
            await Task.Delay(100, timeout.Token);
        }
    }

    private async Task<Guid> UploadTaggedAsync(params object[] tags) =>
        (await UploadAsync("report", new { tags })).GetProperty("fileId").GetGuid();

    private Task<JsonElement[]> SourcesAsync(Guid file) => ListAsync($"{Files}/{file}/sources");

    [Fact]
    public async Task History_and_upload_worker_share_paths_and_report_conflicts_independently()
    {
        Login("alice");
        var root = await FolderAsync("文件");
        var normal = await TagAsync("生产文件");
        var barcode = await TagAsync("条码", "Category");
        var work = await TagAsync("工单", "Category");
        var report = new { name = "生产文件" };
        var value = new { name = "条码", value = "12345678" };
        var old = await UploadTaggedAsync(report, value);
        var conflict = await UploadTaggedAsync(report, value, new { name = "条码", value = "999" },
            new { name = "工单", value = "X" }, new { name = "工单", value = "Y" });
        var first = await RuleAsync(root, [normal, barcode]);
        var second = await RuleAsync(root, [normal, barcode, work]);
        var settings = _environment.Settings;
        settings["File:Worker:PollMilliseconds"] = "100";
        settings["File:Worker:Groups:Recalculate"] = "1";
        using var history = await FileWorker.CreateAsync([], settings);
        await history.StartAsync();
        try
        {
            await WaitAsync(tasks => tasks.Count(t => t.Status == "Completed") == 2);
            var source = Assert.Single(await SourcesAsync(old));
            Assert.Equal(first, source.GetProperty("ruleId").GetGuid());
            Assert.Equal("12345678", source.GetProperty("directoryName").GetString());
            Assert.Equal(2, (await SourcesAsync(conflict)).Length);
            var issue = Assert.Single(await ListAsync(Rules + "/exceptions"));
            Assert.Equal(second, issue.GetProperty("ruleId").GetGuid());
            Assert.Equal(conflict, issue.GetProperty("fileId").GetGuid());
            Assert.Equal("MultipleCategories", issue.GetProperty("error").GetString());
        }
        finally
        {
            await history.StopAsync();
        }
        var recent = await UploadTaggedAsync(report, new { name = "条码", value = "A/B" });
        settings["File:Worker:Groups:Archive"] = "2";
        using var worker = await FileWorker.CreateAsync([], settings);
        await worker.StartAsync();
        try
        {
            await WaitAsync(tasks => tasks.All(t => t.Status == "Completed"));
            Assert.Single(await SourcesAsync(old));
            Assert.Equal("A%2FB", Assert.Single(await SourcesAsync(recent)).GetProperty("directoryName").GetString());
            await ReadAsync(await _client.PutAsJsonAsync($"{Files}/{conflict}/tags", new { tagRevision = 1, tags = Array.Empty<object>() }));
            await WaitAsync(tasks => tasks.All(t => t.Status == "Completed"));
            Assert.Empty(await SourcesAsync(conflict));
            Assert.Empty(await ListAsync(Rules + "/exceptions"));
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    private async Task UpdateAsync(Guid rule, long revision, Guid rootDirectoryId, bool isEnabled, params Guid[] tagIds)
    {
        await ReadAsync(await _client.PutAsJsonAsync($"{Rules}/{rule}",
            new { name = "改", rootDirectoryId, tagIds, isEnabled, revision }));
    }

    private async Task RunWorkerAsync(Func<List<FileTask>, bool>? ready = null)
    {
        _environment.Settings["File:Worker:PollMilliseconds"] = "100";
        using var worker = await FileWorker.CreateAsync([], _environment.Settings);
        await worker.StartAsync();
        try
        {
            await WaitAsync(ready ?? (tasks => tasks.All(t => t.Status == "Completed")));
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    [Fact]
    public async Task Disabled_rules_freeze_manual_directories_until_the_last_rule_is_removed()
    {
        Login("alice");
        var parent = await FolderAsync("企业");
        var root = await FolderAsync("文件", parent);
        var manual = await FolderAsync("生产", root);
        var tag = await TagAsync("生产");
        var labels = new[] { new { name = "生产" } };
        var file = (await UploadAsync("a", new { directoryId = manual, tags = labels })).GetProperty("fileId").GetGuid();
        var rule = await RuleAsync(root, [tag]);
        var other = await RuleAsync(root, [tag]);
        await RunWorkerAsync();
        Assert.Equal(3, (await SourcesAsync(file)).Length);
        await UpdateAsync(rule, 1, root, false, tag);
        await UpdateAsync(other, 1, root, false, tag);
        await ReadAsync(await _client.PutAsJsonAsync($"{Files}/{file}/tags", new { tagRevision = 1, tags = Array.Empty<object>() }));
        var late = await UploadTaggedAsync(labels[0]);
        await RunWorkerAsync();
        Assert.Empty(await SourcesAsync(late));
        Assert.Equal(3, (await SourcesAsync(file)).Length);
        var dir = Assert.Single(await ListAsync($"{Directories}?parentId={root}"));
        Assert.Equal("Manual", dir.GetProperty("creationSource").GetString());
        Assert.True(dir.GetProperty("isMaintained").GetBoolean());
        var edit = new { name = "不可修改", parentId = root };
        await ReadAsync(await _client.PutAsJsonAsync($"{Directories}/{manual}", edit), HttpStatusCode.Conflict);
        await ReadAsync(await _client.DeleteAsync($"{Directories}/{parent}?confirm=true"), HttpStatusCode.Conflict);
        await ReadAsync(await _client.DeleteAsync($"{Directories}/{root}?confirm=true"), HttpStatusCode.Conflict);
        await FolderAsync("手动子目录", manual);
        await UpdateAsync(rule, 2, root, true, tag);
        await RunWorkerAsync();
        Assert.Equal(rule, Assert.Single(await SourcesAsync(late)).GetProperty("ruleId").GetGuid());
        Assert.Equal(2, (await SourcesAsync(file)).Length);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{Rules}/{rule}?revision=3")).StatusCode);
        await RunWorkerAsync();
        Assert.Empty(await SourcesAsync(late));
        Assert.Equal(other, (await SourcesAsync(file)).Single(s => s.GetProperty("sourceType").GetString() == "ArchiveRule")
            .GetProperty("ruleId").GetGuid());
        await ReadAsync(await _client.PutAsJsonAsync($"{Directories}/{manual}", edit), HttpStatusCode.Conflict);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{Rules}/{other}?revision=2")).StatusCode);
        await RunWorkerAsync();
        Assert.Equal("Manual", Assert.Single(await SourcesAsync(file)).GetProperty("sourceType").GetString());
        Assert.Empty(await ListAsync(Rules));
        await ReadAsync(await _client.PutAsJsonAsync($"{Directories}/{manual}", edit));
    }

    [Fact]
    public async Task Restart_replays_only_the_uncheckpointed_files_after_failure_removing_old_sources()
    {
        Login("alice");
        var root = await FolderAsync("文件");
        var tag = await TagAsync("Old");
        await RuleAsync(root, [tag]);
        var ids = new List<Guid>();
        for (var i = 0; i < 5; i++)
            ids.Add(await UploadTaggedAsync(new { name = "Old" }));
        ids.Sort();
        await RunWorkerAsync();
        var settings = _environment.Settings;
        settings["File:Worker:Archive:BatchSize"] = "2";
        settings["File:Worker:Groups:Recalculate"] = "1";
        await using var db = new Npgsql.NpgsqlConnection(settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        async Task ExecuteAsync(string sql)
        {
            await using var command = new Npgsql.NpgsqlCommand(sql, db);
            await command.ExecuteNonQueryAsync();
        }
        await ExecuteAsync($"""
            CREATE TABLE attempts (file_id uuid, transaction_id bigint);
            CREATE FUNCTION track_archive() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'INSERT' THEN
                    INSERT INTO attempts VALUES (NEW."FileId", txid_current());
                    RETURN NEW;
                END IF;
                IF OLD."FileId" = '{ids[3]}' THEN
                    RAISE EXCEPTION 'interrupt after removal' USING ERRCODE = '40001';
                END IF;
                RETURN OLD;
            END $$;
            CREATE TRIGGER track BEFORE INSERT ON "FileDirectorySources" FOR EACH ROW EXECUTE FUNCTION track_archive();
            CREATE TRIGGER interrupt AFTER DELETE ON "FileDirectorySources" FOR EACH ROW EXECUTE FUNCTION track_archive();
            """);
        await ReadAsync(await _client.PatchAsJsonAsync($"{Tags}/{tag}", new { name = "New" }));
        using var worker = await FileWorker.CreateAsync([], settings);
        await worker.StartAsync();
        try
        {
            await WaitAsync(tasks => tasks.Any(t => t.RetryCount == 1));
        }
        finally
        {
            await worker.StopAsync();
        }

        var queued = Assert.Single(await TasksAsync(), t => t.RetryCount == 1);
        var progress = JsonDocument.Parse(queued.Progress!).RootElement;
        Assert.Equal(ids[1], progress.GetProperty("Cursor").GetGuid());
        Assert.Equal(2, progress.GetProperty("Processed").GetInt32());
        for (var i = 0; i < ids.Count; i++)
            Assert.Equal(i < 3 ? "New" : "Old", Assert.Single(await SourcesAsync(ids[i])).GetProperty("directoryName").GetString());

        await ExecuteAsync("""DROP TRIGGER interrupt ON "FileDirectorySources";""");
        await RunWorkerAsync();
        foreach (var id in ids)
            Assert.Equal("New", Assert.Single(await SourcesAsync(id)).GetProperty("directoryName").GetString());
        await using var audit = new Npgsql.NpgsqlCommand("""
            SELECT count(DISTINCT transaction_id), array_agg(file_id ORDER BY transaction_id) FROM attempts
            """, db);
        await using var reader = await audit.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(6, reader.GetInt64(0));
        Assert.Equal([ids[0], ids[1], ids[2], ids[2], ids[3], ids[4]], reader.GetFieldValue<Guid[]>(1));
        var completed = Assert.Single(await TasksAsync(), t => t.Id == queued.Id);
        var final = JsonDocument.Parse(completed.Progress!).RootElement;
        Assert.Equal(5, final.GetProperty("Processed").GetInt64());
        Assert.Equal(ids[4], final.GetProperty("Cursor").GetGuid());
        Assert.Equal(1, final.GetProperty("TagRevision").GetInt64());
    }

    [Fact]
    public async Task Read_plans_cannot_write_after_either_revision_changes()
    {
        Login("alice");
        var root = await FolderAsync("企业");
        var normal = await TagAsync("标签");
        var barcode = await TagAsync("条码", "Category");
        var rule = await RuleAsync(root, [normal, barcode]);
        var file = await UploadTaggedAsync(new { name = "标签" }, new { name = "条码", value = "A" });
        await using var scope = _services.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<FileTaskQueue>();
        var archive = scope.ServiceProvider.GetRequiredService<Nexus.File.Archives.IArchiveRepository>();
        var units = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();
        var task = Assert.Single(await queue.ClaimAsync(FileTaskGroup.Archive, 1, TimeSpan.FromMinutes(1), default));
        using (var read = units.Begin(true, false))
        {
            var beforeRename = await archive.ReadAsync(task, null, 2, default);
            Assert.Equal(1, Assert.Single(beforeRename).Revision);
            await ReadAsync(await _client.PatchAsJsonAsync($"{Tags}/{normal}", new { name = "生产" }));
            await archive.ApplyAsync(task, beforeRename, default);
            Assert.Empty(await SourcesAsync(file));
            var beforeEdit = await archive.ReadAsync(task, null, 2, default);
            Assert.Equal(2, Assert.Single(beforeEdit).Revision);
            Assert.Equal(1, beforeEdit[0].TagRevision);
            var tags = new object[] { new { name = "生产" }, new { name = "条码", value = "B" } };
            await ReadAsync(await _client.PutAsJsonAsync($"{Files}/{file}/tags", new { tagRevision = 1, tags }));
            await archive.ApplyAsync(task, beforeEdit, default);
            Assert.Empty(await SourcesAsync(file));
        }
        Assert.True(await queue.CommitAsync(task, _ => Task.CompletedTask, default));
        await RunWorkerAsync();
        var source = Assert.Single(await SourcesAsync(file));
        Assert.Equal("B", source.GetProperty("directoryName").GetString());
        var path = await ReadAsync(await _client.GetAsync($"{Directories}/{source.GetProperty("directoryId").GetGuid()}/path"));
        Assert.Equal(["企业", "生产", "B"], path.EnumerateArray().Select(d => d.GetProperty("name").GetString()));
        var latest = Assert.Single(await TasksAsync(), t => t.Type == "Archive" && t.Id != task.Id);
        var result = JsonDocument.Parse(latest.Progress!).RootElement;
        Assert.Equal(2, result.GetProperty("TagRevision").GetInt64());
        Assert.Equal(2, result.GetProperty("Rules").GetProperty(rule.ToString()).GetInt64());
    }

    [Fact]
    public async Task Concurrent_uploads_archive_during_backfill_but_cannot_reuse_a_pending_deletion()
    {
        Login("alice");
        var root = await FolderAsync("企业");
        var tag = await TagAsync("条码", "Category");
        var old = await UploadTaggedAsync(new { name = "条码", value = "A" });
        // 默认启动的清理任务可能在停机时仍持有租约，后续分组不会接管它。
        var settings = _environment.Settings;
        settings["File:Worker:Groups:Archive"] = "2";
        await RunWorkerAsync();
        Assert.Equal("Archive", Assert.Single(await TasksAsync()).Type);

        var deleting = await FolderAsync("C", root);
        await using var db = new Npgsql.NpgsqlConnection(settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        async Task<object?> SqlAsync(string sql)
        {
            await using var command = new Npgsql.NpgsqlCommand(sql, db);
            return await command.ExecuteScalarAsync();
        }
        await SqlAsync($"""
            INSERT INTO "Directories" ("Id", "ParentId", "Name", "CreationSource", "CreationTime")
            SELECT gen_random_uuid(), '{deleting}', n::text, 'Manual', now() FROM generate_series(1, 501) n;
            CREATE FUNCTION hold_backfill() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                PERFORM pg_advisory_xact_lock(7109, 1);
                RETURN NEW;
            END $$;
            CREATE TRIGGER hold BEFORE INSERT ON "FileDirectorySources" FOR EACH ROW
                WHEN (NEW."FileId" = '{old}') EXECUTE FUNCTION hold_backfill();
            SELECT pg_advisory_lock(7109, 1);
            """);
        var pending = await ReadAsync(await _client.DeleteAsync($"{Directories}/{deleting}?confirm=true"));
        Assert.Equal("Pending", pending.GetProperty("status").GetString());
        await RuleAsync(root, [tag]);
        settings["File:Worker:LeaseSeconds"] = "5";
        settings["File:Worker:Groups:Recalculate"] = "1";
        Guid blocked;
        using var worker = await FileWorker.CreateAsync([], settings);
        await worker.StartAsync();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            while (await SqlAsync("SELECT EXISTS (SELECT FROM pg_locks WHERE classid = 7109 AND NOT granted)") is not true)
                await Task.Delay(50, timeout.Token);
            var late = await UploadTaggedAsync(new { name = "条码", value = "B" });
            await WaitAsync(ts => ts.Any(t => t.TargetId == late && t.Status == "Completed"));
            Assert.Single(await SourcesAsync(late));
            Assert.Empty(await SourcesAsync(old));
            blocked = await UploadTaggedAsync(new { name = "条码", value = "C" });
            await WaitAsync(ts => ts.Any(t => t.TargetId == blocked && (t.Status == "Completed" || t.RetryCount > 0)));
            Assert.Empty(await SourcesAsync(blocked));
            Assert.Equal(1, (await TasksAsync()).Single(t => t.TargetId == blocked).RetryCount);
        }
        finally
        {
            await SqlAsync("SELECT pg_advisory_unlock(7109, 1)");
            await worker.StopAsync();
        }
        // Let the deletion finish before another archive attempt can enter the next backoff period.
        settings["File:Worker:Groups:Archive"] = "0";
        settings["File:Worker:Groups:BatchFiles"] = "1";
        await RunWorkerAsync(tasks => tasks.Any(t =>
            t.Type == "BatchFiles" && t.TargetId == deleting && t.Status == "Completed"));
        await ReadAsync(await _client.GetAsync($"{Directories}/{deleting}/path"), HttpStatusCode.NotFound);

        settings["File:Worker:Groups:Archive"] = "2";
        await RunWorkerAsync();
        Assert.Single(await SourcesAsync(old));
        var recovered = Assert.Single(await SourcesAsync(blocked));
        Assert.NotEqual(deleting, recovered.GetProperty("directoryId").GetGuid());
        Assert.Equal("C", recovered.GetProperty("directoryName").GetString());
        Assert.Equal(3, (await ListAsync($"{Directories}?parentId={root}")).Length);
    }
}
