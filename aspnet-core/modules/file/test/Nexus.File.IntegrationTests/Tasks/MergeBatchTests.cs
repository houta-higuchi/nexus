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

namespace Nexus.File.IntegrationTests.Tasks;

public sealed class MergeBatchTests : FileApiTestBase
{
    private const string Rules = "/api/file/archive-rules";
    private const string Tags = "/api/file/tags";
    private const string Directories = "/api/file/directories";
    private const string Files = "/api/file/files";

    public MergeBatchTests()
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
    public async Task Accepted_batch_operations_execute_against_the_selected_file()
    {
        Login("alice");
        var file = await UploadTaggedAsync();
        var fileIds = new[] { file };
        var a = await FolderAsync("A");
        var b = await FolderAsync("B");
        await TagAsync("报告");
        var tags = new[] { new { name = "报告" } };
        object[] operations =
        [
            new { operation = "AddTags", fileIds, tags },
            new { operation = "RemoveTags", fileIds, tags },
            new { operation = "Link", fileIds, directoryId = a },
            new { operation = "Move", fileIds, fromDirectoryId = a, directoryId = b },
            new { operation = "Unlink", fileIds, directoryId = b },
            new { operation = "Delete", fileIds },
            new { operation = "Restore", fileIds }
        ];
        _environment.Settings["File:Worker:PollMilliseconds"] = "100";
        _environment.Settings["File:Worker:Groups:BatchFiles"] = "1";
        using var worker = await FileWorker.CreateAsync([], _environment.Settings);
        await worker.StartAsync();
        try
        {
            foreach (var operation in operations)
            {
                var task = await BatchAsync(operation);
                await WaitStatusAsync(task, "Completed");
                Assert.Equal(1, (await TaskAsync(task)).GetProperty("processed").GetInt32());
            }
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    [Fact]
    public async Task Batch_rejects_invalid_nested_values_before_registration()
    {
        Login("alice");
        foreach (var operation in new[] { "AddTags", "RemoveTags" })
        foreach (var tags in new object?[][] { [null], [new { name = " " }], [new { name = "分类", value = "" }] })
        {
            var error = await ReadAsync(await _client.PostAsJsonAsync($"{Jobs}/batch",
                new { operation, matching = new { }, tags }), HttpStatusCode.BadRequest);
            Assert.Equal("Nexus.File:InvalidTag", error.GetProperty("error").GetProperty("code").GetString());
        }
        await ReadAsync(await _client.PostAsJsonAsync($"{Jobs}/batch",
            new { operation = "Delete", matching = new { minSize = 3, maxSize = 2 } }), HttpStatusCode.BadRequest);
        Assert.Empty(await TasksAsync());
    }

    [Fact]
    public async Task Merge_conflicts_list_both_enabled_and_disabled_rules_before_any_change()
    {
        Login("alice");
        var root = await FolderAsync("文件");
        var source = await TagAsync("旧");
        var target = await TagAsync("新");
        var first = await RuleAsync(root, [source, target]);
        var second = await RuleAsync(root, [target, source], false);
        await RuleAsync(root, [source]);
        var file = (await UploadAsync("a", new { tags = new[] { new { name = "旧" } } })).GetProperty("fileId");
        var before = await _client.GetStringAsync($"{Files}/{file}");
        var rules = await _client.GetStringAsync(Rules);
        var tags = await _client.GetStringAsync(Tags);
        var tasks = (await TasksAsync()).Count;

        var response = await ReadAsync(await _client.PostAsync($"{Tags}/{source}/merge/{target}", null),
            HttpStatusCode.Conflict);
        var conflicts = response.GetProperty("error").GetProperty("data").GetProperty("conflicts");
        Assert.Equal(new[] { first, second }.Order(), conflicts.EnumerateArray().Select(Id).Order());
        Assert.Equal(before, await _client.GetStringAsync($"{Files}/{file}"));
        Assert.Equal(rules, await _client.GetStringAsync(Rules));
        Assert.Equal(tags, await _client.GetStringAsync(Tags));
        Assert.Equal(tasks, (await TasksAsync()).Count);
    }

    private async Task<Guid> UploadTaggedAsync(params object[] tags) =>
        (await UploadAsync("report", new { tags })).GetProperty("fileId").GetGuid();

    private async Task WaitForAsync(Func<Task<bool>> ready)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (!await ready()) await Task.Delay(100, limit.Token);
    }

    [Fact]
    public async Task Merge_replaces_references_preserving_concurrent_file_edits_and_rejecting_stale_plans()
    {
        Login("alice");
        var root = await FolderAsync("文件");
        var old = await TagAsync("旧");
        var target = await TagAsync("新");
        var extra = await TagAsync("附加");
        var category = await TagAsync("分类", "Category");
        var rule = await RuleAsync(root, [old]);
        await RuleAsync(root, [extra, old], false);
        var first = await UploadTaggedAsync(new { name = "旧" });
        var both = await UploadTaggedAsync(new { name = "旧" }, new { name = "新" });
        await ReadAsync(await _client.PostAsync($"{Tags}/{old}/merge/{category}", null), HttpStatusCode.BadRequest);
        await ReadAsync(await _client.PostAsync($"{Tags}/{category}/merge/{old}", null), HttpStatusCode.BadRequest);
        await using var scope = _services.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<FileTaskQueue>();
        var archive = scope.ServiceProvider.GetRequiredService<Nexus.File.Archives.IArchiveRepository>();
        var units = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();
        var task = Assert.Single(await queue.ClaimAsync(FileTaskGroup.Archive, 1, TimeSpan.FromMinutes(1), default));
        Guid merge;
        using (var read = units.Begin(true, false))
        {
            var plan = await archive.ReadAsync(task, null, 2, default);
            Assert.Equal(1, Assert.Single(plan).Revision);
            merge = (await ReadAsync(await _client.PostAsync($"{Tags}/{old}/merge/{target}", null),
                HttpStatusCode.Accepted)).GetProperty("taskId").GetGuid();
            await archive.ApplyAsync(task, plan, default);
            Assert.Empty(await ListAsync($"{Files}/{task.TargetId}/sources"));
        }
        Assert.True(await queue.CommitAsync(task, _ => Task.CompletedTask, default));
        await ReadAsync(await _client.PostAsJsonAsync(Rules, new
            { name = "冲突", rootDirectoryId = root, tagIds = new[] { target, old }, isEnabled = true }), HttpStatusCode.Conflict);
        await ReadAsync(await _client.PatchAsJsonAsync($"{Tags}/{target}", new { isEnabled = false }), HttpStatusCode.Conflict);
        await UploadAsync("a", new { tags = new[] { new { name = "旧" } } }, HttpStatusCode.Conflict);
        Assert.True((await ListAsync(Tags)).Single(t => Id(t) == old).GetProperty("isEnabled").GetBoolean());
        var changes = new { tagRevision = 1, tags = new[] { new { name = "旧" }, new { name = "附加" } } };
        await ReadAsync(await _client.PutAsJsonAsync($"{Files}/{first}/tags", changes));
        _environment.Settings["File:Worker:PollMilliseconds"] = "100";
        using var worker = await FileWorker.CreateAsync([], _environment.Settings);
        await worker.StartAsync();
        try
        {
            await WaitForAsync(async () => (await TasksAsync()).All(t => t.Status == "Completed"));
        }
        finally
        {
            await worker.StopAsync();
        }
        var tasks = await TasksAsync();
        Assert.Equal("MergeTags", tasks.Single(t => t.Id == merge).Type);
        Assert.Equal(2, tasks.Count(t => t.Type == "Recalculate" && t.TargetId == rule));
        Assert.False((await ListAsync(Tags)).Single(t => Id(t) == old).GetProperty("isEnabled").GetBoolean());
        var rules = await ListAsync(Rules);
        Assert.All(rules, r => Assert.Equal(2, r.GetProperty("revision").GetInt64()));
        Assert.Equal(new[] { extra, target }, rules.Single(r => Id(r) != rule).GetProperty("tagIds")
            .EnumerateArray().Select(i => i.GetGuid()));
        foreach (var id in new[] { first, both })
        {
            var detail = await ReadAsync(await _client.GetAsync($"{Files}/{id}"));
            Assert.Equal(id == first ? 3 : 2, detail.GetProperty("tagRevision").GetInt64());
            var expected = id == first ? new[] { target, extra } : new[] { target };
            Assert.Equal(expected.Order(), detail.GetProperty("tags").EnumerateArray().Select(t => t.GetProperty("tagId").GetGuid()).Order());
            Assert.Equal("新", Assert.Single(await ListAsync($"{Files}/{id}/sources")).GetProperty("directoryName").GetString());
        }
        await ReadAsync(await _client.PutAsJsonAsync($"{Files}/{first}/tags", changes), HttpStatusCode.Conflict);
    }

    private const string Jobs = "/api/file/tasks";

    private async Task<JsonElement> TaskAsync(Guid id) => await ReadAsync(await _client.GetAsync($"{Jobs}/{id}"));

    private async Task ControlAsync(Guid id, string action)
    {
        using var response = await _client.PostAsync($"{Jobs}/{id}/{action}", null);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Task_controls_filter_by_type_status_time_and_fence_paused_claims()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync(Jobs)).StatusCode);
        Login("alice");
        var source = await TagAsync("旧");
        var target = await TagAsync("新");
        var merge = (await ReadAsync(await _client.PostAsync($"{Tags}/{source}/merge/{target}", null),
            HttpStatusCode.Accepted)).GetProperty("taskId").GetGuid();
        await UploadTaggedAsync();
        await using var scope = _services.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<FileTaskQueue>();
        var claim = Assert.Single(await queue.ClaimAsync(FileTaskGroup.MergeTags, 1, TimeSpan.FromMinutes(1), default));
        Assert.Equal(JsonValueKind.String, (await TaskAsync(merge)).GetProperty("startedAt").ValueKind);
        await ReadAsync(await _client.PostAsync($"{Jobs}/{merge}/cancel", null), HttpStatusCode.Conflict);
        await ControlAsync(merge, "pause");
        Assert.False(await queue.CommitAsync(claim, _ => Task.CompletedTask, default));
        Assert.Empty(await ListAsync($"{Jobs}?type=MergeTags&status=Running"));
        Assert.Empty(await ListAsync($"{Jobs}?type=Archive&status=Paused"));
        Assert.Empty(await ListAsync($"{Jobs}?to=2000-01-01T00:00:00Z"));
        Assert.Empty(await ListAsync($"{Jobs}?from=2100-01-01T00:00:00Z"));
        Assert.Equal(merge, Id(Assert.Single(await ListAsync($"{Jobs}?type=MergeTags&status=Paused"))));
        Assert.Equal(2, (await ReadAsync(await _client.GetAsync($"{Jobs}?page=2&pageSize=1"))).GetProperty("total").GetInt32());
        await ControlAsync(merge, "resume");
        Assert.Equal("Pending", (await TaskAsync(merge)).GetProperty("status").GetString());
        Assert.NotEqual(claim.LeaseId, Assert.Single(await queue.ClaimAsync(FileTaskGroup.MergeTags, 1,
            TimeSpan.FromMinutes(1), default)).LeaseId);
    }

    private async Task<Guid> BatchAsync(object input) =>
        (await ReadAsync(await _client.PostAsJsonAsync($"{Jobs}/batch", input), HttpStatusCode.Accepted))
        .GetProperty("taskId").GetGuid();

    private async Task WaitStatusAsync(Guid task, string expected)
    {
        await WaitForAsync(async () =>
        {
            var result = await TaskAsync(task);
            var status = result.GetProperty("status").GetString();
            if (status is "Failed" or "Completed") Assert.True(status == expected, result.ToString());
            return status == expected;
        });
    }

    [Fact]
    public async Task Batch_move_checkpoints_files_and_retries_only_failed_items_after_repair()
    {
        Login("alice");
        var from = await FolderAsync("原");
        var to = await FolderAsync("目标");
        var ids = new[] { await UploadTaggedAsync(), await UploadTaggedAsync(), await UploadTaggedAsync() };
        async Task LinkAsync(Guid id)
        {
            using var response = await _client.PutAsync($"{Files}/{id}/directories/{from}", null);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }
        await LinkAsync(ids[0]);
        var id = await BatchAsync(new { operation = "Move", fileIds = ids.Append(ids[0]), fromDirectoryId = from, directoryId = to });
        var settings = _environment.Settings;
        settings["File:Worker:PollMilliseconds"] = "100";
        settings["File:Worker:Groups:BatchFiles"] = "1";
        settings["File:Worker:BatchFiles:BatchSize"] = "2";
        using var worker = await FileWorker.CreateAsync([], settings);
        await worker.StartAsync();
        try
        {
            await WaitStatusAsync(id, "Failed");
            var result = await TaskAsync(id);
            Assert.Equal(3, result.GetProperty("processed").GetInt32());
            Assert.Equal(2, result.GetProperty("failed").GetInt32());
            var failures = new List<Guid>();
            for (var page = 1; page <= 2; page++)
            {
                var row = Assert.Single(await ListAsync($"{Jobs}/{id}/failures?pageSize=1&page={page}"));
                Assert.Equal("Nexus.File:ManualSourceRequired", row.GetProperty("error").GetString());
                failures.Add(row.GetProperty("fileId").GetGuid());
            }
            Assert.Equal(ids.Skip(1).Order(), failures);
            foreach (var file in failures) await LinkAsync(file);
            await ControlAsync(id, "retry");
            await WaitStatusAsync(id, "Completed");
            result = await TaskAsync(id);
            Assert.Equal(3, result.GetProperty("processed").GetInt32());
            Assert.Equal(0, result.GetProperty("failed").GetInt32());
            Assert.Equal(1, result.GetProperty("retryCount").GetInt32());
            Assert.Empty(await ListAsync($"{Jobs}/{id}/failures"));
            foreach (var file in ids)
                Assert.Equal(to, Assert.Single(await ListAsync($"{Files}/{file}/sources")).GetProperty("directoryId").GetGuid());
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    [Fact]
    public async Task Matching_batch_resumes_across_pages_and_cancel_preserves_committed_files()
    {
        Login("alice");
        var directoryId = await FolderAsync("目标");
        var ids = new List<Guid>();
        for (var i = 0; i < 5; i++) ids.Add(await UploadTaggedAsync());
        ids.Sort();
        var link = await BatchAsync(new { operation = "Link", matching = new { unfiled = true }, directoryId });
        var later = await UploadTaggedAsync();
        var settings = _environment.Settings;
        settings["File:Worker:PollMilliseconds"] = "100";
        settings["File:Worker:Groups:BatchFiles"] = "1";
        settings["File:Worker:BatchFiles:BatchSize"] = "2";
        await using var db = new Npgsql.NpgsqlConnection(settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        async Task HoldAsync()
        {
            await using var cmd = new Npgsql.NpgsqlCommand(
                $"""BEGIN; SELECT FROM "Files" WHERE "Id" = '{ids[2]}' FOR UPDATE""", db);
            await cmd.ExecuteNonQueryAsync();
        }
        async Task ReleaseAsync()
        {
            await using var cmd = new Npgsql.NpgsqlCommand("COMMIT", db);
            await cmd.ExecuteNonQueryAsync();
        }
        async Task HalfwayAsync(Guid id) =>
            await WaitForAsync(async () => (await TaskAsync(id)).GetProperty("processed").GetInt64() == 2);
        await HoldAsync();
        using var worker = await FileWorker.CreateAsync([], settings);
        await worker.StartAsync();
        try
        {
            await HalfwayAsync(link);
            await ControlAsync(link, "pause");
            await ReleaseAsync();
            Assert.Equal("Paused", (await TaskAsync(link)).GetProperty("status").GetString());
            await ControlAsync(link, "resume");
            await WaitStatusAsync(link, "Completed");
            Assert.Equal(5, (await TaskAsync(link)).GetProperty("processed").GetInt32());
            Assert.Empty(await ListAsync($"{Files}/{later}/sources"));
            foreach (var file in ids) Assert.Single(await ListAsync($"{Files}/{file}/sources"));

            await HoldAsync();
            var unlink = await BatchAsync(new { operation = "Unlink", matching = new { directoryId }, directoryId });
            await HalfwayAsync(unlink);
            await ControlAsync(unlink, "cancel");
            await ReleaseAsync();
            Assert.Equal("Cancelled", (await TaskAsync(unlink)).GetProperty("status").GetString());
            await ReadAsync(await _client.PostAsync($"{Jobs}/{unlink}/resume", null), HttpStatusCode.Conflict);
        }
        finally
        {
            await ReleaseAsync();
            await worker.StopAsync();
        }
        for (var i = 0; i < 5; i++) Assert.Equal(i < 2 ? 0 : 1, (await ListAsync($"{Files}/{ids[i]}/sources")).Length);
    }

    [Fact]
    public async Task Batch_tags_apply_deltas_to_current_sets_and_schedule_only_real_changes()
    {
        Login("alice");
        await TagAsync("产品");
        var normal = await TagAsync("报告");
        await TagAsync("工单", "Category");
        var a = await UploadTaggedAsync(new { name = "产品" });
        var b = await UploadTaggedAsync(new { name = "报告" }, new { name = "工单", value = "A/B" });
        var fileIds = new[] { a, b };
        var tags = new object[] { new { name = "报告" }, new { name = "工单", value = "A/B" } };
        var add = await BatchAsync(new { operation = "AddTags", fileIds, tags });
        await ReadAsync(await _client.PostAsJsonAsync($"{Jobs}/batch",
            new { operation = "AddTags", matching = new { }, fileIds, tags }), HttpStatusCode.BadRequest);
        _environment.Settings["File:Worker:PollMilliseconds"] = "100";
        _environment.Settings["File:Worker:Groups:BatchFiles"] = "1";
        using var worker = await FileWorker.CreateAsync([], _environment.Settings);
        await worker.StartAsync();
        try
        {
            await WaitStatusAsync(add, "Completed");
            Assert.Equal(3, (await TasksAsync()).Count(t => t.Type == "Archive"));
            await ReadAsync(await _client.PatchAsJsonAsync($"{Tags}/{normal}", new { isEnabled = false }));
            var remove = await BatchAsync(new { operation = "RemoveTags", fileIds, tags });
            await WaitStatusAsync(remove, "Completed");
            Assert.Equal(5, (await TasksAsync()).Count(t => t.Type == "Archive"));
            var first = await ReadAsync(await _client.GetAsync($"{Files}/{a}"));
            Assert.Equal("产品", Assert.Single(first.GetProperty("tags").EnumerateArray()).GetProperty("name").GetString());
            Assert.Equal(3, first.GetProperty("tagRevision").GetInt64());
            var second = await ReadAsync(await _client.GetAsync($"{Files}/{b}"));
            Assert.Empty(second.GetProperty("tags").EnumerateArray());
            Assert.Equal(2, second.GetProperty("tagRevision").GetInt64());
        }
        finally
        {
            await worker.StopAsync();
        }
    }

    [Fact]
    public async Task Search_batch_deletes_only_matching_files_and_rejects_filters_on_restore()
    {
        Login("alice");
        await TagAsync("工单", "Category");
        var work = new { name = "工单", value = "WO/01" };
        var first = await UploadTaggedAsync(work);
        var second = await UploadTaggedAsync(work);
        var other = await UploadTaggedAsync(new { name = "工单", value = "WO/02" });
        var matching = new { q = "工单:WO/01", archive = "unfiled", extensions = new[] { "txt" } };
        await ReadAsync(await _client.PostAsJsonAsync($"{Jobs}/batch", new { operation = "Restore", matching }),
            HttpStatusCode.BadRequest);
        await ReadAsync(await _client.PostAsJsonAsync($"{Jobs}/batch",
            new { operation = "Delete", matching = new { minSize = -1 } }), HttpStatusCode.BadRequest);
        var task = await BatchAsync(new { operation = "Delete", matching });
        _environment.Settings["File:Worker:Groups:BatchFiles"] = "1";
        _environment.Settings["File:Worker:BatchFiles:BatchSize"] = "1";
        _environment.Settings["File:Worker:PollMilliseconds"] = "100";
        using var worker = await FileWorker.CreateAsync([], _environment.Settings);
        await worker.StartAsync();
        try
        {
            await WaitStatusAsync(task, "Completed");
            Assert.Equal(other, Assert.Single(await ListAsync(Files)).GetProperty("fileId").GetGuid());
            var bin = await ListAsync("/api/file/recycle-bin");
            Assert.Equal(new[] { first, second }.Order(), bin.Select(Id).Order());
            await WaitStatusAsync(await BatchAsync(new { operation = "Restore", matching = new { } }), "Completed");
            Assert.Equal(3, (await ListAsync(Files)).Length);
        }
        finally
        {
            await worker.StopAsync();
        }
    }
}
