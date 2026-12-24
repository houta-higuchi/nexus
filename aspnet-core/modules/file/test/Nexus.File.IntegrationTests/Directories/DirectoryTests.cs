using Nexus.File.Worker;
using Volo.Abp.Domain.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.Directories;
using Volo.Abp.Uow;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.File.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.File.IntegrationTests.Directories;

public sealed class DirectoryTests : FileApiTestBase
{
    protected override Task ConfigureStorageAsync() => TransferStorage.ConfigureAsync(_environment.Settings);

    private const string Folders = "/api/file/directories";
    private const string Files = "/api/file/files";

    public DirectoryTests()
    {
    }

    private async Task<Guid> FolderAsync(string name, Guid? parentId = null) =>
        (await ReadAsync(await _client.PostAsJsonAsync(Folders, new { name, parentId }))).GetProperty("id").GetGuid();

    [Fact]
    public async Task Tree_is_authenticated_paged_and_protected_against_cycles_and_duplicate_names()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync(Folders)).StatusCode);
        Login("alice");
        var root = await FolderAsync("ABC");
        var other = await FolderAsync("abc");
        var duplicates = await Task.WhenAll(Enumerable.Range(0, 2)
            .Select(_ => _client.PostAsJsonAsync(Folders, new { name = "ABC", parentId = root })));
        var child = (await ReadAsync(Assert.Single(duplicates, r => r.IsSuccessStatusCode))).GetProperty("id").GetGuid();
        Assert.Single(duplicates, r => r.StatusCode == HttpStatusCode.Conflict);
        await ReadAsync(await _client.PostAsJsonAsync(Folders, new { name = "ABC" }), HttpStatusCode.Conflict);
        await ReadAsync(await _client.PutAsJsonAsync($"{Folders}/{root}", new { name = "x", parentId = child }), HttpStatusCode.Conflict);
        var page = await ReadAsync(await _client.GetAsync(Folders + "?page=2&pageSize=1"));
        Assert.Equal(2, page.GetProperty("total").GetInt32());
        Assert.Equal(other, Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync(Folders + "?pageSize=101")).StatusCode);
        var leaf = await FolderAsync("leaf", child);
        await ReadAsync(await _client.PutAsJsonAsync($"{Folders}/{child}", new { name = "moved", parentId = other }));
        var path = await ReadAsync(await _client.GetAsync($"{Folders}/{leaf}/path"));
        Assert.Equal(["abc", "moved", "leaf"], path.EnumerateArray().Select(f => f.GetProperty("name").GetString()));
        var children = await ReadAsync(await _client.GetAsync($"{Folders}?parentId={root}"));
        Assert.Equal(0, children.GetProperty("total").GetInt32());
    }

    private async Task<Guid> RuleAsync(Guid rootDirectoryId)
    {
        var tag = await ReadAsync(await _client.PostAsJsonAsync("/api/file/tags", new { name = Guid.NewGuid().ToString(), type = "Normal" }));
        var rule = await ReadAsync(await _client.PostAsJsonAsync("/api/file/archive-rules", new
        {
            name = "test", rootDirectoryId, tagIds = new[] { tag.GetProperty("id").GetGuid() }, isEnabled = true
        }));
        return rule.GetProperty("id").GetGuid();
    }

    private async Task ChangeRuleAsync(Guid fileId, Guid folder, Guid rule, bool present)
    {
        await using var scope = _services.CreateAsyncScope();
        using var unit = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin(isTransactional: true);
        var links = scope.ServiceProvider.GetRequiredService<IFileDirectoryRepository>();
        await links.SetSourceAsync(fileId, folder, rule, present, CancellationToken.None);
        await unit.CompleteAsync();
    }

    private async Task<long> TotalAsync(string query) =>
        (await ReadAsync(await _client.GetAsync(Files + query))).GetProperty("total").GetInt64();

    [Fact]
    public async Task Concurrent_sources_share_a_single_row_until_the_last_removal()
    {
        Login("alice");
        var folder = await FolderAsync("reports");
        var file = (await UploadAsync("one", new { })).GetProperty("fileId").GetGuid();
        var link = $"{Files}/{file}/directories/{folder}";
        var list = $"?directoryId={folder}";
        var first = await RuleAsync(folder);
        var second = await RuleAsync(folder);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PutAsync(link, null)).StatusCode);
        await Task.WhenAll(ChangeRuleAsync(file, folder, first, true), ChangeRuleAsync(file, folder, second, true),
            ChangeRuleAsync(file, folder, first, true));
        Assert.Equal(1, await TotalAsync(list));
        var sources = await ReadAsync(await _client.GetAsync($"{Files}/{file}/sources?pageSize=2"));
        Assert.Equal(3, sources.GetProperty("total").GetInt64());
        Assert.Equal(2, sources.GetProperty("items").GetArrayLength());
        await ChangeRuleAsync(file, folder, first, false);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync(link)).StatusCode);
        Assert.Equal(1, await TotalAsync(list));
        for (var i = 0; i < 5; i++)
        {
            await Task.WhenAll(ChangeRuleAsync(file, folder, second, false), ChangeRuleAsync(file, folder, first, true));
            var remaining = await ReadAsync(await _client.GetAsync($"{Files}/{file}/sources"));
            Assert.Equal(first, Assert.Single(remaining.GetProperty("items").EnumerateArray()).GetProperty("ruleId").GetGuid());
            Assert.Equal(1, await TotalAsync(list));
            (first, second) = (second, first);
        }
        await ChangeRuleAsync(file, folder, second, false);
        Assert.Equal(0, await TotalAsync(list));
        Assert.Equal(1, await TotalAsync("?unfiled=true"));
        Assert.Equal("one", await _client.GetStringAsync($"{Files}/{file}/download"));
    }

    [Fact]
    public async Task Delete_subtree_requires_confirmation_and_preserves_all_versions()
    {
        Login("alice");
        var root = await FolderAsync("old");
        var child = await FolderAsync("parts", root);
        var first = await UploadAsync("original", new { });
        var fileId = first.GetProperty("fileId").GetGuid();
        var version = first.GetProperty("versionId").GetGuid();
        await UploadAsync("updated", new { fileId, baseVersion = 1 });
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PutAsync($"{Files}/{fileId}/directories/{child}", null)).StatusCode);
        await ReadAsync(await _client.DeleteAsync($"{Folders}/{root}"), HttpStatusCode.Conflict);
        Assert.Equal(1, await TotalAsync($"?directoryId={child}"));
        var deletion = await ReadAsync(await _client.DeleteAsync($"{Folders}/{root}?confirm=true"));
        Assert.Equal("Completed", deletion.GetProperty("status").GetString());
        await ReadAsync(await _client.GetAsync($"{Folders}/{child}/path"), HttpStatusCode.NotFound);
        Assert.Equal(1, await TotalAsync("?unfiled=true"));
        Assert.Equal("updated", await _client.GetStringAsync($"{Files}/{fileId}/download"));
        Assert.Equal("original", await _client.GetStringAsync($"{Files}/{fileId}/versions/{version}/download"));
    }

    [Fact]
    public async Task Upload_target_is_validated_again_at_publication_and_corrected_without_retransmission()
    {
        Login("alice");
        var original = await FolderAsync("old");
        var target = await FolderAsync("new");
        var fileId = (await UploadAsync("ordinary", new { directoryId = target })).GetProperty("fileId").GetGuid();
        await UploadAsync("bad", new { fileId, baseVersion = 1, directoryId = target }, HttpStatusCode.BadRequest);
        await CreateAsync(new { directoryId = Guid.NewGuid() }, HttpStatusCode.NotFound);
        var metadata = new { requestId = "report", directoryId = original };
        var path = PathOf(await CreateAsync(metadata, fileSize: 3));
        using var part = new ByteArrayContent("abc"u8.ToArray());
        part.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PutAsync(path + "/parts/1", part)).StatusCode);
        await ReadAsync(await _client.DeleteAsync($"{Folders}/{original}"));
        await ReadAsync(await _client.PostAsync(path + "/complete", null), HttpStatusCode.NotFound);
        Assert.Equal(1, await TotalAsync(""));
        await ReadAsync(await _client.PatchAsJsonAsync(path + "/metadata", new { directoryId = target }));
        await ReadAsync(await _client.PatchAsJsonAsync(path + "/metadata", new { description = "corrected" }));
        var result = await ReadAsync(await _client.PostAsync(path + "/complete", null));
        Assert.Equal(2, await TotalAsync($"?directoryId={target}"));
        Assert.True(JsonElement.DeepEquals(result, await CreateAsync(metadata, fileSize: 3)));
        var clear = PathOf(await CreateAsync(new { directoryId = target }));
        await ReadAsync(await _client.PatchAsJsonAsync(clear + "/metadata", new { directoryId = (Guid?)null }));
        await ReadAsync(await _client.PostAsync(clear + "/complete", null));
        Assert.Equal(1, await TotalAsync("?unfiled=true"));
    }

    [Fact]
    public async Task Clipboard_preserves_rule_sources_and_copies_only_current_content_and_business_metadata()
    {
        Login("alice");
        var from = await FolderAsync("from");
        var to = await FolderAsync("to");
        var first = await UploadAsync("v1", new
        {
            fileName = "report", description = "inspection", properties = new { lot = 42 }, directoryId = from
        });
        var fileId = first.GetProperty("fileId").GetGuid();
        await UploadAsync("v2", new { fileId, baseVersion = 1 });
        await ChangeRuleAsync(fileId, from, await RuleAsync(from), true);
        Login("bob");
        var cut = $"{Files}/{fileId}/directories/{from}/move";
        var target = new { directoryId = to };
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsJsonAsync(cut, target)).StatusCode);
        await ReadAsync(await _client.PostAsJsonAsync(cut, target), HttpStatusCode.Conflict);
        Assert.Equal(1, await TotalAsync($"?directoryId={from}"));
        Assert.Equal(1, await TotalAsync($"?directoryId={to}"));
        Assert.Equal(1, await TotalAsync(""));
        var copy = await ReadAsync(await _client.PostAsJsonAsync($"{Files}/{fileId}/copy", target));
        var id = copy.GetProperty("fileId").GetGuid();
        Assert.NotEqual(fileId, id);
        var detail = await ReadAsync(await _client.GetAsync($"{Files}/{id}"));
        Assert.Equal("report", detail.GetProperty("fileName").GetString());
        Assert.Equal("inspection", detail.GetProperty("description").GetString());
        Assert.Equal(42, detail.GetProperty("properties").GetProperty("lot").GetInt32());
        Assert.Equal(0, detail.GetProperty("tagRevision").GetInt64());
        Assert.Equal(1, detail.GetProperty("version").GetInt32());
        Assert.Equal("684a4239-dc02-4cef-a7a2-c311932f5855", detail.GetProperty("creatorId").GetString());
        Assert.Equal(1, (await ReadAsync(await _client.GetAsync($"{Files}/{id}/sources"))).GetProperty("total").GetInt64());
        Assert.Equal(2, await TotalAsync($"?directoryId={to}"));
        var pages = await Task.WhenAll(Enumerable.Range(1, 2).Select(async page =>
            await ReadAsync(await _client.GetAsync($"{Files}?page={page}&pageSize=1"))));
        Assert.Equal(2, pages.Select(page => Assert.Single(page.GetProperty("items").EnumerateArray())
            .GetProperty("fileId").GetGuid()).Distinct().Count());
        Assert.Equal("v2", await _client.GetStringAsync($"{Files}/{id}/download"));
        await UploadAsync("independent", new { fileId = id, baseVersion = 1 });
        Assert.Equal("v2", await _client.GetStringAsync($"{Files}/{fileId}/download"));
    }

    [Fact]
    public async Task Large_tree_deletion_is_processed_by_the_batch_worker()
    {
        Login("alice");
        var root = await FolderAsync("tree");
        await using (var scope = _services.CreateAsyncScope())
        {
            using var unit = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin(isTransactional: true);
            var directories = scope.ServiceProvider.GetRequiredService<IRepository<VirtualDirectory, Guid>>();
            await directories.InsertManyAsync(Enumerable.Range(1, 501).Select(n =>
                new VirtualDirectory(Guid.NewGuid(), root, $"child-{n}")).ToArray());
            await unit.CompleteAsync();
        }
        var deletion = await ReadAsync(await _client.DeleteAsync($"{Folders}/{root}?confirm=true"));
        Assert.Equal("Pending", deletion.GetProperty("status").GetString());
        Assert.NotEqual(Guid.Empty, deletion.GetProperty("taskId").GetGuid());
        var job = "/api/file/tasks/" + deletion.GetProperty("taskId").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync(job + "/pause", null)).StatusCode);
        await ReadAsync(await _client.PostAsync(job + "/cancel", null), HttpStatusCode.Conflict);
        var children = await ReadAsync(await _client.GetAsync($"{Folders}?parentId={root}"));
        var child = children.GetProperty("items")[0].GetProperty("id").GetGuid();
        await ReadAsync(await _client.PostAsJsonAsync(Folders, new { name = "too late", parentId = child }),
            HttpStatusCode.Conflict);
        await CreateAsync(new { directoryId = child }, HttpStatusCode.Conflict);
        var file = (await UploadAsync("new", new { })).GetProperty("fileId").GetGuid();
        await ReadAsync(await _client.PutAsync($"{Files}/{file}/directories/{child}", null), HttpStatusCode.Conflict);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync(job + "/resume", null)).StatusCode);
        using var worker = await FileWorker.CreateAsync([], _environment.Settings);
        await worker.StartAsync();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            while ((await _client.GetAsync($"{Folders}/{root}/path", timeout.Token)).StatusCode != HttpStatusCode.NotFound)
                await Task.Delay(200, timeout.Token);
            var progress = await ReadAsync(await _client.GetAsync(job));
            Assert.Equal("DeleteDirectory", progress.GetProperty("operation").GetString());
            Assert.Equal(502, progress.GetProperty("processed").GetInt64());
        }
        finally
        {
            await worker.StopAsync();
        }
    }
}
