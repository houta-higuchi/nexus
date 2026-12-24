using System.Net;
using System.Net.Http.Json;
using Nexus.File.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.File.IntegrationTests.Files;

public sealed class ExplorerTests : FileApiTestBase
{
    private const string Files = "/api/file/files";
    private const string Directories = "/api/file/directories";

    public ExplorerTests()
    {
    }

    [Fact]
    public async Task Path_segment_is_matched_exactly_before_paging()
    {
        Login("alice");
        foreach (var name in new[] { "A", "a", "WO%2F1" })
            await ReadAsync(await _client.PostAsJsonAsync(Directories, new { name }));
        var page = await ReadAsync(await _client.GetAsync(Directories + "?name=a&pageSize=1"));
        Assert.Equal(1, page.GetProperty("total").GetInt32());
        Assert.Equal("a", Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());
        var escaped = await ReadAsync(await _client.GetAsync(Directories + "?name=WO%252F1"));
        Assert.Equal("WO%2F1", Assert.Single(escaped.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());
    }

    [Fact]
    public async Task Lists_return_one_tagged_file_across_multiple_folders_and_independent_copy_in_selected_order()
    {
        Login("alice");
        var folder = (await ReadAsync(await _client.PostAsJsonAsync(Directories, new { name = "A" }))).GetProperty("id").GetGuid();
        var other = (await ReadAsync(await _client.PostAsJsonAsync(Directories, new { name = "a" }))).GetProperty("id").GetGuid();
        await ReadAsync(await _client.PostAsJsonAsync("/api/file/tags", new { name = "检测", type = "Normal" }));
        var file = await UploadAsync("report", new { directoryId = folder, fileName = "Z", tags = new[] { new { name = "检测" } } });
        var source = $"{Files}/{file.GetProperty("fileId")}";
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PutAsync($"{source}/directories/{other}", null)).StatusCode);
        var copy = await ReadAsync(await _client.PostAsJsonAsync($"{source}/copy", new { directoryId = other }));
        await ReadAsync(await _client.PatchAsJsonAsync(source, new { name = "A" }));
        var page = await ReadAsync(await _client.GetAsync(Files + "?sort=created&pageSize=1"));
        Assert.Equal(2, page.GetProperty("total").GetInt32());
        Assert.Equal(copy.GetProperty("fileId").GetGuid(), Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("fileId").GetGuid());
        var modified = await ReadAsync(await _client.GetAsync(Files + "?sort=modified&pageSize=1"));
        var latest = Assert.Single(modified.GetProperty("items").EnumerateArray());
        Assert.Equal("A", latest.GetProperty("fileName").GetString());
        Assert.Equal("检测", Assert.Single(latest.GetProperty("tags").EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync(Files + "?sort=unknown")).StatusCode);
    }

    [Fact]
    public async Task History_lists_only_active_file_versions_latest_first_with_download_identity()
    {
        Login("alice");
        var first = await UploadAsync("original", new { });
        var fileId = first.GetProperty("fileId").GetGuid();
        var second = await UploadAsync("new", new { fileId, baseVersion = 1, versionDescription = "复检" });
        await UploadAsync("other", new { });
        var uri = $"{Files}/{fileId}/versions?pageSize=1";
        var page = await ReadAsync(await _client.GetAsync(uri));
        Assert.Equal(2, page.GetProperty("total").GetInt32());
        var row = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal(second.GetProperty("versionId").GetGuid(), row.GetProperty("versionId").GetGuid());
        Assert.Equal("复检", row.GetProperty("description").GetString());
        Assert.Equal(3, row.GetProperty("size").GetInt64());
        Assert.True(row.GetProperty("creationTime").TryGetDateTime(out _));
        var older = await ReadAsync(await _client.GetAsync(uri + "&page=2"));
        Assert.Equal(1, Assert.Single(older.GetProperty("items").EnumerateArray()).GetProperty("version").GetInt32());
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{Files}/{fileId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(uri)).StatusCode);
        _client.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync(uri)).StatusCode);
    }
}
