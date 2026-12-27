using System.Text.Json;

namespace Nexus.Iam.HttpApi.Authorization;

// Derive the only permitted source from the actual File operation and arguments.
internal static class AssistantScopeCall
{
    internal static string Capability(string group) => group switch
    {
        "Attachment" => "privateAttachmentAssignment",
        "Statistics" => "statisticsAssignment",
        "FileQa" => "fileQaAssignment",
        _ => throw new InvalidOperationException()
    };

    private static bool Id(JsonElement value) =>
        value.TryGetGuid(out var id) && id != Guid.Empty && value.GetString() == id.ToString("D");

    private static bool Token(JsonElement field) => field.GetString() is { Length: > 0 and <= 128 } text &&
        text.Trim() == text && !text.Any(char.IsControl);

    private static bool FileName(JsonElement field) => Token(field) && field.GetString() is { Length: > 4 } name &&
        name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) && !name.StartsWith('.') &&
        name.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) < 0;

    internal static string? Source(string group, string api, JsonElement call, bool task)
    {
        if (!Id(call.GetProperty("callId"))) return null;
        var purpose = call.GetProperty("purpose").GetString();
        var count = call.EnumerateObject().Count();
        bool Version() => Id(call.GetProperty("fileId")) && Id(call.GetProperty("versionId"));
        if (group == "Statistics")
        {
            if (task || purpose != "statistics") return null;
            if (api == "FileStatistics.Freeze")
            {
                var directories = call.GetProperty("directoryIds");
                return count == 7 && Id(call.GetProperty("requestId")) && Token(call.GetProperty("scopeId")) &&
                    Token(call.GetProperty("sourceRevision")) && directories.GetArrayLength() == 2 &&
                    Id(directories[0]) && Id(directories[1]) && directories[0].GetGuid() != directories[1].GetGuid() &&
                    call.GetProperty("ruleId").GetString() == "synthetic-temperature-v1" ? "Statistics.Temperature" : null;
            }
            if (!Id(call.GetProperty("id"))) return null;
            return api switch
            {
                "FileStatistics.Input" when count == 5 && Version() => "Statistics.Temperature",
                "FileStatistics.Page" when count == 4 && call.GetProperty("offset").GetInt32() is >= 0 and <= 10000 => "Statistics.Temperature",
                "FileStatistics.Check" when count == 3 => "Statistics.Temperature",
                _ => null
            };
        }
        if (group != "Attachment") return null;
        if (api == "FileAttachment.Create")
            return !task && count == 6 && purpose == "upload" && Id(call.GetProperty("requestId")) &&
                FileName(call.GetProperty("fileName")) && call.GetProperty("length").GetInt32() is >= 1 and <= 1048576 &&
                call.GetProperty("sha256").GetString() is { Length: 64 } hash && hash.All(char.IsAsciiHexDigitLower)
                ? "Attachment.Upload" : null;
        if (!Version()) return null;
        if (task)
            return api is "FileAttachment.Check" or "FileAttachment.Content" && purpose == "qa" &&
                count == 5 && Id(call.GetProperty("taskId")) ? "Attachment.Run" : null;
        if (api == "FileAttachment.Lines")
        {
            var first = call.GetProperty("first").GetInt32();
            var last = call.GetProperty("last").GetInt32();
            return purpose == "preview" && count == 6 && first > 0 && last >= first && last - first < 100
                ? "Attachment.Preview" : null;
        }
        if (count != 4) return null;
        return (api, purpose) switch
        {
            ("FileAttachment.Check" or "FileAttachment.Content", "qa") => "Attachment.Ask",
            ("FileAttachment.Check" or "FileAttachment.Original", "download") => "Attachment.Download",
            ("FileAttachment.Check", "preview") => "Attachment.Preview",
            ("FileAttachment.Check", "reuse") => "Attachment.Reuse",
            ("FileAttachment.Check", "history") => "Attachment.History",
            ("FileAttachment.Check", "result") => "Attachment.Result",
            ("FileAttachment.Check", "cancel") => "Attachment.Cancel",
            ("FileAttachment.Check", "replay") => "Attachment.Replay",
            _ => null
        };
    }
}
