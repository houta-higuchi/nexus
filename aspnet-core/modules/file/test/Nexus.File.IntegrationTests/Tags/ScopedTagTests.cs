using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Contracts.Pagination;
using Nexus.File.Errors;
using Nexus.File.Permissions;
using Nexus.File.IntegrationTests.Fixtures;
using Nexus.File.Archives;
using Nexus.File.Tags;
using Nexus.File.Tasks;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using Xunit;

namespace Nexus.File.IntegrationTests.Tags;

public sealed class ScopedTagTests : FileApiTestBase
{
    private const string Tags = "/api/file/tags";
    private const string Files = "/api/file/files";

    public ScopedTagTests()
    {
    }

    private async Task<Guid> BarcodeAsync() =>
        (await ReadAsync(await _client.PostAsJsonAsync(Tags, new { name = "Barcode", type = "Category" })))
            .GetProperty("id").GetGuid();

    private async Task<TagValue> BindAsync(Guid category, Guid factory, Guid fileId, string code = "SN001")
    {
        await using var scope = _services.CreateAsyncScope();
        using var unit = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin(true, true);
        var tags = scope.ServiceProvider.GetRequiredService<ITagRepository>();
        var tag = await tags.LockAsync(category, default);
        var value = Assert.Single(await tags.ResolveValuesAsync([new TagValue(Guid.NewGuid(), tag, code, factory)], true, default));
        Assert.Equal(factory, value.ScopeId);
        var links = scope.ServiceProvider.GetRequiredService<IRepository<FileTag, Guid>>();
        await links.InsertAsync(new FileTag(Guid.NewGuid(), fileId, tag, value));
        await unit.CompleteAsync();
        return value;
    }

    [Fact]
    public async Task Old_value_management_cannot_count_update_or_reuse_a_scoped_value()
    {
        Login("alice");
        var category = await BarcodeAsync();
        var file = (await UploadAsync("report", new { })).GetProperty("fileId").GetGuid();
        var scoped = await BindAsync(category, Guid.NewGuid(), file);
        var path = $"{Tags}/{category}/values";
        using var unknown = await _client.PostAsJsonAsync(path, new { value = "SN001", scopeId = scoped.ScopeId });
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal(0, (await ReadAsync(await _client.GetAsync(path))).GetProperty("total").GetInt32());
        await ReadAsync(await _client.PatchAsJsonAsync($"{path}/{scoped.Id}", new { isEnabled = false }), HttpStatusCode.NotFound);
        await ReadAsync(await _client.DeleteAsync($"{path}/{scoped.Id}"), HttpStatusCode.NotFound);
        var legacy = await ReadAsync(await _client.PostAsJsonAsync(path, new { value = "SN001" }));
        Assert.NotEqual(scoped.Id, legacy.GetProperty("id").GetGuid());
        Assert.Equal(1, (await ReadAsync(await _client.GetAsync(path))).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Direct_tag_service_checks_access_on_each_call_and_does_not_extend_it_to_a_factory()
    {
        Login("alice");
        var category = await BarcodeAsync();
        var file = (await UploadAsync("report", new { })).GetProperty("fileId").GetGuid();
        var scoped = await BindAsync(category, Guid.NewGuid(), file);
        await using var scope = _services.CreateAsyncScope();
        var principal = scope.ServiceProvider.GetRequiredService<ICurrentPrincipalAccessor>();
        var service = scope.ServiceProvider.GetRequiredService<ITagAppService>();
        var actor = Guid.NewGuid();
        var user = new Claim(AbpClaimTypes.UserId, actor.ToString());
        using (principal.Change(new ClaimsPrincipal(new ClaimsIdentity([user, FileAccessGrant.Verified(actor)], "Bearer"))))
        {
            Assert.Equal(0, (await service.GetValuesAsync(category, new PageInput(), default)).Total);
            var error = await Assert.ThrowsAsync<BusinessException>(() =>
                service.UpdateValueAsync(category, scoped.Id, new UpdateTagValueInput(false), default));
            Assert.Equal(TagErrorCodes.Missing, error.Code);
        }
        using (principal.Change(new ClaimsPrincipal(new ClaimsIdentity([user], "Bearer"))))
        {
            await Assert.ThrowsAsync<AbpAuthorizationException>(() =>
                service.CreateValueAsync(category, new CreateTagValueInput("SN001"), default));
        }
        var path = $"{Tags}/{category}/values";
        Login("offline");
        await ReadAsync(await _client.PostAsJsonAsync(path, new { value = "SN001" }), HttpStatusCode.ServiceUnavailable);
        Login("alice");
        Assert.Equal(0, (await ReadAsync(await _client.GetAsync(path))).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Legacy_lists_scan_history_and_full_edits_see_only_unscoped_values()
    {
        Login("alice");
        var category = await BarcodeAsync();
        var file = (await UploadAsync("report", new { })).GetProperty("fileId").GetGuid();
        var factory = Guid.NewGuid();
        await BindAsync(category, factory, file);
        var detail = await ReadAsync(await _client.GetAsync($"{Files}/{file}"));
        Assert.Empty(detail.GetProperty("tags").EnumerateArray());
        var clear = await ReadAsync(await _client.PutAsJsonAsync($"{Files}/{file}/tags",
            new { tagRevision = detail.GetProperty("tagRevision").GetInt64(), tags = Array.Empty<object>() }));
        Assert.Equal(detail.GetProperty("tagRevision").GetInt64(), clear.GetProperty("tagRevision").GetInt64());
        var operations = await ReadAsync(await _client.GetAsync($"{Files}/operations?fileId={file}&operation=TagAdded"));
        Assert.Equal(0, operations.GetProperty("total").GetInt32());
        await using (var scope = _services.CreateAsyncScope())
        {
            using var unit = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin(true, false);
            var tags = scope.ServiceProvider.GetRequiredService<ITagRepository>();
            var retained = await tags.ScanAsync(category, "SN001", factory, [(factory, file)], 0, 1, default);
            Assert.Equal((factory, file), Assert.Single(retained.Hits));
        }

        await UploadAsync("old", new { fileName = "old", tags = new[] { new { name = "Barcode", value = "SN001" } } });
        await UploadAsync("lower", new { fileName = "lower", tags = new[] { new { name = "Barcode", value = "sn001" } } });
        foreach (var query in new[] { "q=SN001", "q=Barcode:SN001", "tag=Barcode:SN001", "q=sn001" })
        {
            var page = await ReadAsync(await _client.GetAsync($"{Files}?{query}"));
            Assert.Equal(1, page.GetProperty("total").GetInt32());
            Assert.Equal(query == "q=sn001" ? "lower" : "old",
                Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("fileName").GetString());
        }
    }

    [Fact]
    public async Task Scan_filters_permitted_pairs_before_count_and_returns_scope_groups_without_guessing()
    {
        Login("alice");
        var category = await BarcodeAsync();
        var shanghai = Guid.NewGuid();
        var shenzhen = Guid.NewGuid();
        var first = (await UploadAsync("a", new { })).GetProperty("fileId").GetGuid();
        var second = (await UploadAsync("b", new { })).GetProperty("fileId").GetGuid();
        var hidden = (await UploadAsync("c", new { })).GetProperty("fileId").GetGuid();
        var deleted = (await UploadAsync("d", new { })).GetProperty("fileId").GetGuid();
        await BindAsync(category, shanghai, deleted);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{Files}/{deleted}")).StatusCode);
        var a = await BindAsync(category, shanghai, first);
        var b = await BindAsync(category, shenzhen, second);
        Assert.NotEqual(a.Id, b.Id);
        Assert.Equal(a.Id, (await BindAsync(category, shanghai, hidden)).Id);
        await using var scope = _services.CreateAsyncScope();
        using var unit = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin(true, false);
        var tags = scope.ServiceProvider.GetRequiredService<ITagRepository>();
        (Guid ScopeId, Guid FileId)[] allowed =
            [(shanghai, first), (shenzhen, second), (shenzhen, hidden), (shanghai, deleted)];
        var result = await tags.ScanAsync(category, "SN001", shanghai, allowed, 0, 1, default);
        Assert.Equal(1, result.Total);
        Assert.Equal((shanghai, first), Assert.Single(result.Hits));
        var groups = await tags.ScanAsync(category, "SN001", null, allowed, 0, 10, default);
        Assert.Equal(2, groups.Total);
        Assert.Contains((shanghai, first), groups.Hits);
        Assert.Contains((shenzhen, second), groups.Hits);
        Assert.Equal(2, (await tags.ScanAsync(category, "SN001", null, allowed, 0, 1, default)).Total);
        Assert.Empty((await tags.ScanAsync(category, "SN001", shenzhen, [(shanghai, first)], 0, 1, default)).Hits);
        Assert.Empty((await tags.ScanAsync(category, "sn001", shanghai, allowed, 0, 1, default)).Hits);
        Assert.Empty((await tags.ScanAsync(category, "SN001", null, [], 0, 1, default)).Hits);
    }

    [Fact]
    public async Task Only_separate_scope_layers_can_plan_a_path_and_old_rules_never_archive_these_links()
    {
        Login("alice");
        var category = await BarcodeAsync();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var file = (await UploadAsync("one", new { })).GetProperty("fileId").GetGuid();
        var other = (await UploadAsync("two", new { })).GetProperty("fileId").GetGuid();
        var a = await BindAsync(category, first, file);
        var b = await BindAsync(category, second, other);
        var layers = new Dictionary<Guid, string> { [first] = "上海", [second] = "深圳" };
        Assert.Equal(["上海", "SN001"], Assert.Single(ArchiveMatch.ForScope(a, layers).Paths));
        Assert.Equal(["深圳", "SN001"], Assert.Single(ArchiveMatch.ForScope(b, layers).Paths));
        layers[first] = "深圳";
        Assert.Empty(ArchiveMatch.ForScope(a, layers).Paths);
        Assert.Empty(ArchiveMatch.ForScope(b, layers).Paths);

        var root = await ReadAsync(await _client.PostAsJsonAsync("/api/file/directories", new { name = "reports" }));
        await ReadAsync(await _client.PostAsJsonAsync("/api/file/archive-rules", new
        {
            name = "legacy", rootDirectoryId = root.GetProperty("id").GetGuid(), tagIds = new[] { category }, isEnabled = true
        }));
        await using var scope = _services.CreateAsyncScope();
        using var unit = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin(true, false);
        var archives = scope.ServiceProvider.GetRequiredService<IArchiveRepository>();
        var plans = await archives.ReadAsync(new FileTask(Guid.NewGuid(), file), null, 1, default);
        Assert.Empty(Assert.Single(plans).Match.Paths);
    }

    [Fact]
    public async Task Maintenance_checks_the_explicit_scope_before_changing_a_value()
    {
        Login("alice");
        var category = await BarcodeAsync();
        var factory = Guid.NewGuid();
        var other = Guid.NewGuid();
        await using var scope = _services.CreateAsyncScope();
        var units = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();
        var manager = scope.ServiceProvider.GetRequiredService<TagManager>();
        Guid id;
        using (var unit = units.Begin(true, true))
        {
            id = (await manager.CreateValueAsync(category, "SN001", factory, default)).Id;
            await unit.CompleteAsync();
        }
        using (var unit = units.Begin(true, true))
        {
            Assert.Equal(id, (await manager.CreateValueAsync(category, "SN001", factory, default)).Id);
            await Assert.ThrowsAsync<BusinessException>(() => manager.UpdateValueAsync(category, id, false, other, default));
        }
        using (var unit = units.Begin(true, true))
        {
            await manager.UpdateValueAsync(category, id, false, factory, default);
            await unit.CompleteAsync();
        }
        using (var unit = units.Begin(true, true))
        {
            await Assert.ThrowsAsync<BusinessException>(() => manager.CreateValueAsync(category, "SN001", factory, default));
            Assert.NotEqual(id, (await manager.CreateValueAsync(category, "SN001", other, default)).Id);
        }
    }
}
