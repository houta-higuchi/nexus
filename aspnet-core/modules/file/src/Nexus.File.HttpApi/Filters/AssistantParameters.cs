using Nexus.File.Errors;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Nexus.File.Assistant;

namespace Nexus.File.HttpApi;

internal static class AssistantParameters
{
    public static async Task<(JsonElement Call, byte[]? Bytes)> ParseAsync(HttpRequest request, string operation)
    {
        try
        {
            return await ReadAsync(request, operation);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or ArgumentException or FormatException
            or InvalidOperationException or BadHttpRequestException)
        {
            throw new AssistantFileFailure(AssistantFileErrorCodes.Request);
        }
    }

    private static async Task<(JsonElement, byte[]?)> ReadAsync(HttpRequest request, string operation)
    {
        const string attachments = "/internal/file/private-attachments";
        const string manifests = "/internal/file/statistics-manifests";
        var headers = request.Headers;
        var task = headers.ContainsKey("X-Nexus-Task-Id");
        if (request.QueryString.HasValue || headers.ContainsKey("Range") ||
            headers.ContainsKey("X-Nexus-Purpose") != (operation == "FileAttachment.Check") ||
            task && operation is not ("FileAttachment.Check" or "FileAttachment.Content")) throw new JsonException();
        var callId = Id(headers["X-Nexus-Call-Id"].ToString());
        var body = default(JsonElement);
        var count = operation switch
        {
            "FileAttachment.Create" => 3, "FileAttachment.Lines" => 2,
            "FileStatistics.Freeze" => 5, "FileStatistics.Page" => 1, _ => 0
        };
        if (count != 0)
        {
            if (!request.HasJsonContentType()) throw new JsonException();
            body = await request.ReadFromJsonAsync<JsonElement>(
                new JsonSerializerOptions { AllowDuplicateProperties = false, MaxDepth = 3 }, request.HttpContext.RequestAborted);
            if (body.EnumerateObject().Count() != count) throw new JsonException();
        }
        else if (request.HttpContext.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true)
            throw new JsonException();

        (JsonElement, byte[]?) Bind(string path, object value, byte[]? bytes = null)
        {
            if (request.Path.Value != path) throw new JsonException();
            return (JsonSerializer.SerializeToElement(value), bytes);
        }
        if (operation == "FileAttachment.Create")
        {
            var requestId = Id(body.GetProperty("requestId").GetString());
            var fileName = Text(body.GetProperty("fileName"));
            var content = body.GetProperty("content").GetString()!;
            var bytes = Convert.FromBase64String(content);
            if (fileName.StartsWith('.') || !fileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ||
                fileName.Any(c => "\\/:*?\"<>|".Contains(c) ||
                    char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format) ||
                bytes.Length is < 1 or > 1048576 || Convert.ToBase64String(bytes) != content) throw new JsonException();
            var text = new UTF8Encoding(false, true).GetString(bytes);
            if (text is "\uFEFF" || text.Contains('\0')) throw new JsonException();
            var sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
            return Bind(attachments, new { callId, purpose = "upload", requestId, fileName, length = bytes.Length, sha256 }, bytes);
        }
        if (operation == "FileStatistics.Freeze")
        {
            var requestId = Id(body.GetProperty("requestId").GetString());
            var scopeId = Text(body.GetProperty("scopeId"));
            var sourceRevision = Text(body.GetProperty("sourceRevision"));
            var ruleId = Text(body.GetProperty("ruleId"));
            var directoryIds = body.GetProperty("directoryIds").EnumerateArray().Select(d => Id(d.GetString())).ToArray();
            if (ruleId != "synthetic-temperature-v1" || directoryIds.Length != 2 || directoryIds[0] == directoryIds[1])
                throw new JsonException();
            return Bind(manifests, new { callId, purpose = "statistics", requestId, scopeId, sourceRevision, directoryIds, ruleId });
        }

        Guid Route(string key) => Id(request.RouteValues[key]?.ToString());
        if (operation.StartsWith("FileStatistics.", StringComparison.Ordinal))
        {
            var id = Route("id");
            var manifest = $"{manifests}/{id}";
            if (operation == "FileStatistics.Check")
                return Bind(manifest + "/check", new { callId, purpose = "statistics", id });
            if (operation == "FileStatistics.Page")
            {
                var offset = body.GetProperty("offset").GetInt32();
                if (offset is < 0 or > 10000) throw new JsonException();
                return Bind(manifest + "/pages", new { callId, purpose = "statistics", id, offset });
            }
            var file = Route("fileId");
            var version = Route("versionId");
            return Bind($"{manifest}/files/{file}/versions/{version}",
                new { callId, purpose = "statistics", id, fileId = file, versionId = version });
        }

        var fileId = Route("fileId");
        var versionId = Route("versionId");
        var root = $"{attachments}/{fileId}/versions/{versionId}/";
        if (operation == "FileAttachment.Lines")
        {
            var first = body.GetProperty("first").GetInt32();
            var last = body.GetProperty("last").GetInt32();
            if (first < 1 || last < first || last - first >= 100) throw new JsonException();
            return Bind(root + "lines", new { callId, purpose = "preview", fileId, versionId, first, last });
        }
        var (suffix, purpose) = operation switch
        {
            "FileAttachment.Check" => ("check", headers["X-Nexus-Purpose"].ToString()),
            "FileAttachment.Content" => ("content", "qa"),
            "FileAttachment.Original" => ("download", "download"),
            _ => throw new JsonException()
        };
        if (purpose is not ("qa" or "preview" or "download" or "reuse" or "result" or "history" or "cancel" or "replay")
            || task && purpose != "qa") throw new JsonException();
        return task ? Bind(root + suffix, new { callId, purpose, fileId, versionId, taskId = Id(headers["X-Nexus-Task-Id"]) }) :
            Bind(root + suffix, new { callId, purpose, fileId, versionId });
    }

    private static Guid Id(string? value) => Guid.TryParseExact(value, "D", out var id) && id != Guid.Empty &&
        id.ToString("D") == value ? id : throw new JsonException();

    private static string Text(JsonElement field) => field.GetString() is { Length: >= 1 and <= 128 } value &&
        value.Trim() == value && !value.Any(char.IsControl) ? value : throw new JsonException();
}
