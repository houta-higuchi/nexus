using Microsoft.Extensions.DependencyInjection;
using Nexus.File.Tasks;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.File.IntegrationTests.Fixtures;
using Npgsql;
using Xunit;

namespace Nexus.File.IntegrationTests.Tags;

public sealed class TagTests : FileApiTestBase
{
    protected override Task ConfigureStorageAsync() => TransferStorage.ConfigureAsync(_environment.Settings);

    private const string Tags = "/api/file/tags";
    private const string Files = "/api/file/files";

    public TagTests()
    {
    }

    [Fact]
    public async Task Database_rejects_duplicate_normal_links_and_values_from_another_category()
    {
        var file = (await UploadAsync("x", new { })).GetProperty("fileId").GetGuid();
        await using var db = new NpgsqlConnection(_environment.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        var normal = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var child = Guid.NewGuid();
        async Task ExecuteAsync(string sql)
        {
            await using var command = new NpgsqlCommand(sql, db);
            await command.ExecuteNonQueryAsync();
        }
        await ExecuteAsync($"""
            INSERT INTO "Tags" ("Id", "Name", "NormalizedName", "Type", "IsEnabled") VALUES
                ('{normal}', 'A', 'A', 'Normal', true), ('{first}', 'B', 'B', 'Category', true),
                ('{second}', 'C', 'C', 'Category', true);
            INSERT INTO "TagValues" ("Id", "TagId", "Type", "Value", "IsEnabled")
                VALUES ('{child}', '{first}', 'Category', 'ABC', true);
            """);
        Task InsertAsync(Guid id, string type, string value) => ExecuteAsync($"""
            INSERT INTO "FileTags" ("Id", "FileId", "TagId", "Type", "TagValueId")
            VALUES ('{Guid.NewGuid()}', '{file}', '{id}', '{type}', {value})
            """);
        await InsertAsync(normal, "Normal", "NULL");
        await InsertAsync(first, "Category", $"'{child}'");
        Assert.Equal(PostgresErrorCodes.UniqueViolation, (await Assert.ThrowsAsync<PostgresException>(
            () => InsertAsync(normal, "Normal", "NULL"))).SqlState);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, (await Assert.ThrowsAsync<PostgresException>(
            () => InsertAsync(second, "Category", $"'{child}'"))).SqlState);
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(
            () => InsertAsync(first, "Category", "NULL"))).SqlState);
    }

    private async Task<Guid> TagAsync(string name, string type = "Normal") =>
        (await ReadAsync(await _client.PostAsJsonAsync(Tags, new { name, type }))).GetProperty("id").GetGuid();

    [Fact]
    public async Task Management_protects_names_and_category_ownership_and_can_disable_unused_values()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync(Tags)).StatusCode);
        Login("alice");
        var normal = await TagAsync("Reports");
        var duplicate = await ReadAsync(await _client.PostAsJsonAsync(Tags, new { name = "reports", type = "Category" }), HttpStatusCode.Conflict);
        Assert.Equal("Nexus.File:DuplicateTag", duplicate.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal("标签名称已存在。", duplicate.GetProperty("error").GetProperty("message").GetString());
        var category = await TagAsync("Work", "Category");
        var page = await ReadAsync(await _client.GetAsync(Tags + "?pageSize=1"));
        Assert.Equal(2, page.GetProperty("total").GetInt32());
        Assert.Single(page.GetProperty("items").EnumerateArray());
        await ReadAsync(await _client.PatchAsJsonAsync($"{Tags}/{normal}", new { name = "WORK" }), HttpStatusCode.Conflict);
        var edited = await ReadAsync(await _client.PatchAsJsonAsync($"{Tags}/{normal}", new { name = "Report", isEnabled = false }));
        Assert.False(edited.GetProperty("isEnabled").GetBoolean());
        Assert.Equal("Report", edited.GetProperty("name").GetString());
        var input = new { value = "ABC/001" };
        await ReadAsync(await _client.PostAsJsonAsync($"{Tags}/{normal}/values", input), HttpStatusCode.BadRequest);
        var path = $"{Tags}/{category}/values";
        var values = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
            (await ReadAsync(await _client.PostAsJsonAsync(path, input))).GetProperty("id").GetGuid()));
        var value = Assert.Single(values.Distinct());
        await ReadAsync(await _client.DeleteAsync($"{Tags}/{category}"), HttpStatusCode.Conflict);
        var disabled = await ReadAsync(await _client.PatchAsJsonAsync($"{path}/{value}", new { isEnabled = false }));
        Assert.False(disabled.GetProperty("isEnabled").GetBoolean());
        var rejected = await ReadAsync(await _client.PostAsJsonAsync(path, input), HttpStatusCode.Conflict);
        Assert.Equal("标签或子标签已停用。", rejected.GetProperty("error").GetProperty("message").GetString());
        Assert.Equal(1, (await ReadAsync(await _client.GetAsync(path))).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{path}/{value}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{Tags}/{category}")).StatusCode);
    }

    private async Task<JsonElement> DetailAsync(Guid fileId) => await ReadAsync(await _client.GetAsync($"{Files}/{fileId}"));

    [Fact]
    public async Task Uploads_validate_root_and_publish_unique_original_values_without_bypassing_disablement()
    {
        Login("alice");
        var metadata = new { tags = new object[] { new { name = "Reports" }, new { name = "WORK", value = "WO/1" },
            new { name = "work", value = "wo/1" }, new { name = "work", value = "WO/1" } } };
        await CreateAsync(metadata, HttpStatusCode.NotFound);
        await UploadAsync("x", metadata, HttpStatusCode.NotFound);
        var normal = await TagAsync("reports");
        var category = await TagAsync("Work", "Category");
        await CreateAsync(new { tags = new[] { new { name = "Reports", value = "x" } } }, HttpStatusCode.BadRequest);
        await UploadAsync("x", new { tags = new[] { new { name = "work" } } }, HttpStatusCode.BadRequest);
        var files = await Task.WhenAll(Enumerable.Range(1, 3).Select(i => UploadAsync($"report{i}", metadata)));
        var fileId = files[0].GetProperty("fileId").GetGuid();
        await CreateAsync(new { fileId, baseVersion = 1, metadata.tags }, HttpStatusCode.BadRequest);
        await UploadAsync("new", new { fileId, baseVersion = 1 });
        var detail = await DetailAsync(fileId);
        Assert.Equal(1, detail.GetProperty("tagRevision").GetInt64());
        Assert.Equal(3, detail.GetProperty("tags").GetArrayLength());
        var path = $"{Tags}/{category}/values";
        var children = (await ReadAsync(await _client.GetAsync(path))).GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(["WO/1", "wo/1"], children.Select(v => v.GetProperty("value").GetString()));
        var child = $"{path}/{children[0].GetProperty("id").GetGuid()}";
        await ReadAsync(await _client.DeleteAsync(child), HttpStatusCode.Conflict);
        await ReadAsync(await _client.DeleteAsync($"{Tags}/{normal}"), HttpStatusCode.Conflict);
        await ReadAsync(await _client.PatchAsJsonAsync(child, new { isEnabled = false }));
        await CreateAsync(metadata, HttpStatusCode.Conflict);
        await UploadAsync("x", metadata, HttpStatusCode.Conflict);
        Assert.Equal(3, (await DetailAsync(fileId)).GetProperty("tags").GetArrayLength());
    }

    [Fact]
    public async Task Correct_tags_after_disablement_and_publish_uploaded_parts_with_the_original_request_key()
    {
        Login("alice");
        var original = await TagAsync("Product");
        var work = await TagAsync("Work", "Category");
        var metadata = new { requestId = "first", tags = new[] { new { name = "Product" } } };
        var path = PathOf(await CreateAsync(metadata, fileSize: 3));
        using var part = new ByteArrayContent("abc"u8.ToArray());
        part.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PutAsync(path + "/parts/1", part)).StatusCode);
        await ReadAsync(await _client.PatchAsJsonAsync($"{Tags}/{original}", new { isEnabled = false }));
        await ReadAsync(await _client.PostAsync(path + "/complete", null), HttpStatusCode.Conflict);
        Assert.Equal(0, (await ReadAsync(await _client.GetAsync(Files))).GetProperty("total").GetInt32());
        var patch = new { tags = new[] { new { name = "work", value = "WO/2026/001" } } };
        await ReadAsync(await _client.PatchAsJsonAsync(path + "/metadata", patch));
        await ReadAsync(await _client.PatchAsJsonAsync(path + "/metadata", new { description = "fixed" }));
        var result = await ReadAsync(await _client.PostAsync(path + "/complete", null));
        var file = result.GetProperty("fileId").GetGuid();
        Assert.Equal("abc", await _client.GetStringAsync($"{Files}/{file}/download"));
        var tag = Assert.Single((await DetailAsync(file)).GetProperty("tags").EnumerateArray());
        Assert.Equal("WO/2026/001", tag.GetProperty("value").GetString());
        Assert.Equal(work, tag.GetProperty("tagId").GetGuid());
        Assert.True(JsonElement.DeepEquals(result, await CreateAsync(metadata, fileSize: 3)));
    }

    [Fact]
    public async Task Revise_file_tags_and_copy_only_requested_tags_scheduling_archive_once_per_change()
    {
        Login("alice");
        var root = await TagAsync("Product");
        await TagAsync("Work", "Category");
        var normal = new { name = "Product" };
        var child = new { name = "Work", value = "X/Y" };
        var fileId = (await UploadAsync("one", new { tags = new[] { normal } })).GetProperty("fileId").GetGuid();
        var path = $"{Files}/{fileId}";
        var replace = new { tagRevision = 1, tags = new object[] { normal, child } };
        await ReadAsync(await _client.PatchAsJsonAsync($"{Tags}/{root}", new { isEnabled = false }));
        var current = await ReadAsync(await _client.PutAsJsonAsync(path + "/tags", replace));
        Assert.Equal(2, current.GetProperty("tagRevision").GetInt64());
        Assert.Equal(2, current.GetProperty("tags").GetArrayLength());
        Assert.Equal(1, current.GetProperty("version").GetInt32());
        await ReadAsync(await _client.PutAsJsonAsync(path + "/tags", replace), HttpStatusCode.Conflict);
        var same = await ReadAsync(await _client.PutAsJsonAsync(path + "/tags",
            new { tagRevision = 2, tags = new object[] { child, normal, child } }));
        Assert.Equal(2, same.GetProperty("tagRevision").GetInt64());
        var directoryId = (await ReadAsync(await _client.PostAsJsonAsync("/api/file/directories",
            new { name = "target" }))).GetProperty("id").GetGuid();
        var plain = await ReadAsync(await _client.PostAsJsonAsync(path + "/copy", new { directoryId }));
        Assert.Empty(plain.GetProperty("tags").EnumerateArray());
        await ReadAsync(await _client.PostAsJsonAsync(path + "/copy", new { directoryId, replace.tags }), HttpStatusCode.Conflict);
        var copy = await ReadAsync(await _client.PostAsJsonAsync(path + "/copy", new { directoryId, tags = new[] { child } }));
        Assert.Equal("X/Y", Assert.Single(copy.GetProperty("tags").EnumerateArray()).GetProperty("value").GetString());
        Assert.Equal(1, copy.GetProperty("tagRevision").GetInt64());
        var cleared = await ReadAsync(await _client.PutAsJsonAsync(path + "/tags",
            new { tagRevision = 2, tags = Array.Empty<object>() }));
        Assert.Equal(3, cleared.GetProperty("tagRevision").GetInt64());
        Assert.Empty(cleared.GetProperty("tags").EnumerateArray());
        await ReadAsync(await _client.PutAsJsonAsync(path + "/tags", new { tagRevision = 3, replace.tags }), HttpStatusCode.Conflict);
        Assert.Equal(3, (await ReadAsync(await _client.GetAsync(Files))).GetProperty("total").GetInt32());

        await using var scope = _services.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<FileTaskQueue>();
        var tasks = await queue.ClaimAsync(FileTaskGroup.Archive, 10, TimeSpan.FromMinutes(1), CancellationToken.None);
        Assert.Equal(3, tasks.Count(t => t.TargetId == fileId));
        Assert.Single(tasks, t => t.TargetId == copy.GetProperty("fileId").GetGuid());
    }
}
