using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.Archives;
using Nexus.File.Directories;
using Nexus.File.EntityFrameworkCore;
using Nexus.File.IntegrationTests.Fixtures;
using Nexus.File.Tags;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EventBus.Distributed;
using Volo.Abp.EventBus.Local;
using Volo.Abp.Uow;
using Xunit;

namespace Nexus.File.IntegrationTests.Archives;

public sealed class ArchiveSimulationTests : FileApiTestBase, IArchiveSimulationReader
{
    private readonly Guid _manifest = Guid.NewGuid();
    private readonly Guid _subject = Guid.NewGuid();
    private Guid _permission = Guid.NewGuid();
    private readonly Dictionary<Guid, string> _layers = new Dictionary<Guid, string>();
    private readonly HashSet<Guid> _files = new HashSet<Guid>();
    private ArchiveRule _draft = null!;
    private Guid[] _order = [];
    private Guid _barcode;
    private bool _offline;

    public ArchiveSimulationTests()
    {
    }

    private async Task<Guid> CreateAsync(string resource, object body) =>
        (await ReadAsync(await _client.PostAsJsonAsync("/api/file/" + resource, body))).GetProperty("id").GetGuid();

    private async Task PrepareAsync()
    {
        Login("alice");
        var root = await CreateAsync("directories", new { name = "Reports" });
        _draft = new ArchiveRule(Guid.NewGuid(), "draft", root, true);
        _barcode = await CreateAsync("tags", new { name = "Barcode", type = "Category" });
        _order = [_barcode];
    }

    private async Task<Guid> FileAsync(params object[] tags)
    {
        var id = (await UploadAsync("report", new { tags })).GetProperty("fileId").GetGuid();
        _files.Add(id);
        return id;
    }

    private async Task BindAsync(Guid file, Guid factory, string code)
    {
        await using var scope = _services.CreateAsyncScope();
        using var unit = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin(true, true);
        var tags = scope.ServiceProvider.GetRequiredService<ITagRepository>();
        var tag = await tags.LockAsync(_barcode, default);
        var value = Assert.Single(await tags.ResolveValuesAsync([new TagValue(Guid.NewGuid(), tag, code, factory)], true, default));
        var db = await scope.ServiceProvider.GetRequiredService<IDbContextProvider<FileDbContext>>().GetDbContextAsync();
        db.FileTags.Add(new FileTag(Guid.NewGuid(), file, tag, value));
        (await db.Files.SingleAsync(f => f.Id == file)).ChangeTags();
        await unit.CompleteAsync();
    }

    // 只在独立测试库中授予整份合成样本、所选标签和目录的预演及影响查看资格。
    public async Task<ArchiveSimulationSample?> ReadAuthorizedAsync(Guid manifestId, CancellationToken ct)
    {
        if (_offline) throw new TimeoutException();
        if (manifestId != _manifest || _permission == Guid.Empty) return null;
        await using var scope = _services.CreateAsyncScope();
        using var unit = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin(true, false);
        var db = await scope.ServiceProvider.GetRequiredService<IDbContextProvider<FileDbContext>>().GetDbContextAsync();
        var files = await db.Files.Where(f => _files.Contains(f.Id)).ToArrayAsync(ct);
        if (files.Length != _files.Count) return null;
        var rows = await (from link in db.FileTags.IgnoreQueryFilters(["UnscopedLinks"])
                          join tag in db.Tags on link.TagId equals tag.Id
                          join value in db.TagValues on link.TagValueId equals value.Id into children
                          from value in children.DefaultIfEmpty()
                          where _files.Contains(link.FileId) && _order.Contains(link.TagId)
                          select new { link.FileId, Tag = tag, Value = value }).ToArrayAsync(ct);
        var directories = await db.Directories.ToArrayAsync(ct);
        var sources = await (from source in db.FileDirectorySources
                             join link in db.FileDirectories on source.FileDirectoryId equals link.Id
                             where source.RuleId == _draft.Id && _files.Contains(link.FileId)
                             select new { link.FileId, link.DirectoryId }).ToArrayAsync(ct);
        return new ArchiveSimulationSample((_subject, _permission), _draft, _order, _barcode, _layers, files,
            rows.Select(r => (r.FileId, r.Tag, (TagValue?)r.Value)), directories, sources.Select(s => (s.FileId, s.DirectoryId)));
    }

    [Fact]
    public async Task Empty_manifest_is_unavailable_but_a_file_without_tags_reports_missing_values()
    {
        await PrepareAsync();
        var manager = new ArchiveSimulationManager(this);
        Assert.Null(await manager.PreviewAsync(_manifest, default));

        var file = await FileAsync();
        var preview = await manager.PreviewAsync(_manifest, default);
        Assert.NotNull(preview);
        Assert.Equal((file, _barcode), Assert.Single(preview.MissingTags));
    }

    [Fact]
    public async Task Same_code_in_two_factories_reuses_exact_nodes_and_counts_shared_prefixes_once()
    {
        await PrepareAsync();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        _layers[first] = "China/A";
        _layers[second] = "China/B";
        var existing = await CreateAsync("directories", new { name = "China%2FA", parentId = _draft.RootDirectoryId });
        var a = await FileAsync();
        var b = await FileAsync();
        var c = await FileAsync();
        await BindAsync(a, first, "SN001");
        await BindAsync(b, second, "SN001");
        await BindAsync(c, first, "SN001");
        await BindAsync(c, first, "sn001");
        var hidden = await FileAsync();
        _files.Remove(hidden);
        await BindAsync(hidden, second, "excluded");
        var preview = await new ArchiveSimulationManager(this).PreviewAsync(_manifest, default);
        Assert.NotNull(preview);
        Assert.Equal(3, preview.MatchedFiles);
        Assert.Equal(5, preview.Directories.Count);
        Assert.Equal(existing, preview.Directories["China%2FA"]);
        Assert.Null(preview.Directories["China%2FB"]);
        Assert.Equal(4, preview.NewDirectories);
        Assert.Equal(1, preview.ReusedDirectories);
        Assert.Equal(4, preview.Additions.Count);
        Assert.Contains((a, "China%2FA/SN001"), preview.Additions);
        Assert.Contains((b, "China%2FB/SN001"), preview.Additions);
        Assert.Contains((c, "China%2FA/SN001"), preview.Additions);
        Assert.Contains((c, "China%2FA/sn001"), preview.Additions);
    }

    [Fact]
    public async Task Ordered_rule_reports_missing_values_and_conflicts_without_partial_or_cartesian_paths()
    {
        await PrepareAsync();
        var work = await CreateAsync("tags", new { name = "Work", type = "Category" });
        _order = [work, _barcode];
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        _layers[a] = "A";
        _layers[b] = "B";
        var order1 = new { name = "Work", value = "WO/1" };
        var order2 = new { name = "Work", value = "WO2" };
        var valid = await FileAsync(order1);
        await BindAsync(valid, a, "SN1");
        var incomplete = await FileAsync();
        await BindAsync(incomplete, b, "SN1");
        var conflict = await FileAsync(order1, order2);
        await BindAsync(conflict, b, "SN1");
        await BindAsync(conflict, a, "SN1");
        var legacy = await FileAsync(order1, new { name = "Barcode", value = "SN1" });

        var manager = new ArchiveSimulationManager(this);
        var preview = await manager.PreviewAsync(_manifest, default);
        Assert.NotNull(preview);
        Assert.Equal((valid, "WO%2F1/A/SN1"), Assert.Single(preview.Additions));
        Assert.Equal(3, preview.Directories.Count);
        Assert.Equal((incomplete, work), Assert.Single(preview.MissingTags));
        Assert.Equal("MultipleCategories", preview.Conflicts[conflict]);
        Assert.Equal("ScopeConflict", preview.Conflicts[legacy]);

        _layers[b] = "A";
        var ambiguous = await manager.PreviewAsync(_manifest, default);
        Assert.NotNull(ambiguous);
        Assert.Equal("ScopeConflict", ambiguous.Conflicts[valid]);
        Assert.Empty(ambiguous.Directories);
    }

    [Fact]
    public async Task Only_this_rules_source_delta_is_projected_without_changing_business_rows_or_dispatching_tasks()
    {
        await PrepareAsync();
        var factory = Guid.NewGuid();
        _layers[factory] = "A";
        var file = await FileAsync();
        await BindAsync(file, factory, "current");
        await BindAsync(file, factory, "new");
        var layer = await CreateAsync("directories", new { name = "A", parentId = _draft.RootDirectoryId });
        var current = await CreateAsync("directories", new { name = "current", parentId = layer });
        var previous = await CreateAsync("directories", new { name = "previous", parentId = layer });
        await using (var scope = _services.CreateAsyncScope())
        {
            using var unit = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin(true, true);
            var db = await scope.ServiceProvider.GetRequiredService<IDbContextProvider<FileDbContext>>().GetDbContextAsync();
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO source_subscription (scope, tenant, client, enabled)
                VALUES (gen_random_uuid(), 'synthetic', 'simulation', true)
                """);
            db.ArchiveRules.Add(_draft);
            db.ArchiveRuleItems.Add(new ArchiveRuleItem(_draft.Id, 0, _barcode));
            foreach (var directory in new[] { current, previous })
            {
                var link = new FileDirectory(Guid.NewGuid(), file, directory);
                db.FileDirectories.Add(link);
                db.FileDirectorySources.Add(new FileDirectorySource(Guid.NewGuid(), link.Id, _draft.Id, file));
                db.FileDirectorySources.Add(new FileDirectorySource(Guid.NewGuid(), link.Id, null, file));
            }
            await unit.CompleteAsync();
        }

        var before = await SnapshotAsync();
        // 准备两条目录关联已触发真实来源通知。前后快照包含订阅修订和通知内容。
        Assert.Equal(2, before.Count(row => row.StartsWith("source_notice{", StringComparison.Ordinal)));
        var notifications = new System.Collections.Concurrent.ConcurrentQueue<Type>();
        Task ReceiveAsync(object message)
        {
            notifications.Enqueue(message.GetType());
            return Task.CompletedTask;
        }
        using var local = _services.GetRequiredService<ILocalEventBus>().Subscribe<object>(ReceiveAsync);
        using var distributed = _services.GetRequiredService<IDistributedEventBus>().Subscribe<object>(ReceiveAsync);
        var preview = await new ArchiveSimulationManager(this).PreviewAsync(_manifest, default);
        Assert.NotNull(preview);
        Assert.Equal(1, preview.MatchedFiles);
        Assert.Equal((file, "A/new"), Assert.Single(preview.Additions));
        Assert.Equal((file, previous), Assert.Single(preview.Removals));
        Assert.Empty(notifications);
        Assert.Equal(before, await SnapshotAsync());
    }

    private async Task<string[]> SnapshotAsync()
    {
        await using var db = new Npgsql.NpgsqlConnection(_environment.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        await using var query = new Npgsql.NpgsqlCommand("""
            SELECT string_agg(format('SELECT %L || to_jsonb(t)::text FROM %I AS t', tablename, tablename), ' UNION ALL ')
            FROM pg_tables WHERE schemaname = 'public'
            """, db);
        var sql = (string)(await query.ExecuteScalarAsync())!;
        await using var rows = new Npgsql.NpgsqlCommand(sql + " ORDER BY 1", db);
        await using var reader = await rows.ExecuteReaderAsync();
        var result = new List<string>();
        while (await reader.ReadAsync()) result.Add(reader.GetString(0));
        Assert.NotEmpty(result);
        return result.ToArray();
    }

    [Fact]
    public async Task Revalidation_requires_live_access_and_the_same_manifest_draft_scope_and_file_inputs()
    {
        await PrepareAsync();
        var fileId = await FileAsync();
        var factory = Guid.NewGuid();
        _layers[factory] = "A";
        await BindAsync(fileId, factory, "SN001");
        var manager = new ArchiveSimulationManager(this);
        var preview = await manager.PreviewAsync(_manifest, default);
        Assert.NotNull(preview);
        Assert.True(await manager.IsCurrentAsync(preview, default));
        Assert.Null(await manager.PreviewAsync(Guid.NewGuid(), default));

        _layers[factory] = "B";
        Assert.False(await manager.IsCurrentAsync(preview, default));
        _layers[factory] = "A";
        _draft.Revise();
        Assert.False(await manager.IsCurrentAsync(preview, default));

        var revised = await manager.PreviewAsync(_manifest, default);
        Assert.NotNull(revised);
        await UploadAsync("v2", new { fileId, baseVersion = 1 });
        Assert.False(await manager.IsCurrentAsync(revised, default));

        var currentVersion = await manager.PreviewAsync(_manifest, default);
        Assert.NotNull(currentVersion);
        await BindAsync(fileId, factory, "SN002");
        Assert.False(await manager.IsCurrentAsync(currentVersion, default));

        var updated = await manager.PreviewAsync(_manifest, default);
        Assert.NotNull(updated);
        _permission = Guid.NewGuid();
        Assert.False(await manager.IsCurrentAsync(updated, default));
        var renewed = await manager.PreviewAsync(_manifest, default);
        Assert.NotNull(renewed);
        _offline = true;
        await Assert.ThrowsAsync<TimeoutException>(() => manager.IsCurrentAsync(renewed, default));
        _offline = false;
        _permission = Guid.Empty;
        var before = await SnapshotAsync();
        Assert.False(await manager.IsCurrentAsync(renewed, default));
        Assert.Null(await manager.PreviewAsync(_manifest, default));
        Assert.Null(_services.GetService<IArchiveSimulationReader>());
        Assert.Null(_services.GetService<ArchiveSimulationManager>());
        using var response = await _client.PostAsJsonAsync("/api/file/recognition/simulations", new { });
        Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(before, await SnapshotAsync());
    }
}
