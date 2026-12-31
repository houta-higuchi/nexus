using System.Text.Json;

namespace Nexus.Iam.Authorization;

public interface IDelegationPolicy
{
    Task<(string Snapshot, JsonElement Plan)?> EvaluateAsync(Guid actor, Guid machine, string clientId,
        string source, string sourceApi, string sourceOperation, string sourceRevision, string application,
        string api, string operation, string revision, string resource, string purpose, Guid record,
        string chainId, string decisionId, string executor, CancellationToken ct);
}
