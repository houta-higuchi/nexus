using Nexus.File.Errors;
using System.Text.Json;

namespace Nexus.File.Assistant;

public sealed class StatisticsFreezeInput
{
    public Guid RequestId { get { return field; } }
    public string ScopeId { get { return field; } }
    public string SourceRevision { get { return field; } }
    public Guid[] DirectoryIds { get { return field; } }
    public string RuleId { get { return field; } }

    public StatisticsFreezeInput(Guid requestId, string scopeId, string sourceRevision, Guid[] directoryIds, string ruleId)
    {
        RequestId = requestId;
        ScopeId = scopeId;
        SourceRevision = sourceRevision;
        DirectoryIds = directoryIds;
        RuleId = ruleId;
    }

    public void Require(JsonElement call)
    {
        if (RequestId == Guid.Empty || ScopeId is not { Length: >= 1 and <= 128 } ||
            SourceRevision is not { Length: >= 1 and <= 128 } || RuleId != "synthetic-temperature-v1" ||
            DirectoryIds is not [var first, var last] || first == Guid.Empty || last == Guid.Empty || first == last ||
            call.GetProperty("requestId").GetGuid() != RequestId || call.GetProperty("scopeId").GetString() != ScopeId ||
            call.GetProperty("sourceRevision").GetString() != SourceRevision || call.GetProperty("ruleId").GetString() != RuleId ||
            !call.GetProperty("directoryIds").EnumerateArray().Select(d => d.GetGuid()).SequenceEqual(DirectoryIds))
            throw new AssistantFileFailure(AssistantFileErrorCodes.Request);
    }
}
