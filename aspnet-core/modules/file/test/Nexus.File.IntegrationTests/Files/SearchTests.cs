using System.Net;
using System.Net.Http.Json;
using Nexus.File.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.File.IntegrationTests.Files;

public sealed class SearchTests : FileApiTestBase
{
    private const string Files = "/api/file/files";

    public SearchTests()
    {
    }

    private async Task<string[]> ResultsAsync(string query, int total)
    {
        var page = await ReadAsync(await _client.GetAsync(Files + "?" + query));
        Assert.Equal(total, page.GetProperty("total").GetInt32());
        return page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("fileName").GetString()!).ToArray();
    }

    [Fact]
    public async Task Pdf_search_matches_form_multipart_and_appended_current_versions()
    {
        Login("alice");
        using var form = new MultipartFormDataContent();
        using var pdf = new ByteArrayContent("%PDF"u8.ToArray());
        pdf.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
        form.Add(pdf, "file", "form.pdf");
        await ReadAsync(await _client.PostAsync(Files, form));

        async Task UploadPdfAsync(object metadata)
        {
            var session = await ReadAsync(await _client.PostAsJsonAsync("/api/file/uploads", new
            {
                originalFileName = "parts.pdf", fileSize = 4, contentType = "application/pdf", metadata
            }));
            var path = PathOf(session);
            using var part = new ByteArrayContent("%PDF"u8.ToArray());
            part.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
            Assert.Equal(HttpStatusCode.NoContent, (await _client.PutAsync(path + "/parts/1", part)).StatusCode);
            await ReadAsync(await _client.PostAsync(path + "/complete", null));
        }

        await UploadPdfAsync(new { });
        var text = await UploadAsync("text", new { });
        await UploadPdfAsync(new { fileId = text.GetProperty("fileId").GetGuid(), baseVersion = 1 });
        Assert.Equal(["form.pdf", "parts.pdf", "report.txt"], (await ResultsAsync("contentType=application/pdf", 3)).Order());
    }

    [Fact]
    public async Task Scan_prioritizes_exact_value_before_paging_and_preserves_category_value_case()
    {
        Login("alice");
        await ReadAsync(await _client.PostAsJsonAsync("/api/file/tags", new { name = "Work", type = "Category" }));
        await UploadAsync("a", new { fileName = "A001" });
        await UploadAsync("b", new { fileName = "B", tags = new[] { new { name = "Work", value = "WO/2026/001" } } });
        await UploadAsync("z", new { fileName = "Z", tags = new[] { new { name = "Work", value = "001" } } });
        await UploadAsync("c", new { fileName = "C" });
        Assert.Equal(["Z"], await ResultsAsync("q=001&pageSize=1", 3));
        Assert.Equal(["Z", "A001", "B"], await ResultsAsync("q=001", 3));
        Assert.Equal(["B"], await ResultsAsync("q=WORK:WO%2F2026%2F001", 1));
        Assert.Empty(await ResultsAsync("q=Work:wo/2026/001", 0));
    }

    [Fact]
    public async Task Combined_filters_count_each_file_once_in_a_subtree_and_exclude_unrelated_properties()
    {
        Login("alice");
        const string dirs = "/api/file/directories";
        var root = (await ReadAsync(await _client.PostAsJsonAsync(dirs, new { name = "Root" }))).GetProperty("id").GetGuid();
        var sub = (await ReadAsync(await _client.PostAsJsonAsync(dirs, new { name = "Sub", parentId = root }))).GetProperty("id").GetGuid();
        await ReadAsync(await _client.PostAsJsonAsync("/api/file/tags", new { name = "Work", type = "Category" }));
        await ReadAsync(await _client.PostAsJsonAsync("/api/file/tags", new { name = "Doc", type = "Normal" }));
        var doc = new { name = "Doc" };
        var work = new { name = "Work", value = "WO/A" };
        var item = await UploadAsync("ABCDE", new {
            directoryId = sub, fileName = "Report", properties = new { source = "Line1", device = "Secret" },
            tags = new object[] { doc, work }
        });
        var path = $"{Files}/{item.GetProperty("fileId")}";
        var detail = await ReadAsync(await _client.GetAsync(path));
        var created = Uri.EscapeDataString(detail.GetProperty("creationTime").GetString()!);
        var modified = Uri.EscapeDataString(detail.GetProperty("modifiedAt").GetString()!);
        Login("bob");
        await UploadAsync("B", new { fileName = "Report-2", tags = new[] { doc }, directoryId = root });
        await UploadAsync("C", new { fileName = "Other" });
        var tree = $"directoryId={root}&includeDescendants=true";
        var both = "tag=DOC&tag=work:WO/A";
        Assert.Equal(["Report"], await ResultsAsync($"{tree}&{both}", 1));
        Assert.Equal(["Report-2"], await ResultsAsync($"directoryId={root}", 1));
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PutAsync($"{path}/directories/{root}", null)).StatusCode);
        Assert.Equal(["Report-2"], await ResultsAsync($"{tree}&{both}&tagMode=OR&pageSize=1&page=2", 2));
        Assert.Equal(["Report", "Report-2"], await ResultsAsync("archive=filed", 2));
        Assert.Equal(["Other"], await ResultsAsync("archive=unfiled", 1));
        Assert.Equal(["Report", "Report-2"], await ResultsAsync("fileName=port", 2));
        Assert.Equal(["Report"], await ResultsAsync("fileName=Report&exactName=true", 1));
        Assert.Equal(["Report"], await ResultsAsync("source=Line1", 1));
        Assert.Equal(["Report"], await ResultsAsync($"creatorId={detail.GetProperty("creatorId")}", 1));
        Assert.Equal(["Report"], await ResultsAsync("minSize=5&maxSize=5", 1));
        Assert.Equal(["Other", "Report-2"], await ResultsAsync("maxSize=4", 2));
        Assert.Empty(await ResultsAsync("contentType=image/png", 0));
        Assert.Empty(await ResultsAsync("extensions=pdf", 0));
        Assert.Equal(["Report"], await ResultsAsync($"extensions=pdf&extensions=.TXT&createdFrom={created}&modifiedFrom={modified}&minSize=5&contentType=text/plain", 1));
        Assert.Empty(await ResultsAsync($"createdTo={created}", 0));
        Assert.Empty(await ResultsAsync($"modifiedTo={modified}", 0));
        Assert.Empty(await ResultsAsync("q=Secret", 0));
        Assert.Empty(await ResultsAsync("q=Line1", 0));
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync(Files + "?minSize=9&maxSize=7")).StatusCode);
    }
}
